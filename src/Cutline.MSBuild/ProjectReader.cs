using Cutline.Core.Domain;
using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;

namespace Cutline.MSBuild;

/// <summary>Merges the evaluations of one project file, one per target framework, into domain facts.</summary>
internal sealed class ProjectReader(IReadOnlyList<Project> variants, RepositoryPaths paths)
{
    private const string ProjectReferenceItem = "ProjectReference";
    private const string PackageReferenceItem = "PackageReference";
    private const string TestSdkPackage = "Microsoft.NET.Test.Sdk";

    private readonly string _path = paths.ToRelative(variants[0].FullPath);

    /// <summary>Repository files the project imports, without the ones restore generates.</summary>
    public IEnumerable<string> RepositoryImports => RepositoryRoots()
        .Select(root => paths.ToRelative(root.FullPath))
        .Where(import => import != _path);

    public ProjectFacts ReadFacts(bool inSolution) => new(
        _path,
        ReadDeclaration(),
        variants.Any(variant => variant.GetPropertyValue("OutputType").EndsWith("exe", StringComparison.OrdinalIgnoreCase)),
        inSolution,
        [.. ReferencedPaths().Select(paths.ToRelative).Distinct()],
        [.. ReadInputs()]);

    public IEnumerable<PlanIssue> FindIssues()
    {
        foreach (string external in ReferencedPaths().Where(path => !paths.Contains(path)).Distinct())
        {
            yield return new PlanIssue(
                PlanIssueCode.ExternalReference,
                _path,
                $"references {Path.GetFileName(external)} outside the repository, whose changes git cannot show");
        }

        var evaluatedImports = variants
            .SelectMany(variant => variant.ImportsIncludingDuplicates)
            .Select(import => import.ImportingElement)
            .ToHashSet();
        foreach (ProjectElement element in RepositoryRoots().SelectMany(root => root.AllChildren))
        {
            string file = paths.ToRelative(element.ContainingProject.FullPath);
            if (element is ProjectItemElement { ItemType: ProjectReferenceItem } && IsConditional(element))
            {
                yield return new PlanIssue(
                    PlanIssueCode.ConditionalReference,
                    file,
                    "a project reference depends on a condition or target, so other builds may have other edges");
            }
            else if (element is ProjectImportElement import && !evaluatedImports.Contains(import) && IsConditional(import))
            {
                yield return new PlanIssue(
                    PlanIssueCode.ConditionalImport,
                    file,
                    $"the conditional import of {import.Project} was not evaluated");
            }
        }
    }

    private TestDeclaration ReadDeclaration()
    {
        string[] declared =
        [
            .. variants.Select(variant => variant.GetPropertyValue("IsTestProject")).Where(value => value.Length > 0),
        ];
        if (declared.Any(value => value.Equals("true", StringComparison.OrdinalIgnoreCase)))
        {
            return TestDeclaration.Declared;
        }

        if (declared.Length > 0)
        {
            return TestDeclaration.NotDeclared;
        }

        ProjectItem[] packages =
        [
            .. variants
                .SelectMany(variant => variant.GetItems(PackageReferenceItem))
                .Where(package => package.GetMetadataValue("IsImplicitlyDefined") != "true"),
        ];
        if (packages.Any(package => package.EvaluatedInclude.Equals(TestSdkPackage, StringComparison.OrdinalIgnoreCase)))
        {
            return TestDeclaration.Declared;
        }

        // Only the file that restore generates sets this property. ProjectAssetsFile is no signal: the SDK always sets it.
        bool restored = variants.Any(variant => variant.GetPropertyValue("RestoreSuccess").Length > 0);
        return packages.Length > 0 && !restored ? TestDeclaration.Undetermined : TestDeclaration.NotDeclared;
    }

    private IEnumerable<string> ReferencedPaths() => variants
        .SelectMany(variant => variant.GetItems(ProjectReferenceItem))
        .Select(reference => reference.GetMetadataValue("FullPath"));

    private SortedSet<string> ReadInputs()
    {
        var inputs = new SortedSet<string>(StringComparer.Ordinal);
        foreach (ProjectItem item in variants.SelectMany(variant => variant.Items))
        {
            // Referenced projects are edges. Counting them as inputs would make every referrer look changed.
            string candidate = item.ItemType switch
            {
                ProjectReferenceItem or PackageReferenceItem or "PackageVersion" or "Using" => string.Empty,
                "Reference" => HintPath(item),
                _ => item.GetMetadataValue("FullPath"),
            };
            if (candidate.Length > 0 && paths.Contains(candidate))
            {
                inputs.Add(paths.ToRelative(candidate));
            }
        }

        return inputs;
    }

    private static string HintPath(ProjectItem reference)
    {
        string hint = reference.GetMetadataValue("HintPath");
        return hint.Length == 0 ? string.Empty : Path.GetFullPath(Path.Combine(reference.Project.DirectoryPath, hint));
    }

    private IEnumerable<ProjectRootElement> RepositoryRoots() => variants
        .SelectMany(variant => variant.Imports
            .Select(import => import.ImportedProject)
            .Where(root => !IsRestoreOutput(variant, root.FullPath))
            .Prepend(variant.Xml))
        .Where(root => paths.Contains(root.FullPath))
        .Distinct();

    private static bool IsRestoreOutput(Project project, string file)
    {
        string folder = project.GetPropertyValue("MSBuildProjectExtensionsPath");
        return folder.Length > 0 && file.StartsWith(folder, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsConditional(ProjectElement element)
    {
        for (ProjectElement? current = element; current is not null and not ProjectRootElement; current = current.Parent)
        {
            if (current is ProjectChooseElement or ProjectWhenElement or ProjectOtherwiseElement or ProjectTargetElement
                || !string.IsNullOrWhiteSpace(current.Condition))
            {
                return true;
            }
        }

        return false;
    }
}
