using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>Which files riktig-cs loads for a workspace: those of its projects and of the projects that they reference.</summary>
public static partial class CSharpWorkspace
{
    /// <param name="workspace">The .sln, .slnx or .csproj, relative to the checkout; anything else holds every file.</param>
    /// <param name="files">Paths relative to the checkout, with forward slashes.</param>
    /// <returns>The files whose nearest project file is one of the workspace's projects.</returns>
    public static IReadOnlyList<string> FilesIn(string checkout, string workspace, IReadOnlyList<string> files)
    {
        var listed = ListedProjects(checkout, workspace);
        if (listed is null)
        {
            return files;
        }

        var projectDirectories = WithReferences(listed).Select(project => Path.GetDirectoryName(Path.GetFullPath(project, checkout))!).ToHashSet(StringComparer.Ordinal);
        return [.. files.Where(file => NearestProjectDirectory(Path.GetFullPath(file, checkout)) is { } directory && projectDirectories.Contains(directory))];
    }

    /// <returns>The directory of the file's project file, or nothing when there is none.</returns>
    public static string ProjectDirectoryOf(string checkout, string file) => NearestProjectDirectory(Path.GetFullPath(file, checkout)) ?? string.Empty;

    static IEnumerable<string>? ListedProjects(string checkout, string workspace)
    {
        var path = Path.GetFullPath(workspace, checkout);
        return Path.GetExtension(path) switch
        {
            ".csproj" => [path],
            ".slnx" => Beside(path, XDocument.Load(path).Descendants("Project").Select(project => (string)project.Attribute("Path")!)),
            ".sln" => Beside(path, ProjectPathInASolution().Matches(File.ReadAllText(path)).Select(match => match.Groups[1].Value)),
            _ => null,
        };
    }

    static IEnumerable<string> Beside(string file, IEnumerable<string> relativePaths) => relativePaths.Select(relative => Path.GetFullPath(relative.Replace('\\', '/'), Path.GetDirectoryName(file)!));

    static HashSet<string> WithReferences(IEnumerable<string> projects)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var next = new Stack<string>(projects);
        while (next.TryPop(out var project))
        {
            if (!File.Exists(project) || !found.Add(project))
            {
                continue;
            }

            var references = XDocument.Load(project).Descendants().Where(element => element.Name.LocalName == "ProjectReference");
            foreach (var reference in Beside(project, references.Select(element => (string)element.Attribute("Include")!)))
            {
                next.Push(reference);
            }
        }

        return found;
    }

    static string? NearestProjectDirectory(string file)
    {
        var directory = Path.GetDirectoryName(file);
        while (directory is not null && !(Directory.Exists(directory) && Directory.EnumerateFiles(directory, "*.csproj").Any()))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory;
    }

    [GeneratedRegex("\"([^\"]+\\.csproj)\"")]
    private static partial Regex ProjectPathInASolution();
}
