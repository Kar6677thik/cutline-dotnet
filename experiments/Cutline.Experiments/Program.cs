using System.Globalization;
using Cutline.Experiments;

const int InvalidRequest = 2;

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, signal) =>
{
    signal.Cancel = true;
    cancellation.Cancel();
};

switch (args)
{
    case ["capture", string tool, string fixture, string results, string repetition, string seed]:
        Directory.CreateDirectory(results);
        await new Capture(Path.GetFullPath(tool), Path.GetFullPath(fixture), results, Number(repetition), Number(seed))
            .RunAsync(cancellation.Token).ConfigureAwait(false);
        return 0;
    case ["manifest", string source, string results, string seed, string command]:
        await new Manifest(Path.GetFullPath(source), Path.GetFullPath(results), command, Number(seed))
            .WriteAsync(cancellation.Token).ConfigureAwait(false);
        return 0;
    case ["solve", string tool, string fixture, string results, string repetition]:
        Directory.CreateDirectory(results);
        await new WhodunitCapture(Path.GetFullPath(tool), Path.GetFullPath(fixture), Path.GetFullPath(results), Number(repetition))
            .RunAsync(cancellation.Token).ConfigureAwait(false);
        return 0;
    case ["solve-manifest", string source, string results, string command]:
        await new WhodunitManifest(Path.GetFullPath(source), Path.GetFullPath(results), command)
            .WriteAsync(cancellation.Token).ConfigureAwait(false);
        return 0;
    default:
        Console.Error.WriteLine("""
            Usage: Cutline.Experiments capture <cutline.dll> <fixture> <results> <repetition> <seed>
                   Cutline.Experiments manifest <source root> <results> <seed> <command>
                   Cutline.Experiments solve <cutline.dll> <exercise> <results> <repetition>
                   Cutline.Experiments solve-manifest <source root> <results> <command>
            """);
        return InvalidRequest;
}

static int Number(string text) => int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
