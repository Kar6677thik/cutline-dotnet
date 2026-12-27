using Cutline.Core.Domain;
using Cutline.Tests.Shared;

namespace Cutline.MSBuild.Tests;

public sealed class MsBuildWorkspaceReaderTests : IDisposable
{
    private const string CatalogTests = "tests/Catalog.Tests/Catalog.Tests.csproj";
    private const string Integration = "tests/Storefront.Integration/Storefront.Integration.csproj";
    private readonly FixtureRepository _repository = new();

    public void Dispose() => _repository.Dispose();

    [Fact]
    public async Task Unrestored_storefront_is_read_completely()
    {
        WorkspaceSnapshot workspace = await ReadAsync();

        Assert.Empty(workspace.Issues);
        Assert.Empty(workspace.UnknownProjects);
        Assert.Equal("Storefront.slnx", workspace.SolutionPath);
        Assert.Contains("Directory.Build.props", workspace.SharedImports);
        Assert.Equal(7, workspace.Projects.Count);
        Assert.All(workspace.Projects, project => Assert.True(project.InSolution));
        Assert.Equal(
            ["tests/Api.Tests/Api.Tests.csproj", CatalogTests, "tests/Identity.Tests/Identity.Tests.csproj"],
            workspace.Projects.Where(p => p.Declaration == TestDeclaration.Declared).Select(p => p.Path));

        ProjectFacts integration = Find(workspace, Integration);
        Assert.Equal(TestDeclaration.NotDeclared, integration.Declaration);
        Assert.True(integration.IsExecutable);
        Assert.False(Find(workspace, "src/Api/Api.csproj").IsExecutable);
    }

    [Fact]
    public async Task References_are_the_declared_ones_only()
    {
        WorkspaceSnapshot workspace = await ReadAsync();

        Assert.Equal(["src/Api/Api.csproj"], Find(workspace, "tests/Api.Tests/Api.Tests.csproj").References);
        Assert.Equal(
            ["src/Catalog/Catalog.csproj", "src/Identity/Identity.csproj"],
            Find(workspace, "src/Api/Api.csproj").References);
        Assert.DoesNotContain("src/Api/Api.csproj", Find(workspace, "tests/Api.Tests/Api.Tests.csproj").Inputs);
    }

    [Fact]
    public async Task Linked_files_are_inputs()
    {
        _repository.Write("shared/Clock.cs", "namespace Shared;\n");
        _repository.Replace(
            "src/Catalog/Catalog.csproj",
            "<Project Sdk=\"Microsoft.NET.Sdk\" />",
            "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><Compile Include=\"../../shared/Clock.cs\" /></ItemGroup></Project>");

        Assert.Contains("shared/Clock.cs", Find(await ReadAsync(), "src/Catalog/Catalog.csproj").Inputs);
    }

    [Theory]
    [InlineData("<ProjectReference Include=\"..\\Catalog\\Catalog.csproj\" Condition=\"'$(Lite)' != 'true'\" />")]
    [InlineData("</ItemGroup><ItemGroup Condition=\"'$(Lite)' == 'true'\"><ProjectReference Include=\"..\\Catalog\\Catalog.csproj\" /></ItemGroup><ItemGroup>")]
    [InlineData("</ItemGroup><Choose><When Condition=\"'$(Lite)' == 'true'\"><ItemGroup><ProjectReference Include=\"..\\Catalog\\Catalog.csproj\" /></ItemGroup></When></Choose><ItemGroup>")]
    [InlineData("</ItemGroup><Target Name=\"AddEdge\"><ItemGroup><ProjectReference Include=\"..\\Catalog\\Catalog.csproj\" /></ItemGroup></Target><ItemGroup>")]
    public async Task Conditional_or_generated_reference_is_an_issue(string reference)
    {
        _repository.Replace("src/Api/Api.csproj", "<ProjectReference Include=\"..\\Catalog\\Catalog.csproj\" />", reference);

        PlanIssue issue = Assert.Single((await ReadAsync()).Issues);

        Assert.Equal(PlanIssueCode.ConditionalReference, issue.Code);
        Assert.Equal("src/Api/Api.csproj", issue.Subject);
    }

