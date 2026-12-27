using Cutline.Core.Domain;
using static Cutline.Core.Tests.Graphs;

namespace Cutline.Core.Tests;

public sealed class InputClassifierTests
{
    [Theory]
    [InlineData("Directory.Build.props", PlanIssueCode.SharedBuildSettingChanged)]
    [InlineData("src/directory.build.TARGETS", PlanIssueCode.SharedBuildSettingChanged)]
    [InlineData("Directory.Packages.props", PlanIssueCode.SharedBuildSettingChanged)]
    [InlineData("Directory.Build.rsp", PlanIssueCode.SharedBuildSettingChanged)]
    [InlineData("global.json", PlanIssueCode.SharedBuildSettingChanged)]
    [InlineData("NuGet.Config", PlanIssueCode.SharedBuildSettingChanged)]
    [InlineData(".editorconfig", PlanIssueCode.SharedBuildSettingChanged)]
    [InlineData("ci.runsettings", PlanIssueCode.SharedBuildSettingChanged)]
    [InlineData("build/version.xml", PlanIssueCode.SharedBuildSettingChanged)]
    [InlineData("src/A/packages.lock.json", PlanIssueCode.LockfileChanged)]
    [InlineData(Solution, PlanIssueCode.SolutionChanged)]
    public void Shared_inputs_carry_a_fallback_reason_even_inside_a_project(string path, PlanIssueCode expected)
    {
        WorkspaceSnapshot workspace = Workspace(Library("A")) with { SharedImports = ["build/version.xml"] };

        ClassifiedInput input = Classify(workspace, path);

        Assert.Equal(InputMapping.Shared, input.Mapping);
        Assert.Equal(expected, input.Issue?.Code);
        Assert.Empty(input.Projects);
    }

    [Fact]
    public void Linked_file_belongs_to_every_project_that_names_it()
    {
        WorkspaceSnapshot workspace = Workspace(
            Library("B") with { Inputs = ["shared/Clock.cs"] },
            Library("A") with { Inputs = ["shared/Clock.cs"] });

        Assert.Equal([LibraryPath("A"), LibraryPath("B")], Classify(workspace, "shared/Clock.cs").Projects);
    }

    [Fact]
    public void Deleted_file_belongs_to_the_nearest_project_folder()
    {
        WorkspaceSnapshot workspace = Workspace(
            Library("Outer") with { Path = "src/Outer.csproj" },
            Library("Inner") with { Path = "src/Inner/Inner.csproj" });

        Assert.Equal(["src/Inner/Inner.csproj"], Classify(workspace, "src/Inner/Sub/Old.cs").Projects);
        Assert.Equal(["src/Outer.csproj"], Classify(workspace, "src/Other/Old.cs").Projects);
    }

    [Fact]
    public void Project_at_the_repository_root_owns_unclaimed_files()
    {
        WorkspaceSnapshot workspace = Workspace(Library("Root") with { Path = "Root.csproj" });

        Assert.Equal(["Root.csproj"], Classify(workspace, "docs/notes.md").Projects);
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("src/AB/file.cs")]
    [InlineData("tools/seed.sql")]
    public void File_nobody_claims_is_unknown(string path)
    {
        ClassifiedInput input = Classify(Workspace(Library("A")), path);

        Assert.Equal(InputMapping.Unknown, input.Mapping);
        Assert.Null(input.Issue);
    }

    private static ClassifiedInput Classify(WorkspaceSnapshot workspace, string path) =>
        new InputClassifier(workspace, StringComparer.Ordinal).Classify(new ChangedFile(path, ChangeKind.Deleted));
}
