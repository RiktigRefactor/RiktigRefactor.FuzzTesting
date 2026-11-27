namespace RiktigRefactor.FuzzTesting.Tests;

public static class RepositoryPaths
{
    public static string Root { get; } = FindRoot();

    /// <summary>The riktig-py built in a sibling clone of RiktigRefactor.Python, if there is one.</summary>
    public static string? SiblingRiktigPy => SiblingVirtualEnvironmentFile("riktig-py");

    /// <summary>The Python of that sibling clone's virtual environment, if there is one.</summary>
    public static string? SiblingPython => SiblingVirtualEnvironmentFile("python");

    static string? SiblingVirtualEnvironmentFile(string name)
    {
        var virtualEnvironment = Path.Combine(Root, "..", "RiktigRefactor.Python", ".venv");
        string[] candidates = [Path.Combine(virtualEnvironment, "Scripts", $"{name}.exe"), Path.Combine(virtualEnvironment, "bin", name)];
        return candidates.FirstOrDefault(File.Exists);
    }

    static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RiktigRefactor.FuzzTesting.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("No RiktigRefactor.FuzzTesting.slnx above the test output directory.");
    }
}
