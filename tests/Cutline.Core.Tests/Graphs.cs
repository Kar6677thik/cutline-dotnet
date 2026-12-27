using Cutline.Core.Domain;

namespace Cutline.Core.Tests;

/// <summary>Builds small workspaces. A project named "A" lives at src/A/A.csproj, or tests/A/A.csproj for tests.</summary>
internal static class Graphs
{
    public const string Solution = "App.slnx";

    public static ProjectFacts Library(string name, params string[] references) =>
        new($"src/{name}/{name}.csproj", TestDeclaration.NotDeclared, false, true, references, []);

    public static ProjectFacts TestProject(string name, params string[] references) =>
        new($"tests/{name}/{name}.csproj", TestDeclaration.Declared, true, true, references, []);

    public static WorkspaceSnapshot Workspace(params ProjectFacts[] projects) => new(Solution, projects, [], [], []);

    public static ChangeSet Changes(params string[] paths) =>
        new("base", [.. paths.Select(path => new ChangedFile(path, ChangeKind.Modified))]);

    public static string LibraryPath(string name) => $"src/{name}/{name}.csproj";

    public static string TestPath(string name) => $"tests/{name}/{name}.csproj";
}
