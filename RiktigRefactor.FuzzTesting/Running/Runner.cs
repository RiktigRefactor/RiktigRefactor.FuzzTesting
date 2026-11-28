using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Running;

/// <summary>Runs one corpus entry, following "A run" in the design.</summary>
/// <param name="log">Where progress goes.</param>
public class Runner(IGitHub gitHub, IRiktigPy riktigPy, TextWriter log)
{
    public const string BranchPrefix = "riktig-fuzz/";

    /// <summary>Runs the entry, and deletes the branches it pushed, however the run ends.</summary>
    /// <returns>The verdict; a failure of git, gh or the network is an <see cref="RunVerdict.Error"/> outcome, not an exception.</returns>
    public async Task<RunOutcome> RunAsync(RunRequest request, CancellationToken cancellationToken)
    {
        if (!RunRequest.IsValidRunId(request.RunId))
        {
            throw new ArgumentException($"The run id '{request.RunId}' can't be part of a branch name.", nameof(request));
        }

        var clone = Path.Combine(request.WorkDirectory, request.Entry.Fork.Split('/')[^1]);
        var pushedBranches = new PushedBranches(clone);
        try
        {
            Git.DeleteCloneDirectory(clone);
            await gitHub.CloneAsync(request.Entry.Fork, clone, cancellationToken);
            return await RunCloneAsync(request, clone, pushedBranches, cancellationToken);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.WriteLine(e);
            return new RunOutcome(RunVerdict.Error, e.Message);
        }
        finally
        {
            await DeleteBranchesAsync(pushedBranches);
        }
    }

    async Task<RunOutcome> RunCloneAsync(RunRequest request, string clone, PushedBranches pushedBranches, CancellationToken cancellationToken)
    {
        var entry = request.Entry;
        await Git.CheckoutDetachedAsync(clone, entry.BaseCommit, cancellationToken);
        var baselineBranch = $"{BranchPrefix}{request.RunId}/baseline";
        await pushedBranches.PushAsync(entry.BaseCommit, baselineBranch, cancellationToken);

        var refactoredBranch = $"{BranchPrefix}{request.RunId}/refactored";
        var attempt = await RefactorAndPushAsync(clone, entry, pushedBranches, refactoredBranch, cancellationToken);

        var baselineRun = await gitHub.WaitForPushRunAsync(entry.Fork, entry.Workflow, baselineBranch, entry.BaseCommit, cancellationToken);
        log.WriteLine($"Baseline run: {baselineRun.Conclusion} {baselineRun.Url}");
        if (!baselineRun.Succeeded)
        {
            return new RunOutcome(RunVerdict.Stale, "The workflow fails on the base commit, so the environment changed under the pinned commit. Recurate the entry.") { BaselineRun = baselineRun };
        }

        return attempt switch
        {
            RefactoringAttempt.Pushed pushed => await JudgeRefactoredRunAsync(entry, baselineRun, refactoredBranch, pushed.Commit, cancellationToken),
            RefactoringAttempt.Refused refused => new RunOutcome(
                RunVerdict.NewlyRefused,
                $"riktig-py refuses {refused.Actions.Count} of the batch's {entry.Actions.Count} actions, which it accepted when the entry was curated.")
            {
                BaselineRun = baselineRun,
                RefusedActions = refused.Actions,
            },
            RefactoringAttempt.Errored errored => new RunOutcome(RunVerdict.ToolError, errored.Message) { BaselineRun = baselineRun },
            _ => throw new InvalidOperationException($"Unknown refactoring attempt {attempt}."),
        };
    }

    /// <summary>Runs the batch on the clone; if riktig-py accepts it, commits the edits and pushes them to <paramref name="branch"/>.</summary>
    async Task<RefactoringAttempt> RefactorAndPushAsync(string clone, CorpusEntry entry, PushedBranches pushedBranches, string branch, CancellationToken cancellationToken)
    {
        BatchResult result;
        try
        {
            result = await riktigPy.RunBatchAsync(clone, entry.Actions, apply: true, cancellationToken);
        }
        catch (RiktigPyException e)
        {
            log.WriteLine($"riktig-py failed: {e.Message}");
            return new RefactoringAttempt.Errored(e.Message);
        }

        if (result.Status != "success")
        {
            return Refusals(entry, result);
        }

        var commit = await Git.CommitAllAsync(clone, $"Apply {entry.Actions.Count} refactorings with riktig-py", entry.BaseCommit, cancellationToken);
        await pushedBranches.PushAsync(commit, branch, cancellationToken);
        return new RefactoringAttempt.Pushed(commit);
    }

    RefactoringAttempt Refusals(CorpusEntry entry, BatchResult result)
    {
        var refused = result.Results
            .Where(actionResult => actionResult.Status != "success")
            .Select(actionResult => new RefusedAction(actionResult.Line, entry.Actions[actionResult.Line - 1], actionResult.Reasons, actionResult.ConflictsWith))
            .ToList();
        if (refused.Count == 0)
        {
            return new RefactoringAttempt.Errored($"The batch has status '{result.Status}', but refuses none of its actions.");
        }

        foreach (var action in refused)
        {
            log.WriteLine($"riktig-py refuses batch line {action.Line} ({action.Action.Describe()}): {string.Join(", ", action.Reasons.Select(reason => reason.Code))}");
        }

        return new RefactoringAttempt.Refused(refused);
    }

    async Task<RunOutcome> JudgeRefactoredRunAsync(CorpusEntry entry, WorkflowRun baselineRun, string branch, string commit, CancellationToken cancellationToken)
    {
        var refactoredRun = await gitHub.WaitForPushRunAsync(entry.Fork, entry.Workflow, branch, commit, cancellationToken);
        log.WriteLine($"Refactored run: {refactoredRun.Conclusion} {refactoredRun.Url}");
        if (!refactoredRun.Succeeded)
        {
            return new RunOutcome(RunVerdict.RefactoredWorkflowFailed, "The workflow passes on the base commit, but fails on the refactored code, so a refactoring broke the project.")
            {
                BaselineRun = baselineRun,
                RefactoredRun = refactoredRun,
            };
        }

        return new RunOutcome(RunVerdict.Pass, "The workflow passes on the base commit and on the refactored code.") { BaselineRun = baselineRun, RefactoredRun = refactoredRun };
    }

    /// <summary>Deletes the branches even when the run was cancelled, and logs, rather than throws, a failure to delete them.</summary>
    async Task DeleteBranchesAsync(PushedBranches pushedBranches)
    {
        try
        {
            await pushedBranches.DeleteAllAsync(CancellationToken.None);
        }
        catch (InvalidOperationException e)
        {
            log.WriteLine($"Could not delete the run's branches: {e.Message}");
        }
    }

    abstract record RefactoringAttempt
    {
        public record Pushed(string Commit) : RefactoringAttempt;

        public record Refused(IReadOnlyList<RefusedAction> Actions) : RefactoringAttempt;

        public record Errored(string Message) : RefactoringAttempt;
    }
}
