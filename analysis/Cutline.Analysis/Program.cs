using Cutline.Analysis;

const int InvalidRequest = 2;

if (args is not [string directory] || !File.Exists(Path.Combine(directory, RawData.EventsFile)))
{
    Console.Error.WriteLine($"Usage: Cutline.Analysis <results/run-id>   (a folder with {RawData.EventsFile})");
    return InvalidRequest;
}

string runId = Path.GetFileName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)));
string report = Path.Combine(directory, "report.md");
File.WriteAllText(report, ReportWriter.Write(runId, RawData.Read(directory)));
Console.Out.WriteLine($"wrote {report}");
return 0;
