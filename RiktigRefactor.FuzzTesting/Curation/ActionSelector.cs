using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>Chooses a batch of refactorings that the tool accepts, from random candidates.</summary>
public class ActionSelector(IRiktigPy riktigPy, TextWriter log)
{
    /// <param name="count">How many candidates to accept before running them as a batch.</param>
    /// <param name="maxCandidates">How many candidates to try at most.</param>
    /// <returns>The actions that the tool accepts together as one batch.</returns>
    public async Task<IReadOnlyList<RefactoringAction>> SelectAsync(
        string workspace,
        IEnumerable<PythonSourceFile> files,
        int seed,
        int count,
        int maxCandidates,
        CancellationToken cancellationToken)
    {
        var accepted = new List<RefactoringAction>();
        var tried = 0;
        var errors = 0;
        foreach (var candidate in new CandidateGenerator(files, seed).Candidates())
        {
            if (accepted.Count == count || tried == maxCandidates)
            {
                break;
            }

            tried++;
            var outcome = await riktigPy.TryAsync(workspace, candidate, cancellationToken);
            if (outcome == SingleRefactoringOutcome.Accepted)
            {
                accepted.Add(candidate);
            }
            else if (outcome == SingleRefactoringOutcome.Error)
            {
                errors++;
            }
        }

        log.WriteLine($"Tried {tried} candidates: {accepted.Count} accepted, {errors} failed with an error, the rest refused.");
        var batch = await BatchPruner.PruneAsync(riktigPy, workspace, accepted, log, cancellationToken);
        log.WriteLine($"The batch has {batch.Count} actions.");
        return batch;
    }
}
