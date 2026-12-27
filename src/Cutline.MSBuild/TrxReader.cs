using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Cutline.Core.Domain;

namespace Cutline.MSBuild;

/// <summary>
/// Reads TRX files as evidence. Anything missing or malformed becomes null or a stated problem, never a guess.
/// </summary>
internal sealed class TrxReader(string targetRoot)
{
    // An offset is required: a local time without one cannot be compared with the run.
    private const string TimestampFormat = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz";

    private static readonly XmlReaderSettings Settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    private readonly RepositoryPaths _paths = new(targetRoot);

    public IReadOnlyList<ResultFile> ReadAll(string directory) =>
    [
        .. Directory.EnumerateFiles(directory, "*.trx", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(Read),
    ];

    private ResultFile Read(string path)
    {
        string name = Path.GetFileName(path);
        try
        {
            using var reader = XmlReader.Create(path, Settings);
            XElement run = XDocument.Load(reader).Root!;
            return run.Name.LocalName == "TestRun"
                ? Parse(name, run)
                : Unreadable(name, "it is not a TRX document");
        }
        catch (Exception exception) when (exception is XmlException or IOException or UnauthorizedAccessException)
        {
            return Unreadable(name, exception.Message.ReplaceLineEndings(" "));
        }
    }

    private static ResultFile Unreadable(string name, string problem) => new(name, null, null, [], [], problem);

    private ResultFile Parse(string name, XElement run)
    {
        XNamespace ns = run.Name.Namespace;
        Dictionary<string, string> assemblies = run
            .Elements(ns + "TestDefinitions")
            .Elements(ns + "UnitTest")
            .Select(test => (Id: Text(test, "id"), Assembly: Text(test.Element(ns + "TestMethod"), "codeBase")))
            .Where(test => test.Id.Length > 0 && test.Assembly.Length > 0)
            .GroupBy(test => test.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => _paths.ToRelative(group.First().Assembly), StringComparer.Ordinal);
        XElement? times = run.Element(ns + "Times");

        return new ResultFile(
            name,
            Guid.TryParse(Text(run, "id"), out Guid id) && id != Guid.Empty ? id : null,
            Interval(times, "start", "finish"),
            [
                .. run.Elements(ns + "Results").Elements(ns + "UnitTestResult").Select(result => new ReportedTest(
                    Text(result, "testId"),
                    Text(result, "testName"),
                    Outcome(Text(result, "outcome")),
                    assemblies.GetValueOrDefault(Text(result, "testId")),
                    TimeSpan.TryParse(Text(result, "duration"), CultureInfo.InvariantCulture, out TimeSpan duration) ? duration : null,
                    Interval(result, "startTime", "endTime"),
                    FailureMessage(ns, result))),
            ],
            [
                .. run.Elements(ns + "ResultSummary").Elements(ns + "RunInfos").Elements(ns + "RunInfo")
                    .Where(info => Text(info, "outcome") is "Error" or "Failed" or "Aborted" or "Timeout")
                    .Select(info => _paths.Redact((info.Element(ns + "Text")?.Value ?? string.Empty).Trim())),
            ]);
    }

    private string? FailureMessage(XNamespace ns, XElement result) =>
        result.Element(ns + "Output")?.Element(ns + "ErrorInfo")?.Element(ns + "Message")?.Value is { } message
            ? _paths.Shorten(message)
            : null;

    private static TestOutcome Outcome(string value) => value switch
    {
        "Passed" => TestOutcome.Passed,
        "Failed" or "Error" or "Timeout" or "Aborted" => TestOutcome.Failed,
        "NotExecuted" => TestOutcome.Skipped,
        _ => TestOutcome.Unknown,
    };

    private static TimeInterval? Interval(XElement? element, string start, string finish) =>
        TimeInterval.Create(Timestamp(Text(element, start)), Timestamp(Text(element, finish)));

    private static DateTimeOffset? Timestamp(string value) => DateTimeOffset.TryParseExact(
        value, TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTimeOffset time) ? time : null;

    private static string Text(XElement? element, string attribute) => element?.Attribute(attribute)?.Value ?? string.Empty;
}
