using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>Finds the places in a checkout, as it is now, where refactorings might apply.</summary>
public interface ICandidateSource
{
    /// <returns>The same candidates in the same order for the same files and seed.</returns>
    Task<IReadOnlyList<RefactoringAction>> FindAsync(string checkout, int seed, CancellationToken cancellationToken);
}
