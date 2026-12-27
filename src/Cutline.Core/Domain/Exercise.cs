using System.Text;
using System.Text.RegularExpressions;

namespace Cutline.Core.Domain;

/// <summary>Replaces one known span of a baseline file. The span is the only place where the old text occurs.</summary>
/// <param name="Name">What the edit does, for the report.</param>
/// <param name="File">Fixture-relative path with forward slashes.</param>
/// <param name="OldText">Text of the span.</param>
/// <param name="NewText">Text that takes its place.</param>
public sealed record SourceEdit(string Name, string File, string OldText, string NewText);

/// <summary>Edits that are applied together or not at all.</summary>
public sealed record EditGroup(string Id, string Title, IReadOnlyList<SourceEdit> Edits);

/// <param name="Test">Fully qualified name of the test.</param>
/// <param name="Signature">How it fails.</param>
public sealed record TargetFailure(string Test, AssertionSignature Signature);

/// <summary>
/// A closed exercise: a baseline, independent edits and one known failure. Creating one checks every rule that needs
/// no file access, so that an instance can always be materialized in any combination.
/// </summary>
public sealed partial class Exercise
{
    /// <summary>Keeps a complete search at 64 combinations.</summary>
    public const int MaximumGroups = 6;

    private const int LongestTitle = 120;

    private readonly IReadOnlyList<Span> _spans;

    /// <param name="name">Short name for the report.</param>
    /// <param name="solution">Solution file, relative to the fixture.</param>
    /// <param name="sdk">Exact SDK version the exercise is defined for.</param>
    /// <param name="seed">Orders equally large combinations.</param>
    /// <param name="target">The failure to look for.</param>
    /// <param name="groups">One to six edit groups.</param>
    /// <param name="files">Content of every baseline file by relative path.</param>
    /// <exception cref="InvalidRequestException">The exercise breaks a rule.</exception>
    public Exercise(
        string name,
        string solution,
        string sdk,
        int seed,
        TargetFailure target,
        IReadOnlyList<EditGroup> groups,
        IReadOnlyDictionary<string, string> files)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(files);

        Require(Identifier().IsMatch(name), $"'{name}' is not a valid exercise name.");
        CheckPaths(files.Keys);
        Require(solution.EndsWith(".slnx", StringComparison.Ordinal) && files.ContainsKey(solution), $"solution '{solution}' is not an .slnx file of the baseline.");
        Require(QualifiedTest().IsMatch(target.Test), $"'{target.Test}' is not a fully qualified test name.");
        CheckSignature(target.Signature);
        Require(groups.Count is >= 1 and <= MaximumGroups, $"it has {groups.Count} edit groups; 1 to {MaximumGroups} are supported.");
        foreach (EditGroup group in groups)
        {
            Require(Identifier().IsMatch(group.Id), $"'{group.Id}' is not a valid group id.");
            Require(groups.Count(other => other.Id == group.Id) == 1, $"group '{group.Id}' is defined twice.");
            Require(IsTitle(group.Title), $"group '{group.Id}' needs a title of one line and at most {LongestTitle} characters.");
            Require(group.Edits.Count > 0, $"group '{group.Id}' has no edit.");
        }