    [Fact]
    public async Task Skipped_conditional_import_is_an_issue_and_a_taken_one_is_not()
    {
        _repository.Write("taken.props", "<Project />");
        _repository.Replace(
            "src/Api/Api.csproj",
            "<ItemGroup>",
            "<Import Project=\"../../taken.props\" Condition=\"Exists('../../taken.props')\" />"
                + "<Import Project=\"../../local.props\" Condition=\"Exists('../../local.props')\" /><ItemGroup>");

        PlanIssue issue = Assert.Single((await ReadAsync()).Issues);

        Assert.Equal(PlanIssueCode.ConditionalImport, issue.Code);
        Assert.Contains("local.props", issue.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reference_outside_the_repository_is_an_issue()
    {
        DirectoryInfo outside = Directory.CreateTempSubdirectory("cutline-outside-");
        try
        {
            string external = Path.Combine(outside.FullName, "External.csproj");
            await File.WriteAllTextAsync(external, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>", TestContext.Current.CancellationToken);
            _repository.Replace("src/Api/Api.csproj", "..\\Catalog\\Catalog.csproj", external);

            Assert.Contains((await ReadAsync()).Issues, issue => issue.Code == PlanIssueCode.ExternalReference);
        }
        finally
        {
            outside.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Broken_project_is_unknown_and_the_others_are_still_read()
    {
        _repository.Write("src/Identity/Identity.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"><Broken");

        WorkspaceSnapshot workspace = await ReadAsync();

        Assert.Equal("src/Identity/Identity.csproj", Assert.Single(workspace.UnknownProjects).Path);
        Assert.Contains(workspace.Issues, issue => issue.Code == PlanIssueCode.GraphEvaluationFailed);
        Assert.Contains(workspace.Issues, issue => issue.Code == PlanIssueCode.ProjectEvaluationFailed);
        Assert.Equal(3, workspace.Projects.Count(project => project.Declaration == TestDeclaration.Declared));
        Assert.All(workspace.Issues, issue => Assert.DoesNotContain(_repository.Root, issue.Detail, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Missing_project_and_reference_cycle_fail_the_graph()
    {
        _repository.Delete("src/Identity/Identity.csproj");
        Assert.Contains((await ReadAsync()).Issues, issue => issue.Code == PlanIssueCode.GraphEvaluationFailed);

        _repository.Git("checkout", "-q", "--", ".");
        _repository.Replace(
            "src/Catalog/Catalog.csproj",
            "<Project Sdk=\"Microsoft.NET.Sdk\" />",
            "<Project Sdk=\"Microsoft.NET.Sdk\"><ItemGroup><ProjectReference Include=\"../Api/Api.csproj\" /></ItemGroup></Project>");
        WorkspaceSnapshot workspace = await ReadAsync();
        Assert.Contains(workspace.Issues, issue => issue.Code == PlanIssueCode.GraphEvaluationFailed);
        Assert.Equal(7, workspace.Projects.Count);
    }

    [Theory]
    [InlineData("<IsTestProject>false</IsTestProject>", true, TestDeclaration.NotDeclared)]
    [InlineData("<IsTestProject>true</IsTestProject>", false, TestDeclaration.Declared)]
    [InlineData("", false, TestDeclaration.Undetermined)]
    public async Task Declaration_follows_the_property_then_the_test_sdk(string property, bool testSdk, TestDeclaration expected)
    {
        _repository.Replace(CatalogTests, "<OutputType>Exe</OutputType>", "<OutputType>Exe</OutputType>" + property);
        if (!testSdk)
        {
            _repository.Replace(CatalogTests, "<PackageReference Include=\"Microsoft.NET.Test.Sdk\" />", string.Empty);
        }

        Assert.Equal(expected, Find(await ReadAsync(), CatalogTests).Declaration);
    }

    [Fact]
    public async Task Multi_targeted_project_is_one_project()
    {
        _repository.Replace(
            "src/Api/Api.csproj",
            "<ItemGroup>",
            "<PropertyGroup><TargetFramework /><TargetFrameworks>net9.0;net10.0</TargetFrameworks></PropertyGroup><ItemGroup>");

        WorkspaceSnapshot workspace = await ReadAsync();

        Assert.Empty(workspace.Issues);
        Assert.Equal(7, workspace.Projects.Count);
        Assert.Equal(2, Find(workspace, "src/Api/Api.csproj").References.Count);
    }

    [Fact]
    public async Task Unreadable_solution_is_an_environment_failure()
    {
        _repository.Write("Storefront.slnx", "<Solution><Project");

        await Assert.ThrowsAsync<EnvironmentFailureException>(ReadAsync);
    }

    [Fact]
    public async Task Classic_solution_format_is_supported()
    {
        _repository.Write("Classic.sln", """

            Microsoft Visual Studio Solution File, Format Version 12.00
            Project("{9A19103F-16F7-4668-BE54-9A1E7A4F7556}") = "Catalog", "src\Catalog\Catalog.csproj", "{11111111-1111-1111-1111-111111111111}"
            EndProject
            Global
            EndGlobal
            """);

        WorkspaceSnapshot workspace = await new MsBuildWorkspaceReader(StringComparer.Ordinal).ReadAsync(
            Path.Combine(_repository.Root, "Classic.sln"), _repository.Root, TestContext.Current.CancellationToken);

        Assert.Equal("src/Catalog/Catalog.csproj", Assert.Single(workspace.Projects).Path);
    }

    private static ProjectFacts Find(WorkspaceSnapshot workspace, string path) =>
        Assert.Single(workspace.Projects, project => project.Path == path);

    private Task<WorkspaceSnapshot> ReadAsync() => new MsBuildWorkspaceReader(StringComparer.Ordinal)
        .ReadAsync(_repository.Solution, _repository.Root, TestContext.Current.CancellationToken);
}
