using System.Globalization;
using System.Text;
using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.Cli;

/// <summary>Stable text output: line feeds on every platform, ASCII only, no animation.</summary>
internal sealed partial class TextFormatter(bool useColor)
{
    private const string Emphasis = "\u001b[1m";
    private const string Reset = "\u001b[0m";

    public string FormatPlan(TestPlan plan)
    {
        var text = new StringBuilder();
        AppendHeader(text, plan);

        string order = plan.Mode == PlanMode.Evidence ? "Proposed order" : "Full plan, unranked";
        AppendHeading(text, $"{order}: {plan.Tests.Count} declared test project(s), none skipped, no tests were run");
        foreach (PlannedTest test in plan.Tests)
        {
            AppendLine(text, 1, $"{test.Order}. {test.Project} [{Labels.Of(test.Impact.Relation)}]");
            AppendImpact(text, 2, test.Impact);
        }

        if (plan.OutsideTestScope.Count > 0)
        {
            AppendHeading(text, "Outside xUnit scope: standalone programs that dotnet test does not run");
            foreach (StandaloneProgram program in plan.OutsideTestScope)
            {
                AppendLine(text, 1, $"- {program.Project} [{Labels.Of(program.Impact.Relation)}]");
                AppendImpact(text, 2, program.Impact);
                AppendLine(text, 2, $"command: {StandaloneCommand.Text(program.Project)}");
            }
        }

        if (plan.UnknownProjects.Count > 0)
        {
            AppendHeading(text, "Unknown projects: these may contain tests");
            foreach (UnknownProject project in plan.UnknownProjects)
            {
                AppendLine(text, 1, $"- {project.Path}: {project.Reason}");
            }
        }

        ClassifiedInput[] unknownInputs = [.. plan.UnknownInputs];
        if (unknownInputs.Length > 0)
        {
            AppendHeading(text, "Unknown inputs: no evaluated project claims these files");
            foreach (ClassifiedInput input in unknownInputs)
            {
                AppendLine(text, 1, $"- {Describe(input.File)}");
            }
        }

        return text.ToString();
    }

    public string FormatExplanation(ProjectExplanation explanation)
    {
        var text = new StringBuilder();
        AppendHeader(text, explanation.Plan);
        text.Append('\n');
        AppendLine(text, 0, $"project: {explanation.Project}");
        AppendLine(text, 0, explanation.Order is { } order
            ? $"place: {order} of {explanation.Plan.Tests.Count}"
            : $"place: outside xUnit scope; dotnet test does not run it. Command: {StandaloneCommand.Text(explanation.Project)}");
        AppendLine(text, 0, $"relation: {Labels.Of(explanation.Impact.Relation)}");
        AppendImpact(text, 0, explanation.Impact);

        if (explanation.Impact.Evidence is { } evidence)
        {
            AppendLine(text, 0, $"distance: {evidence.Distance} project reference(s)");
            AppendLine(text, 0, evidence.EquallyShortPaths > 1
                ? $"tie-break: {evidence.EquallyShortPaths.ToString(CultureInfo.InvariantCulture)} equally short paths; "
                    + "took the first project path in ordinal order at each step"
                : "tie-break: not needed, this is the only shortest path");
        }

        return text.ToString();
    }

    private void AppendHeader(StringBuilder text, TestPlan plan)
    {
        AppendLine(text, 0, $"solution: {plan.Solution}");
        AppendLine(text, 0, $"base: {plan.BaseCommit}");
        AppendLine(text, 0, $"changed inputs: {plan.ChangedInputs.Count}");
        AppendLine(text, 0, $"mode: {Labels.Of(plan.Mode)}");
        if (plan.FallbackReasons.Count > 0)
        {
            AppendHeading(text, "Fallback reasons: the graph cannot support a ranking");
            foreach (PlanIssue issue in plan.FallbackReasons)
            {
                AppendLine(text, 1, $"- {Labels.Of(issue.Code)}: {issue.Subject}: {issue.Detail}");
            }
        }
    }

    private static void AppendImpact(StringBuilder text, int indent, ChangeImpact impact)
    {
        if (impact.Evidence is { } evidence)
        {
            AppendLine(text, indent, $"path: {string.Join(" -> ", evidence.Path.Select(Path.GetFileNameWithoutExtension))}");
            foreach (ChangedFile file in impact.ChangedInputs)
            {
                AppendLine(text, indent, $"changed: {Describe(file)}");
            }

            return;
        }

        AppendLine(text, indent, impact.Relation == ChangeRelation.Unknown
            ? "no reference path found, and some inputs or graph facts are unknown"
            : "no reference path to a changed input; this does not prove the project is unaffected");
    }

    private static string Describe(ChangedFile file) => $"{file.Path} ({Labels.Of(file.Kind)})";

    private void AppendHeading(StringBuilder text, string heading) =>
        text.Append('\n').Append(useColor ? Emphasis : string.Empty).Append(heading)
            .Append(useColor ? Reset : string.Empty).Append('\n');

    private static void AppendLine(StringBuilder text, int indent, string line) =>
        text.Append(' ', indent * 2).Append(line).Append('\n');
}
