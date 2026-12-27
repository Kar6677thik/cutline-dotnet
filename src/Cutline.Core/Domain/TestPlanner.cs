namespace Cutline.Core.Domain;

/// <summary>
/// Orders and explains every declared test project. It has no way to leave one out: see ADR-0002.
/// </summary>
public sealed class TestPlanner(StringComparer pathComparer)
{
    private static readonly string[] TestFolderNames = ["test", "tests"];

    public TestPlan Create(WorkspaceSnapshot workspace, ChangeSet changes)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(changes);

        var classifier = new InputClassifier(workspace, pathComparer);
        ClassifiedInput[] inputs =
        [
            .. changes.Files.OrderBy(file => file.Path, StringComparer.Ordinal).Select(classifier.Classify),
        ];

        PlanIssue[] issues =
        [
            .. workspace.Issues
                .Concat(inputs.Select(input => input.Issue).OfType<PlanIssue>())
                .Distinct()
                .OrderBy(issue => issue.Code)
                .ThenBy(issue => issue.Subject, StringComparer.Ordinal)
                .ThenBy(issue => issue.Detail, StringComparer.Ordinal),
        ];
        PlanMode mode = issues.Length > 0 ? PlanMode.FullFallback : PlanMode.Evidence;

        UnknownProject[] unknownProjects =
        [
            .. workspace.UnknownProjects
                .Concat(workspace.Projects
                    .Where(project => project.InSolution && project.Declaration == TestDeclaration.Undetermined)
                    .Select(project => new UnknownProject(
                        project.Path,
                        "not restored, so it is unknown whether a package declares it a test project")))
                .OrderBy(project => project.Path, StringComparer.Ordinal),
        ];

        bool everythingExplained = mode == PlanMode.Evidence
            && inputs.All(input => input.Mapping != InputMapping.Unknown);
        var impact = new ImpactAnalysis(workspace, inputs, everythingExplained, pathComparer);

        IEnumerable<(string Project, ChangeImpact Impact)> tests = workspace.Projects
            .Where(project => project.InSolution && project.Declaration == TestDeclaration.Declared)
            .Select(project => (project.Path, impact.Of(project.Path)));
        IOrderedEnumerable<(string Project, ChangeImpact Impact)> ordered = mode == PlanMode.Evidence
            ? tests
                .OrderBy(test => test.Impact.Evidence?.Distance ?? int.MaxValue)
                .ThenBy(test => test.Project, StringComparer.Ordinal)
            : tests.OrderBy(test => test.Project, StringComparer.Ordinal);

        return new TestPlan(
            workspace.SolutionPath,
            changes.BaseCommit,
            mode,
            issues,
            inputs,
            [.. ordered.Select((test, index) => new PlannedTest(index + 1, test.Project, test.Impact))],
            [
                .. workspace.Projects
                    .Where(IsStandaloneTestProgram)
                    .OrderBy(project => project.Path, StringComparer.Ordinal)
                    .Select(project => new StandaloneProgram(project.Path, impact.Of(project.Path))),
            ],
            unknownProjects);
    }

    private static bool IsStandaloneTestProgram(ProjectFacts project) =>
        project is { InSolution: true, IsExecutable: true, Declaration: TestDeclaration.NotDeclared }
        && project.Path.Split('/')[..^1].Any(folder => TestFolderNames.Contains(folder, StringComparer.OrdinalIgnoreCase));

    private sealed class ImpactAnalysis
    {
        private readonly ReferencePathFinder _finder;
        private readonly ILookup<string, ChangedFile> _changesByProject;
        private readonly bool _everythingExplained;

        public ImpactAnalysis(
            WorkspaceSnapshot workspace,
            IReadOnlyCollection<ClassifiedInput> inputs,
            bool everythingExplained,
            StringComparer pathComparer)
        {
            _everythingExplained = everythingExplained;
            _changesByProject = inputs
                .SelectMany(input => input.Projects, (input, project) => (project, input.File))
                .ToLookup(pair => pair.project, pair => pair.File, pathComparer);
            _finder = new ReferencePathFinder(
                workspace.Projects, _changesByProject.Select(group => group.Key), pathComparer);
        }

        public ChangeImpact Of(string project)
        {
            ReferenceEvidence? evidence = _finder.Find(project);
            ChangeRelation relation = evidence?.Distance switch
            {
                null => _everythingExplained ? ChangeRelation.NoKnownPath : ChangeRelation.Unknown,
                0 => ChangeRelation.Changed,
                1 => ChangeRelation.Direct,
                _ => ChangeRelation.Transitive,
            };
            return new ChangeImpact(relation, evidence, evidence is null ? [] : [.. _changesByProject[evidence.Path[^1]]]);
        }
    }
}
