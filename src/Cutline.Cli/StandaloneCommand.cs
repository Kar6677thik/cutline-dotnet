namespace Cutline.Cli;

/// <summary>The command a user would type to run a program that is not a test project. Cutline only prints it.</summary>
internal static class StandaloneCommand
{
    public static string[] Arguments(string project) => ["dotnet", "run", "--project", project];

    public static string Text(string project) => Text(Arguments(project));

    public static string Text(IEnumerable<string> arguments) => string.Join(
        ' ',
        arguments.Select(argument => argument.Contains(' ', StringComparison.Ordinal) ? $"\"{argument}\"" : argument));
}
