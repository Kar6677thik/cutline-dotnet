namespace Cutline.Core.Domain;

/// <summary>A shortest project-reference path from a project to a changed project.</summary>
/// <param name="Path">Projects from the explained one to the changed one, both included.</param>
/// <param name="EquallyShortPaths">How many paths have this length; more than one means a tie-break was used.</param>
public sealed record ReferenceEvidence(IReadOnlyList<string> Path, long EquallyShortPaths)
{
    public int Distance => Path.Count - 1;
}

/// <summary>
/// Finds shortest reference paths to the nearest changed project. Ties are broken by the ordinally smallest
/// project path at each step, so the same graph always yields the same explanation.
/// </summary>
public sealed class ReferencePathFinder
{
    private readonly Dictionary<string, SortedSet<string>> _references;
    private readonly Dictionary<string, int> _distance;
    private readonly Dictionary<string, long> _pathCount;

    public ReferencePathFinder(
        IReadOnlyCollection<ProjectFacts> projects,
        IEnumerable<string> changedProjects,
        StringComparer pathComparer)
    {
        ArgumentNullException.ThrowIfNull(projects);
        ArgumentNullException.ThrowIfNull(changedProjects);
        _references = new Dictionary<string, SortedSet<string>>(pathComparer);
        _distance = new Dictionary<string, int>(pathComparer);
        _pathCount = new Dictionary<string, long>(pathComparer);

        // References are respelled to match the node, so output never mixes two spellings of one path.
        var spelling = projects.ToDictionary(project => project.Path, project => project.Path, pathComparer);
        var referrers = new Dictionary<string, List<string>>(pathComparer);
        foreach (ProjectFacts project in projects)
        {
            var known = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string reference in project.References)
            {
                if (spelling.TryGetValue(reference, out string? target) && known.Add(target))
                {
                    if (!referrers.TryGetValue(target, out List<string>? list))
                    {
                        referrers[target] = list = [];
                    }

                    list.Add(project.Path);
                }
            }

            _references[project.Path] = known;
        }

        MeasureDistances(changedProjects.Where(spelling.ContainsKey), referrers);
    }

    /// <summary>The evidence for one project, or null when no declared path reaches a changed project.</summary>
    public ReferenceEvidence? Find(string project)
    {
        if (!_distance.TryGetValue(project, out int remaining))
        {
            return null;
        }

        var path = new List<string>(remaining + 1) { project };
        string current = project;
        while (remaining > 0)
        {
            remaining--;
            current = _references[current].First(next => _distance.TryGetValue(next, out int d) && d == remaining);
            path.Add(current);
        }

        return new ReferenceEvidence(path, _pathCount[project]);
    }

    private void MeasureDistances(IEnumerable<string> changedProjects, Dictionary<string, List<string>> referrers)
    {
        var queue = new Queue<string>();
        foreach (string changed in changedProjects)
        {
            if (_distance.TryAdd(changed, 0))
            {
                _pathCount[changed] = 1;
                queue.Enqueue(changed);
            }
        }

        while (queue.TryDequeue(out string? current))
        {
            int next = _distance[current] + 1;
            foreach (string referrer in referrers.GetValueOrDefault(current, []))
            {
                if (_distance.TryAdd(referrer, next))
                {
                    _pathCount[referrer] = 0;
                    queue.Enqueue(referrer);
                }

                if (_distance[referrer] == next)
                {
                    _pathCount[referrer] = SaturatingAdd(_pathCount[referrer], _pathCount[current]);
                }
            }
        }
    }

    // Layered diamonds double the count at every level, so a deep graph could overflow.
    private static long SaturatingAdd(long left, long right) =>
        left > long.MaxValue - right ? long.MaxValue : left + right;
}
