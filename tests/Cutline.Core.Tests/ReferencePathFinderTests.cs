using Cutline.Core.Domain;
using static Cutline.Core.Tests.Graphs;

namespace Cutline.Core.Tests;

public sealed class ReferencePathFinderTests
{
    private const int Seed = 20261226;

    [Fact]
    public void Shortest_path_wins_over_a_longer_one()
    {
        ProjectFacts[] projects = [TestProject("T", LibraryPath("A"), LibraryPath("C")), Library("A", LibraryPath("B")), Library("B", LibraryPath("C")), Library("C")];

        ReferenceEvidence? evidence = Finder(projects, LibraryPath("C")).Find(TestPath("T"));

        Assert.NotNull(evidence);
        Assert.Equal([TestPath("T"), LibraryPath("C")], evidence.Path);
        Assert.Equal(1, evidence.Distance);
        Assert.Equal(1, evidence.EquallyShortPaths);
    }

    [Fact]
    public void Ties_take_the_ordinally_first_project_and_are_counted()
    {
        ProjectFacts[] projects =
            [TestProject("T", LibraryPath("Zebra"), LibraryPath("Alpha")), Library("Zebra", LibraryPath("Base")), Library("Alpha", LibraryPath("Base")), Library("Base")];

        ReferenceEvidence? evidence = Finder(projects, LibraryPath("Base")).Find(TestPath("T"));

        Assert.NotNull(evidence);
        Assert.Equal([TestPath("T"), LibraryPath("Alpha"), LibraryPath("Base")], evidence.Path);
        Assert.Equal(2, evidence.EquallyShortPaths);
    }

    [Fact]
    public void Tie_between_two_changed_projects_is_counted_too()
    {
        ProjectFacts[] projects = [TestProject("T", LibraryPath("B"), LibraryPath("A")), Library("A"), Library("B")];

        ReferenceEvidence? evidence = Finder(projects, LibraryPath("B"), LibraryPath("A")).Find(TestPath("T"));

        Assert.Equal(LibraryPath("A"), evidence?.Path[^1]);
        Assert.Equal(2, evidence?.EquallyShortPaths);
    }

    [Fact]
    public void Cycles_and_references_to_unknown_projects_do_not_break_the_search()
    {
        ProjectFacts[] projects = [TestProject("T", LibraryPath("A"), LibraryPath("Gone")), Library("A", LibraryPath("B")), Library("B", LibraryPath("A"))];

        Assert.Equal(2, Finder(projects, LibraryPath("B")).Find(TestPath("T"))?.Distance);
        Assert.Null(Finder(projects, LibraryPath("Gone")).Find(TestPath("T")));
    }

    [Fact]
    public void Path_count_saturates_instead_of_overflowing()
    {
        const int Layers = 70; // 2^70 paths do not fit in a long.
        var projects = new List<ProjectFacts> { Library("L0") };
        string previous = LibraryPath("L0");
        for (int layer = 1; layer <= Layers; layer++)
        {
            projects.Add(Library($"L{layer}a", previous));
            projects.Add(Library($"L{layer}b", previous));
            projects.Add(Library($"L{layer}", LibraryPath($"L{layer}a"), LibraryPath($"L{layer}b")));
            previous = LibraryPath($"L{layer}");
        }

        ReferenceEvidence? evidence = Finder([.. projects], LibraryPath("L0")).Find(previous);

        Assert.Equal(long.MaxValue, evidence?.EquallyShortPaths);
        Assert.Equal(2 * Layers, evidence?.Distance);
    }

    [Fact]
    public void Path_comparer_decides_whether_spellings_match()
    {
        ProjectFacts[] projects = [TestProject("T", "SRC/a/A.csproj"), Library("a")];
        string changed = LibraryPath("a").Replace("/a.csproj", "/A.csproj", StringComparison.Ordinal);

        var ignoringCase = new ReferencePathFinder(projects, [changed], StringComparer.OrdinalIgnoreCase);

        Assert.Equal([TestPath("T"), LibraryPath("a")], ignoringCase.Find(TestPath("T"))?.Path);
        Assert.Null(Finder(projects, changed).Find(TestPath("T")));
    }

    [Fact]
    public void Random_graphs_agree_with_exhaustive_path_enumeration()
    {
        var random = new Random(Seed);
        for (int round = 0; round < 300; round++)
        {
            ProjectFacts[] projects = RandomGraph(random, projectCount: random.Next(1, 9));
            string[] changed = [.. projects.Where(_ => random.Next(4) == 0).Select(project => project.Path)];
            ReferencePathFinder finder = Finder(projects, changed);
            var byPath = projects.ToDictionary(project => project.Path);

            foreach (ProjectFacts project in projects)
            {
                List<string[]> all = SimplePaths(project.Path, byPath, [.. changed], []);
                ReferenceEvidence? evidence = finder.Find(project.Path);
                if (all.Count == 0)
                {
                    Assert.Null(evidence);
                    continue;
                }

                int shortest = all.Min(path => path.Length);
                string[][] candidates =
                [
                    .. all.Where(path => path.Length == shortest)
                        .OrderBy(path => string.Join('\n', path), StringComparer.Ordinal),
                ];
                Assert.Equal(candidates[0], evidence?.Path);
                Assert.Equal(candidates.Length, evidence?.EquallyShortPaths);
            }
        }
    }

    private static ReferencePathFinder Finder(ProjectFacts[] projects, params string[] changed) =>
        new(projects, changed, StringComparer.Ordinal);

    private static ProjectFacts[] RandomGraph(Random random, int projectCount) =>
    [
        .. Enumerable.Range(0, projectCount).Select(index => Library(
            $"P{index}",
            [.. Enumerable.Range(0, projectCount).Where(other => other != index && random.Next(3) == 0).Select(other => LibraryPath($"P{other}"))])),
    ];

    private static List<string[]> SimplePaths(
        string current, Dictionary<string, ProjectFacts> projects, HashSet<string> targets, string[] walked)
    {
        string[] path = [.. walked, current];
        if (targets.Contains(current))
        {
            return [path];
        }

        return
        [
            .. projects[current].References
                .Where(next => !path.Contains(next))
                .SelectMany(next => SimplePaths(next, projects, targets, path)),
        ];
    }
}
