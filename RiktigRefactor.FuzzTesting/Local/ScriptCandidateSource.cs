using System.Text.Json;
using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>Finds candidates with a script that parses the sources with their own language's compiler.</summary>
/// <param name="program">What runs the script, such as <c>node</c>.</param>
/// <param name="scriptName">The embedded script, which gets the workspace's directory, a file that lists the sources, and <paramref name="scriptArguments"/>.</param>
/// <param name="workspaceDirectory">The tool's workspace, relative to the checkout; candidates' files are relative to it.</param>
/// <param name="filePatterns">The git pathspecs of the sources.</param>
public class ScriptCandidateSource(string program, string scriptName, string workspaceDirectory, IReadOnlyList<string> filePatterns, IReadOnlyList<string> scriptArguments) : ICandidateSource
{
    public async Task<IReadOnlyList<RefactoringAction>> FindAsync(string checkout, int seed, CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(Path.Combine(checkout, workspaceDirectory));
        var files = new List<string>();
        foreach (var pattern in filePatterns)
        {
            files.AddRange(await Git.ListTrackedFilesAsync(root, pattern, cancellationToken));
        }

        var temporaryDirectory = Directory.CreateTempSubdirectory("riktig-fuzz-sites-");
        try
        {
            var script = Path.Combine(temporaryDirectory.FullName, scriptName);
            await using (var resource = typeof(ScriptCandidateSource).Assembly.GetManifestResourceStream(scriptName)!)
            await using (var scriptFile = File.Create(script))
            {
                await resource.CopyToAsync(scriptFile, cancellationToken);
            }

            var pathList = Path.Combine(temporaryDirectory.FullName, "paths.txt");
            await File.WriteAllLinesAsync(pathList, files.Order(StringComparer.Ordinal), cancellationToken);
            var json = await ProcessRunner.RunCheckedAsync(program, [script, root, pathList, .. scriptArguments], root, cancellationToken: cancellationToken);
            return Candidates(JsonSerializer.Deserialize<Found>(json, JsonSerializerOptions.Web)!, seed);
        }
        finally
        {
            temporaryDirectory.Delete(recursive: true);
        }
    }

    /// <summary>Settles what each site leaves open, by the seed: where a range ends, which of several values an option has, and new names.</summary>
    static List<RefactoringAction> Candidates(Found found, int seed)
    {
        var random = new Random(seed);
        var names = new FreshNameGenerator(random, found.Names);
        var candidates = new List<RefactoringAction>();
        foreach (var site in found.Sites)
        {
            var end = site.Ends is { Count: > 0 } ends ? ends[random.Next(ends.Count)] : site.Start;
            var options = site.Options ?? [];
            foreach (var (option, values) in site.Choices ?? [])
            {
                options[option] = values[random.Next(values.Count)];
            }

            foreach (var (option, style) in site.FreshNames ?? [])
            {
                options[option] = NewName(names, style);
            }

            candidates.Add(new RefactoringAction(site.Refactoring, new Location(site.File, site.Start, end), options));
        }

        return candidates;
    }

    static string NewName(FreshNameGenerator names, string style)
    {
        if (style == "upper")
        {
            return names.NewNameFor("VALUE");
        }

        var name = names.NewNameFor("Value");
        return style == "camel" ? char.ToLowerInvariant(name[0]) + name[1..] : name;
    }

    /// <summary>What a script prints: every identifier in the sources, and the places it found.</summary>
    public record Found(IReadOnlyList<string> Names, IReadOnlyList<Site> Sites);

    public record Site(
        string Refactoring,
        string File,
        Position Start,
        IReadOnlyList<Position>? Ends,
        JsonObject? Options,
        Dictionary<string, IReadOnlyList<string>>? Choices,
        Dictionary<string, string>? FreshNames);
}
