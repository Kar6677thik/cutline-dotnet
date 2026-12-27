using System.Globalization;
using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.Cli;

internal enum OutputFormat
{
    /// <summary>Text, coloured only on a terminal that allows it.</summary>
    Default,
    Plain,
    Json,
}

internal abstract record Command;

internal sealed record HelpCommand : Command;

internal sealed record PlanCommand(PlanRequest Request, OutputFormat Format) : Command;

internal sealed record WhyCommand(PlanRequest Request, string Project) : Command;

/// <param name="SolutionPath">Absolute path of the solution file.</param>
/// <param name="Arguments">Checked arguments for <c>dotnet test</c>.</param>
/// <param name="Timeout">Limit for the whole command.</param>
/// <param name="Format">How to print the report.</param>
internal sealed record RunCommand(
    string SolutionPath,
    IReadOnlyList<string> Arguments,
    TimeSpan Timeout,
    OutputFormat Format) : Command;

/// <summary>Parses arguments strictly: unknown, repeated or missing options are errors, never ignored.</summary>
internal static class CommandLine
{
    public const string Usage = """
        Usage:
          cutline plan --solution <path> --base <commit> [--plain|--json]
          cutline why <project> --solution <path> --base <commit>
          cutline run --solution <path> [--timeout-minutes <n>] [--plain|--json] [-- <dotnet test arguments>]

        plan   List every test project with the evidence for its place in the proposed order. Runs no tests.
        why    Explain one project: the shortest reference path to a change, and how ties were broken.
        run    Run 'dotnet test' for the whole solution and report complete results. Skips and reorders nothing.

        The base commit is compared with the working tree, including staged and untracked files.
        Cutline evaluates the solution with MSBuild, which can run code from it. Use trusted solutions only.

        run prints the output of dotnet test to stderr and the report to stdout. It stops after 60 minutes unless told
        otherwise, and keeps results in a per-user cache; set CUTLINE_CACHE_DIR to move it.
        Arguments after '--' may be: --no-build, --no-restore, --nologo, --configuration <name>, -m:<count>.

        Exit codes of plan and why: 0 plan produced, 2 invalid request, 3 git, SDK or solution unusable, 130 cancelled.
        Exit code of run: that of dotnet test. Without a report on stdout: 2 invalid request, 3 dotnet or cache unusable
        or time limit reached, 130 cancelled.

        """;

    public static Command Parse(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 0 || arguments.Any(argument => argument is "--help" or "-h"))
        {
            return new HelpCommand();
        }

        var options = new Options();
        options.Read(arguments.Skip(1));
        switch (arguments[0])
        {
            case "plan":
                options.RejectOperands();
                return new PlanCommand(options.ToRequest(), options.Format);
            case "why":
                if (options.Format != OutputFormat.Default)
                {
                    throw new InvalidRequestException("--plain and --json apply to 'plan' and 'run' only; 'why' is always plain text.");
                }

                return new WhyCommand(options.ToRequest(), options.SingleOperand("project"));
            case "run":
                options.RejectOperands();
                return options.ToRun();
            default:
                throw new InvalidRequestException($"Unknown command '{arguments[0]}'.");
        }
    }

    private sealed class Options
    {
        private const int DefaultTimeoutMinutes = 60;
        private const int LongestTimeoutMinutes = 24 * 60;

        private readonly List<string> _operands = [];
        private string? _solution;
        private string? _base;
        private string? _timeout;
        private string[]? _forwarded;

        public OutputFormat Format { get; private set; }

        public void Read(IEnumerable<string> arguments)
        {
            using IEnumerator<string> remaining = arguments.GetEnumerator();
            while (remaining.MoveNext())
            {
                string argument = remaining.Current;
                switch (argument)
                {
                    case "--solution":
                        _solution = ReadValue(argument, _solution, remaining);
                        break;
                    case "--base":
                        _base = ReadValue(argument, _base, remaining);
                        break;
                    case "--timeout-minutes":
                        _timeout = ReadValue(argument, _timeout, remaining);
                        break;
                    case "--plain":
                        SetFormat(OutputFormat.Plain);
                        break;
                    case "--json":
                        SetFormat(OutputFormat.Json);
                        break;
                    case "--":
                        _forwarded = [.. ReadRest(remaining)];
                        break;
                    default:
                        if (argument.StartsWith('-'))
                        {
                            throw new InvalidRequestException($"Unknown option '{argument}'.");
                        }

                        _operands.Add(argument);
                        break;
                }
            }
        }

        public PlanRequest ToRequest()
        {
            if (_timeout is not null || _forwarded is not null)
            {
                throw new InvalidRequestException("--timeout-minutes and '--' apply to 'run' only.");
            }

            string solution = _solution ?? throw new InvalidRequestException("--solution <path> is required.");
            string revision = _base ?? throw new InvalidRequestException("--base <commit> is required.");
            return new PlanRequest(ExistingSolution(solution), revision);
        }

        public RunCommand ToRun()
        {
            if (_base is not null)
            {
                throw new InvalidRequestException("--base does not apply to 'run', which always runs the whole solution.");
            }

            string solution = _solution ?? throw new InvalidRequestException("--solution <path> is required.");
            string[] forwarded = _forwarded ?? [];
            ForwardedArguments.Check(forwarded);
            return new RunCommand(ExistingSolution(solution), forwarded, Timeout(), Format);
        }

        public void RejectOperands()
        {
            if (_operands.Count > 0)
            {
                throw new InvalidRequestException($"Unexpected argument '{_operands[0]}'.");
            }
        }

        public string SingleOperand(string name) => _operands switch
        {
            [string operand] => operand,
            [] => throw new InvalidRequestException($"<{name}> is required."),
            _ => throw new InvalidRequestException($"Unexpected argument '{_operands[1]}'."),
        };

        private static string ExistingSolution(string solution)
        {
            string fullPath = Path.GetFullPath(solution);
            if (Path.GetExtension(fullPath).ToUpperInvariant() is not (".SLN" or ".SLNX"))
            {
                throw new InvalidRequestException($"'{solution}' is not a .sln or .slnx file.");
            }

            return File.Exists(fullPath)
                ? fullPath
                : throw new InvalidRequestException($"'{solution}' does not exist.");
        }

        private TimeSpan Timeout()
        {
            if (_timeout is null)
            {
                return TimeSpan.FromMinutes(DefaultTimeoutMinutes);
            }

            return int.TryParse(_timeout, NumberStyles.None, CultureInfo.InvariantCulture, out int minutes)
                && minutes is >= 1 and <= LongestTimeoutMinutes
                    ? TimeSpan.FromMinutes(minutes)
                    : throw new InvalidRequestException($"--timeout-minutes needs a whole number from 1 to {LongestTimeoutMinutes}.");
        }

        private void SetFormat(OutputFormat format)
        {
            if (Format != OutputFormat.Default)
            {
                throw new InvalidRequestException("Choose one of --plain and --json, once.");
            }

            Format = format;
        }

        private static IEnumerable<string> ReadRest(IEnumerator<string> remaining)
        {
            while (remaining.MoveNext())
            {
                yield return remaining.Current;
            }
        }

        private static string ReadValue(string option, string? current, IEnumerator<string> remaining)
        {
            if (current is not null)
            {
                throw new InvalidRequestException($"{option} was given twice.");
            }

            return remaining.MoveNext()
                ? remaining.Current
                : throw new InvalidRequestException($"{option} needs a value.");
        }
    }
}
