using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Curation;

public static class WorkspaceFiles
{
    static readonly HashSet<string> ExcludedDirectories = ["__pycache__", "build", "dist", "venv", "env"];

    /// <summary>
    /// Whether riktig-py sees the file at <paramref name="relativePath"/> as part of the workspace:
    /// it leaves out hidden, <c>__pycache__</c>, <c>build</c> and <c>dist</c> directories, and virtual environments.
    /// </summary>
    public static bool IsInWorkspace(string relativePath)
    {
        var directories = relativePath.Split('/')[..^1];
        return !directories.Any(directory => directory.StartsWith('.', StringComparison.Ordinal) || ExcludedDirectories.Contains(directory));
    }

    /// <summary>Reads the tracked Python files that riktig-py sees.</summary>
    public static async Task<IReadOnlyList<PythonSourceFile>> ReadTrackedPythonFilesAsync(string repository, CancellationToken cancellationToken)
    {
        var files = new List<PythonSourceFile>();
        foreach (var path in await Git.ListTrackedFilesAsync(repository, "*.py", cancellationToken))
        {
            if (IsInWorkspace(path))
            {
                files.Add(new PythonSourceFile(path, await File.ReadAllTextAsync(Path.Combine(repository, path), cancellationToken)));
            }
        }

        return files;
    }
}
