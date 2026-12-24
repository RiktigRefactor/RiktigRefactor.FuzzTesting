using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>The candidates that curation picks from, for the checkout as it is now.</summary>
public class PythonCandidateSource(RefactoringSiteFinder siteFinder) : ICandidateSource
{
    const int CandidatesPerRefactoring = 50;

    public async Task<IReadOnlyList<RefactoringAction>> FindAsync(string checkout, int seed, CancellationToken cancellationToken)
    {
        var files = await WorkspaceFiles.ReadTrackedPythonFilesAsync(checkout, cancellationToken);
        var sites = await siteFinder.FindAsync(checkout, files, cancellationToken);
        var generator = new CandidateGenerator(files, seed, sites);
        return [.. generator.Candidates().Take(CandidatesPerRefactoring * generator.RefactoringsWithCandidates.Count)];
    }
}
