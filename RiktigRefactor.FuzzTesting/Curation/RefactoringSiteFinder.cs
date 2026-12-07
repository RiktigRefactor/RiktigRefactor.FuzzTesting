using System.Text.Json;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>Finds the places where refactorings other than rename and Extract Non-capturing Lambda / IIFE might be accepted, by parsing the files with Python.</summary>
public class RefactoringSiteFinder(string pythonPath)
{
    const string ScriptName = "find_refactoring_sites.py";

    public async Task<IReadOnlyList<RefactoringAction>> FindAsync(string workspace, IEnumerable<PythonSourceFile> files, CancellationToken cancellationToken)
    {
        var temporaryDirectory = Directory.CreateTempSubdirectory("riktig-fuzz-sites-");
        try
        {
            var script = Path.Combine(temporaryDirectory.FullName, ScriptName);
            await using (var resource = typeof(RefactoringSiteFinder).Assembly.GetManifestResourceStream(ScriptName)!)
            await using (var scriptFile = File.Create(script))
            {
                await resource.CopyToAsync(scriptFile, cancellationToken);
            }

            var pathList = Path.Combine(temporaryDirectory.FullName, "paths.txt");
            await File.WriteAllLinesAsync(pathList, files.Select(file => file.Path).Order(StringComparer.Ordinal), cancellationToken);
            var json = await ProcessRunner.RunCheckedAsync(pythonPath, ["-I", script, workspace, pathList], cancellationToken: cancellationToken);
            return JsonSerializer.Deserialize<List<RefactoringAction>>(json, CorpusJson.Options)!;
        }
        finally
        {
            temporaryDirectory.Delete(recursive: true);
        }
    }
}
