namespace Cutline.MSBuild;

/// <summary>Finds the folder a run belongs to: the repository around the solution, or the solution folder without one.</summary>
public static class TargetFolder
{
    public static string Find(string solutionPath)
    {
        string solutionFolder = Path.GetDirectoryName(Path.GetFullPath(solutionPath))!;
        for (DirectoryInfo? folder = new(solutionFolder); folder is not null; folder = folder.Parent)
        {
            // A worktree or submodule has a .git file instead of a folder.
            if (Path.Exists(Path.Combine(folder.FullName, ".git")))
            {
                return folder.FullName;
            }
        }

        return solutionFolder;
    }
}
