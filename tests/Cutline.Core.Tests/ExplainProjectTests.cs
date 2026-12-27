using Cutline.Core.Application;
using Cutline.Core.Domain;
using static Cutline.Core.Tests.Graphs;

namespace Cutline.Core.Tests;

public sealed class ExplainProjectTests
{
    private static readonly PlanRequest Request = new("/repo/App.slnx", "HEAD");

    [Theory]
    [InlineData("Catalog.Tests")]
    [InlineData("tests/Catalog.Tests/Catalog.Tests.csproj")]
    [InlineData(@"tests\Catalog.Tests\Catalog.Tests.csproj")]
    public async Task Finds_a_test_by_name_or_path(string name)
    {
        ProjectExplanation explanation = await ExplainAsync(name, TestProject("Catalog.Tests", LibraryPath("Catalog")), Library("Catalog"));

        Assert.Equal(TestPath("Catalog.Tests"), explanation.Project);
        Assert.Equal(1, explanation.Order);
        Assert.Equal(ChangeRelation.Direct, explanation.Impact.Relation);
    }

    [Fact]
    public async Task Standalone_program_has_no_place_in_the_plan()
    {
        ProjectFacts program = TestProject("Integration") with { Declaration = TestDeclaration.NotDeclared };

        Assert.Null((await ExplainAsync("Integration", program)).Order);
    }

    [Fact]
    public async Task Ambiguous_name_lists_the_candidates()
    {
        var exception = await Assert.ThrowsAsync<InvalidRequestException>(() => ExplainAsync(
            "Unit", TestProject("Unit"), TestProject("Unit") with { Path = "other/tests/Unit.csproj" }));

        Assert.Contains("other/tests/Unit.csproj", exception.Message, StringComparison.Ordinal);
        Assert.Contains(TestPath("Unit"), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_name_lists_known_and_unknown_projects()
    {
        var exception = await Assert.ThrowsAsync<InvalidRequestException>(() => ExplainAsync(
            "Nope", TestProject("Unit"), TestProject("New") with { Declaration = TestDeclaration.Undetermined }));

        Assert.Contains(TestPath("Unit"), exception.Message, StringComparison.Ordinal);
        Assert.Contains($"unknown role: {TestPath("New")}", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bad_revision_stops_before_evaluation()
    {
        var workspaces = new FakeWorkspaces(Workspace());
        var planTests = new PlanTests(new FailingChanges(), workspaces, new TestPlanner(StringComparer.Ordinal));

        await Assert.ThrowsAsync<InvalidRequestException>(
            () => planTests.ExecuteAsync(Request, TestContext.Current.CancellationToken));

        Assert.Null(workspaces.RequestedRoot);
    }

    [Fact]
    public async Task Evaluation_uses_the_root_git_reported()
    {
        var workspaces = new FakeWorkspaces(Workspace());
        var planTests = new PlanTests(new FakeChanges(), workspaces, new TestPlanner(StringComparer.Ordinal));

        await planTests.ExecuteAsync(Request, TestContext.Current.CancellationToken);

        Assert.Equal("/repo", workspaces.RequestedRoot);
    }

    private static Task<ProjectExplanation> ExplainAsync(string name, params ProjectFacts[] projects)
    {
        var planTests = new PlanTests(
            new FakeChanges(), new FakeWorkspaces(Workspace(projects)), new TestPlanner(StringComparer.Ordinal));
        return new ExplainProject(planTests, StringComparer.Ordinal)
            .ExecuteAsync(Request, name, TestContext.Current.CancellationToken);
    }

    private sealed class FakeChanges : IChangeSource
    {
        public Task<RepositoryChanges> ReadAsync(string solutionPath, string baseRevision, CancellationToken cancellationToken) =>
            Task.FromResult(new RepositoryChanges("/repo", Changes("src/Catalog/PriceList.cs")));
    }

    private sealed class FailingChanges : IChangeSource
    {
        public Task<RepositoryChanges> ReadAsync(string solutionPath, string baseRevision, CancellationToken cancellationToken) =>
            throw new InvalidRequestException("no such commit");
    }

    private sealed class FakeWorkspaces(WorkspaceSnapshot snapshot) : IWorkspaceReader
    {
        public string? RequestedRoot { get; private set; }

        public Task<WorkspaceSnapshot> ReadAsync(string solutionPath, string repositoryRoot, CancellationToken cancellationToken)
        {
            RequestedRoot = repositoryRoot;
            return Task.FromResult(snapshot);
        }
    }
}
