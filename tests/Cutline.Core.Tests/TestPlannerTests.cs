using Cutline.Core.Domain;
using static Cutline.Core.Tests.Graphs;

namespace Cutline.Core.Tests;

public sealed class TestPlannerTests
{
    private const int Seed = 20261226;

    private static readonly ProjectFacts[] Storefront =
    [
        TestProject("Api.Tests", LibraryPath("Api")),
        TestProject("Catalog.Tests", LibraryPath("Catalog")),
        TestProject("Identity.Tests", LibraryPath("Identity")),
        Library("Api", LibraryPath("Catalog"), LibraryPath("Identity")),
        Library("Catalog"),
        Library("Identity"),
    ];

    [Fact]
    public void Catalog_change_orders_direct_then_transitive_then_unreached_tests()
    {
        TestPlan plan = Plan(Workspace(Storefront), "src/Catalog/PriceList.cs");

        Assert.Equal(PlanMode.Evidence, plan.Mode);
        Assert.Equal(
            [
                (1, TestPath("Catalog.Tests"), ChangeRelation.Direct),
                (2, TestPath("Api.Tests"), ChangeRelation.Transitive),
                (3, TestPath("Identity.Tests"), ChangeRelation.NoKnownPath),
            ],
            plan.Tests.Select(test => (test.Order, test.Project, test.Impact.Relation)));
        Assert.Equal("src/Catalog/PriceList.cs", Assert.Single(plan.Tests[1].Impact.ChangedInputs).Path);
        Assert.Empty(plan.Tests[2].Impact.ChangedInputs);
    }

    [Fact]
    public void Changed_test_project_comes_first()
    {
        TestPlan plan = Plan(Workspace(Storefront), "src/Catalog/PriceList.cs", "tests/Identity.Tests/PolicyTests.cs");

        Assert.Equal(TestPath("Identity.Tests"), plan.Tests[0].Project);
        Assert.Equal(ChangeRelation.Changed, plan.Tests[0].Impact.Relation);
    }

    [Fact]
    public void Shared_change_falls_back_to_the_full_plan_in_path_order_but_keeps_evidence()
    {
        TestPlan plan = Plan(Workspace(Storefront), "Directory.Build.props", "src/Catalog/PriceList.cs");

        Assert.Equal(PlanMode.FullFallback, plan.Mode);
        Assert.Equal(PlanIssueCode.SharedBuildSettingChanged, Assert.Single(plan.FallbackReasons).Code);
        Assert.Equal(
            [TestPath("Api.Tests"), TestPath("Catalog.Tests"), TestPath("Identity.Tests")],
            plan.Tests.Select(test => test.Project));
        Assert.Equal(ChangeRelation.Direct, plan.Tests[1].Impact.Relation);
        Assert.Equal(ChangeRelation.Unknown, plan.Tests[2].Impact.Relation);
    }

    [Fact]
    public void Graph_issue_causes_fallback_without_any_change_and_is_reported_once()
    {
        var issue = new PlanIssue(PlanIssueCode.ConditionalReference, "common.targets", "detail");
        TestPlan plan = Plan(Workspace(Storefront) with { Issues = [issue, issue] });

        Assert.Equal(PlanMode.FullFallback, plan.Mode);
        Assert.Equal([issue], plan.FallbackReasons);
        Assert.Equal(3, plan.Tests.Count);
    }

    [Fact]
    public void Unknown_input_removes_the_no_known_path_label_but_not_the_ranking()
    {
        TestPlan plan = Plan(Workspace(Storefront), "seed.sql", "src/Catalog/PriceList.cs");

        Assert.Equal(PlanMode.Evidence, plan.Mode);
        Assert.Equal("seed.sql", Assert.Single(plan.UnknownInputs).File.Path);
        Assert.Equal(
            [ChangeRelation.Direct, ChangeRelation.Transitive, ChangeRelation.Unknown],
            plan.Tests.Select(test => test.Impact.Relation));
    }

    [Fact]
    public void Program_under_a_test_folder_is_reported_outside_scope_and_not_planned()
    {
        ProjectFacts integration = TestProject("Integration", LibraryPath("Catalog")) with { Declaration = TestDeclaration.NotDeclared };
        ProjectFacts helper = integration with { Path = "tests/Helper/Helper.csproj", IsExecutable = false };
        ProjectFacts application = integration with { Path = "src/Tool/Tool.csproj" };

        TestPlan plan = Plan(Workspace([.. Storefront, integration, helper, application]), "src/Catalog/PriceList.cs");

        StandaloneProgram program = Assert.Single(plan.OutsideTestScope);
        Assert.Equal(TestPath("Integration"), program.Project);
        Assert.Equal(ChangeRelation.Direct, program.Impact.Relation);
        Assert.Equal(3, plan.Tests.Count);
    }

    [Fact]
    public void Undetermined_project_is_listed_as_unknown()
    {
        ProjectFacts unrestored = TestProject("New.Tests") with { Declaration = TestDeclaration.Undetermined };

        TestPlan plan = Plan(Workspace([.. Storefront, unrestored]));

        Assert.Equal(TestPath("New.Tests"), Assert.Single(plan.UnknownProjects).Path);
        Assert.Empty(plan.OutsideTestScope);
    }

    [Fact]
    public void Test_project_outside_the_solution_is_not_claimed()
    {
        TestPlan plan = Plan(Workspace([.. Storefront, TestProject("Elsewhere.Tests") with { InSolution = false }]));

        Assert.Equal(3, plan.Tests.Count);
    }

    [Fact]
    public void Random_changes_never_drop_or_duplicate_a_declared_test_and_input_order_is_irrelevant()
    {
        string[] files =
        [
            "src/Catalog/a.cs", "src/Identity/b.cs", "src/Api/c.cs", "tests/Api.Tests/d.cs", "README.md",
            "global.json", "src/Api/packages.lock.json", Solution, "db/seed.sql",
        ];
        string[] expected = [.. Storefront.Where(p => p.Declaration == TestDeclaration.Declared).Select(p => p.Path)];
        var random = new Random(Seed);
        for (int round = 0; round < 300; round++)
        {
            string[] changed = [.. files.Where(_ => random.Next(3) == 0)];
            string[] shuffled = [.. changed];
            random.Shuffle(shuffled);
            ProjectFacts[] projects = [.. Storefront];
            random.Shuffle(projects);

            TestPlan plan = Plan(Workspace(Storefront), changed);
            TestPlan reordered = Plan(Workspace(projects), shuffled);

            Assert.Equal(expected, plan.Tests.Select(test => test.Project).Order(StringComparer.Ordinal));
            Assert.Equal(Enumerable.Range(1, expected.Length), plan.Tests.Select(test => test.Order));
            Assert.Equal(
                plan.Tests.Select(test => (test.Project, test.Impact.Relation)),
                reordered.Tests.Select(test => (test.Project, test.Impact.Relation)));
            Assert.All(
                plan.Tests.Where(test => test.Impact.Relation == ChangeRelation.NoKnownPath),
                _ => Assert.All(plan.ChangedInputs, input => Assert.Equal(InputMapping.Project, input.Mapping)));
        }
    }

    private static TestPlan Plan(WorkspaceSnapshot workspace, params string[] changed) =>
        new TestPlanner(StringComparer.Ordinal).Create(workspace, Changes(changed));
}
