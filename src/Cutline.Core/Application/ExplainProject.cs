using Cutline.Core.Domain;

namespace Cutline.Core.Application;

/// <param name="Plan">The plan the explanation comes from.</param>
/// <param name="Project">Repository-relative project path.</param>
/// <param name="Order">Position in the plan; null when <c>dotnet test</c> does not run the project.</param>
/// <param name="Impact">The evidence.</param>
public sealed record ProjectExplanation(TestPlan Plan, string Project, int? Order, ChangeImpact Impact);

/// <summary>Explains one plan entry, named by file name without extension or by repository-relative path.</summary>
public sealed class ExplainProject(PlanTests planTests, StringComparer pathComparer)
{
    public async Task<ProjectExplanation> ExecuteAsync(
        PlanRequest request,
        string projectName,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(projectName);
        TestPlan plan = await planTests.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);

        string wanted = projectName.Replace('\\', '/');
        ProjectExplanation[] matches =
        [
            .. plan.Tests
                .Select(test => new ProjectExplanation(plan, test.Project, test.Order, test.Impact))
                .Concat(plan.OutsideTestScope
                    .Select(program => new ProjectExplanation(plan, program.Project, null, program.Impact)))
                .Where(entry => pathComparer.Equals(entry.Project, wanted)
                    || pathComparer.Equals(Path.GetFileNameWithoutExtension(entry.Project), wanted)),
        ];

        return matches switch
        {
            [ProjectExplanation match] => match,
            [] => throw new InvalidRequestException(DescribeMissing(plan, projectName)),
            _ => throw new InvalidRequestException(
                $"'{projectName}' is ambiguous. Use one of these paths: {string.Join(", ", matches.Select(m => m.Project))}"),
        };
    }

    private static string DescribeMissing(TestPlan plan, string projectName)
    {
        string known = string.Join(
            ", ",
            plan.Tests.Select(test => test.Project).Concat(plan.OutsideTestScope.Select(program => program.Project)));
        string message = $"'{projectName}' is not a test project in this plan. Known: {(known.Length == 0 ? "none" : known)}.";
        return plan.UnknownProjects.Count == 0
            ? message
            : $"{message} Projects of unknown role: {string.Join(", ", plan.UnknownProjects.Select(p => p.Path))}.";
    }
}
