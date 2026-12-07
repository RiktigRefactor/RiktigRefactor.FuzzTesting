using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>Chooses a batch of refactorings that the tool accepts, from random candidates.</summary>
public class ActionSelector(IRiktigPy riktigPy, TextWriter log)
{
    /// <param name="sites">Where the refactorings other than rename and Extract Non-capturing Lambda / IIFE might apply.</param>
    /// <param name="countPerRefactoring">How many candidates of each refactoring to put in the batch; places that one can't fill go to the others.</param>
    /// <param name="maxCandidates">How many candidates to try at most; by default, 25 times the batch size.</param>
    /// <param name="candidateTimeLimit">How long one candidate may take; a candidate that takes longer is killed and skipped.</param>
    /// <param name="selectionTimeLimit">How long all the candidates may take together; when it is up, selection stops with the candidates accepted so far.</param>
    /// <returns>The actions that the tool accepts together as one batch.</returns>
    public async Task<IReadOnlyList<RefactoringAction>> SelectAsync(
        string workspace,
        IEnumerable<PythonSourceFile> files,
        IEnumerable<RefactoringAction> sites,
        int seed,
        int countPerRefactoring,
        int? maxCandidates,
        TimeSpan candidateTimeLimit,
        TimeSpan selectionTimeLimit,
        CancellationToken cancellationToken)
    {
        using var selectionTimeLimitSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        selectionTimeLimitSource.CancelAfter(selectionTimeLimit);
        var generator = new CandidateGenerator(files, seed, sites);
        var batchSize = countPerRefactoring * generator.RefactoringsWithCandidates.Count;
        var accepted = new AcceptedCandidates(generator.RefactoringsWithCandidates, batchSize);
        var candidateLimit = maxCandidates ?? (batchSize * 25);
        var tried = 0;
        var errors = 0;
        var timedOut = 0;
        foreach (var candidate in generator.Candidates())
        {
            if (accepted.FillsEveryShare || tried == candidateLimit)
            {
                break;
            }

            if (accepted.HasEnoughOf(candidate.Refactoring))
            {
                continue;
            }

            if (selectionTimeLimitSource.IsCancellationRequested)
            {
                log.WriteLine($"Stopped selecting after the {selectionTimeLimit} limit on selection.");
                break;
            }

            tried++;
            var outcome = await TryOrStopAsync(workspace, candidate, candidateTimeLimit, selectionTimeLimitSource.Token, cancellationToken);
            if (outcome == SingleRefactoringOutcome.Accepted)
            {
                accepted.Add(candidate);
            }
            else if (outcome == SingleRefactoringOutcome.Error)
            {
                errors++;
            }
            else if (outcome == SingleRefactoringOutcome.TimedOut)
            {
                timedOut++;
                log.WriteLine($"Skipped a candidate that ran past {candidateTimeLimit}: {candidate.Describe()}");
            }
        }

        log.WriteLine($"Tried {tried} candidates: {accepted.Total} accepted, {errors} failed with an error, {timedOut} timed out, the rest refused.");
        var batch = await BatchPruner.PruneAsync(riktigPy, workspace, accepted.TakeBatch(), log, cancellationToken);
        log.WriteLine($"The batch has {batch.Count} actions.");
        foreach (var refactoring in generator.RefactoringsWithCandidates)
        {
            log.WriteLine($"  {refactoring}: {accepted.CountOf(refactoring)} accepted, {batch.Count(action => action.Refactoring == refactoring)} in the batch");
        }
        return batch;
    }

    /// <returns>The outcome; when the limit on selection ends the attempt, a timeout, which counts as skipped.</returns>
    async Task<SingleRefactoringOutcome> TryOrStopAsync(
        string workspace,
        RefactoringAction candidate,
        TimeSpan candidateTimeLimit,
        CancellationToken selectionToken,
        CancellationToken cancellationToken)
    {
        try
        {
            return await riktigPy.TryAsync(workspace, candidate, candidateTimeLimit, selectionToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SingleRefactoringOutcome.TimedOut;
        }
    }
}