        Name = name;
        Solution = solution;
        Sdk = sdk;
        Seed = seed;
        Target = target;
        Groups = groups;
        Files = files;
        _spans = [.. groups.SelectMany((group, position) => group.Edits.Select(edit => Locate(edit, position, files)))];
        CheckOverlaps(_spans);
    }

    public string Name { get; }

    public string Solution { get; }

    public string Sdk { get; }

    public int Seed { get; }

    public TargetFailure Target { get; }

    public IReadOnlyList<EditGroup> Groups { get; }

    /// <summary>The baseline by relative path.</summary>
    public IReadOnlyDictionary<string, string> Files { get; }

    /// <summary>The baseline with the edits of a combination. Spans never overlap, so the order of edits has no effect.</summary>
    public IReadOnlyDictionary<string, string> Materialize(EditSet edits)
    {
        var files = new Dictionary<string, string>(Files, StringComparer.Ordinal);
        foreach (IGrouping<string, Span> spans in _spans.Where(span => edits.Contains(span.Group)).GroupBy(span => span.Edit.File, StringComparer.Ordinal))
        {
            var content = new StringBuilder(Files[spans.Key]);

            // From the end, so that earlier positions stay valid.
            foreach (Span span in spans.OrderByDescending(span => span.Start))
            {
                content.Remove(span.Start, span.Edit.OldText.Length).Insert(span.Start, span.Edit.NewText);
            }

            files[spans.Key] = content.ToString();
        }

        return files;
    }

    public IReadOnlyList<string> NamesOf(EditSet edits) => [.. edits.Positions.Select(position => Groups[position].Id)];

    /// <summary>Finds the combination a user named by group ids.</summary>
    /// <exception cref="InvalidRequestException">An id is unknown or repeated, or there is none.</exception>
    public EditSet SetOf(IEnumerable<string> ids)
    {
        var positions = new List<int>();
        foreach (string id in ids)
        {
            int position = Groups.Select(group => group.Id).ToList().IndexOf(id);
            if (position < 0 || positions.Contains(position))
            {
                throw new InvalidRequestException(position < 0
                    ? $"Unknown edit group '{id}'. Known: {string.Join(", ", Groups.Select(group => group.Id))}."
                    : $"Edit group '{id}' was named twice.");
            }

            positions.Add(position);
        }

        return positions.Count > 0 ? EditSet.Of(positions) : throw new InvalidRequestException("A guess names at least one edit group.");
    }

    /// <summary>True for relative paths that mean the same file on every platform and cannot leave the fixture.</summary>
    public static bool IsPortablePath(string path) =>
        path.Split('/').All(segment => PathSegment().IsMatch(segment) && !segment.EndsWith('.'));

    private static void CheckPaths(IEnumerable<string> paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            Require(IsPortablePath(path), $"'{path}' is not a portable path inside the fixture.");
            Require(seen.Add(path), $"'{path}' is listed twice, or in two spellings.");
        }
    }

    private static void CheckSignature(AssertionSignature signature)
    {
        Require(signature.Assertion == AssertionSignature.SupportedAssertion, $"assertion '{signature.Assertion}' is not supported.");

        // A signature that no message can produce would make every search end without an answer.
        string message = $"Assert.Equal() Failure: Values differ\nExpected: {signature.Expected}\nActual:   {signature.Actual}";
        Require(AssertionSignature.Parse(message) == signature, "the target signature is not in normalized form.");
        Require(signature.Expected != signature.Actual, "the target signature expects the actual value.");
    }

    private static Span Locate(SourceEdit edit, int group, IReadOnlyDictionary<string, string> files)
    {
        Require(IsTitle(edit.Name), $"an edit of '{edit.File}' needs a name of one line and at most {LongestTitle} characters.");
        Require(edit.File.EndsWith(".cs", StringComparison.Ordinal), $"edit '{edit.Name}' changes '{edit.File}'; only .cs files can be edited.");
        Require(files.TryGetValue(edit.File, out string? content), $"edit '{edit.Name}' changes '{edit.File}', which is not in the baseline.");
        Require(edit.OldText.Length > 0 && edit.OldText != edit.NewText, $"edit '{edit.Name}' changes nothing.");

        int start = content!.IndexOf(edit.OldText, StringComparison.Ordinal);
        Require(start >= 0, $"the old text of edit '{edit.Name}' does not occur in '{edit.File}'.");
        Require(content.IndexOf(edit.OldText, start + 1, StringComparison.Ordinal) < 0, $"the old text of edit '{edit.Name}' occurs more than once in '{edit.File}'.");
        return new Span(group, edit, start);
    }

    private static void CheckOverlaps(IReadOnlyList<Span> spans)
    {
        Span[] ordered = [.. spans.OrderBy(span => span.Edit.File, StringComparer.Ordinal).ThenBy(span => span.Start)];
        foreach ((Span first, Span second) in ordered.Zip(ordered.Skip(1)))
        {
            Require(
                first.Edit.File != second.Edit.File || first.Start + first.Edit.OldText.Length <= second.Start,
                $"edits '{first.Edit.Name}' and '{second.Edit.Name}' overlap in '{first.Edit.File}'.");
        }
    }

    private static bool IsTitle(string text) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= LongestTitle && !text.Any(char.IsControl);

    private static void Require(bool condition, string problem)
    {
        if (!condition)
        {
            throw new InvalidRequestException($"The exercise is rejected: {problem}");
        }
    }

    [GeneratedRegex(@"\A[a-z][a-z0-9-]{0,39}\z")]
    private static partial Regex Identifier();

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*){2,}\z")]
    private static partial Regex QualifiedTest();

    [GeneratedRegex(@"\A(?!\.{1,2}\z)[A-Za-z0-9._-]+\z")]
    private static partial Regex PathSegment();

    private sealed record Span(int Group, SourceEdit Edit, int Start);
}
