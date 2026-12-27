using Cutline.Core.Domain;

namespace Cutline.Cli;

/// <summary>
/// The machine-readable contract. It is written field by field so that renaming a domain type cannot change it.
/// Adding a field is compatible; anything else needs a new <see cref="SchemaVersion"/>.
/// </summary>
internal static class JsonPlanFormatter
{
    private const int SchemaVersion = 1;

    public static string Format(TestPlan plan) => JsonOutput.Serialize(
        new
        {
            SchemaVersion,
            plan.Solution,
            plan.BaseCommit,
            Mode = Labels.Of(plan.Mode),
            TestsRun = false,
            FallbackReasons = plan.FallbackReasons.Select(issue => new
            {
                Code = Labels.Of(issue.Code),
                issue.Subject,
                issue.Detail,
            }),
            ChangedInputs = plan.ChangedInputs.Select(input => new
            {
                input.File.Path,
                Change = Labels.Of(input.File.Kind),
                Mapping = Labels.Of(input.Mapping),
                input.Projects,
            }),
            Tests = plan.Tests.Select(test => new
            {
                test.Order,
                test.Project,
                Relation = Labels.Of(test.Impact.Relation),
                Evidence = Evidence(test.Impact),
            }),
            OutsideTestScope = plan.OutsideTestScope.Select(program => new
            {
                program.Project,
                Relation = Labels.Of(program.Impact.Relation),
                Evidence = Evidence(program.Impact),
                Command = StandaloneCommand.Arguments(program.Project),
            }),
            UnknownInputs = plan.UnknownInputs.Select(input => input.File.Path),
            UnknownProjects = plan.UnknownProjects.Select(project => new { project.Path, project.Reason }),
        });

    private static object? Evidence(ChangeImpact impact) => impact.Evidence is not { } evidence
        ? null
        : new
        {
            evidence.Distance,
            evidence.Path,
            evidence.EquallyShortPaths,
            ChangedInputs = impact.ChangedInputs.Select(file => file.Path),
        };
}
