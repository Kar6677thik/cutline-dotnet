using System.Text.RegularExpressions;
using Cutline.Core.Domain;

namespace Cutline.Cli;

/// <summary>
/// The <c>dotnet test</c> arguments a user may add. It is a list of what is known to be safe: most other options can
/// filter tests, move results or replace the logger, and then the run would no longer be the complete one it claims to be.
/// </summary>
internal static partial class ForwardedArguments
{
    public const string Supported = "--no-build, --no-restore, --nologo, --configuration <name>, -m:<count>";

    public static void Check(IReadOnlyList<string> arguments)
    {
        for (int index = 0; index < arguments.Count; index++)
        {
            string argument = arguments[index];
            switch (argument)
            {
                case "--no-build" or "--no-restore" or "--nologo":
                    break;
                case "-c" or "--configuration":
                    index++;
                    if (index == arguments.Count || !ConfigurationName().IsMatch(arguments[index]))
                    {
                        throw new InvalidRequestException($"{argument} needs a configuration name.");
                    }

                    break;
                default:
                    if (!WorkerCount().IsMatch(argument))
                    {
                        throw new InvalidRequestException(
                            $"'{argument}' is not passed on to dotnet test, because it could change which tests run or where "
                            + $"results go. Supported after '--': {Supported}.");
                    }

                    break;
            }
        }
    }

    // MSBuild reads ';' and '%' in property values, so a name with them could set more than the configuration.
    [GeneratedRegex(@"\A[A-Za-z0-9_][A-Za-z0-9_. -]*\z")]
    private static partial Regex ConfigurationName();

    [GeneratedRegex(@"\A(-m|-maxcpucount|--maxcpucount):[1-9][0-9]{0,3}\z")]
    private static partial Regex WorkerCount();
}
