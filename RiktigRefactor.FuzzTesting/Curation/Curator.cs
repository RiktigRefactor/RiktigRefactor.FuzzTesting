using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>Curates one corpus entry, following "Curating an entry" in the design.</summary>
/// <param name="log">Where progress goes.</param>
/// <param name="delay">Waits for a time span; tests pass one that doesn't sleep. The default is <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</param>
public class Curator(IGitHub gitHub, IRiktigPy riktigPy, RefactoringSiteFinder siteFinder, TextWriter log, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>How long to wait after forking: straight after, the runs API says the workflow is not found on the default branch.</summary>
    public static readonly TimeSpan ForkSettleTime = TimeSpan.FromSeconds(10);

    public const string Organization = "RiktigRefactor-Corpus";
    public const string WorkflowFileName = "riktig-fuzz.yml";
    public const string BaseTag = "riktig-fuzz/base";
    public const string BranchPrefix = "riktig-fuzz/curation/";
    public const string Language = "python";

    public async Task<CurationOutcome> CurateAsync(CurationRequest request, CancellationToken cancellationToken)
    {
        ThrowIfInvalid(request);
        var fork = await gitHub.ForkAsync(request.Upstream, Organization, cancellationToken);
        log.WriteLine($"Fork: {fork}");
        await (delay ?? Task.Delay)(ForkSettleTime, cancellationToken);
        await gitHub.EnableActionsAsync(fork, cancellationToken);

        var clone = Path.Combine(request.WorkDirectory, fork.Split('/')[^1]);
        Git.DeleteCloneDirectory(clone);
        await gitHub.CloneAsync(fork, clone, cancellationToken);
        var pushedBranches = new PushedBranches(clone);
        try
        {
            return await CurateCloneAsync(request, fork, clone, pushedBranches, cancellationToken);
        }
        finally
        {
            await pushedBranches.DeleteAllAsync(cancellationToken);
        }
    }

    static void ThrowIfInvalid(CurationRequest request)
    {
        if (request.UpstreamCommit.Length != 40 || !request.UpstreamCommit.All(char.IsAsciiHexDigitLower))
        {
            throw new ArgumentException($"The upstream commit must be a full 40-character SHA, but is '{request.UpstreamCommit}'.", nameof(request));
        }

        CorpusWriter.EntryFileName(request.Upstream);
        if (!File.Exists(request.WorkflowPath))
        {
            throw new ArgumentException($"There is no workflow file at {request.WorkflowPath}.", nameof(request));
        }
    }

    async Task<CurationOutcome> CurateCloneAsync(CurationRequest request, string fork, string clone, PushedBranches pushedBranches, CancellationToken cancellationToken)
    {
        var baseCommit = await CreateBaseCommitAsync(request, clone, cancellationToken);
        log.WriteLine($"Base commit: {baseCommit}");
        var failedBaselineRun = await RunBaselineAsync(request.BaselineRuns, fork, pushedBranches, baseCommit, cancellationToken);
        if (failedBaselineRun is not null)
        {
            return new CurationOutcome(CurationVerdict.Rejected, $"The workflow fails on the base commit: {failedBaselineRun.Url}");
        }

        await Git.PushTagAsync(clone, baseCommit, BaseTag, cancellationToken);

        var files = await WorkspaceFiles.ReadTrackedPythonFilesAsync(clone, cancellationToken);
        var sites = await siteFinder.FindAsync(clone, files, cancellationToken);
        var actions = await new ActionSelector(riktigPy, log).SelectAsync(clone, files, sites, request.Seed, request.CountPerRefactoring, request.MaxCandidates, request.CandidateTimeLimit, request.SelectionTimeLimit, cancellationToken);
        if (actions.Count == 0)
        {
            return new CurationOutcome(CurationVerdict.Rejected, "riktig-py accepted no candidate refactorings.");
        }

        var refactoredRun = await RunRefactoredAsync(fork, clone, pushedBranches, baseCommit, actions, cancellationToken);
        var entry = new CorpusEntry(request.Upstream, request.UpstreamCommit, fork, baseCommit, WorkflowFileName, request.Seed, actions);
        var entryPath = CorpusWriter.WriteEntry(request.CorpusDirectory, Language, entry);
        if (!refactoredRun.Succeeded)
        {
            return new CurationOutcome(
                CurationVerdict.RefactoredWorkflowFailed,
                $"The workflow fails on the refactored code, so a refactoring broke the project: {refactoredRun.Url}",
                entryPath);
        }

        return new CurationOutcome(CurationVerdict.Passed, $"The workflow passes on the refactored code: {refactoredRun.Url}", entryPath);
    }

    /// <summary>Checks out the upstream commit, and replaces every workflow with <see cref="WorkflowFileName"/>.</summary>
    static async Task<string> CreateBaseCommitAsync(CurationRequest request, string clone, CancellationToken cancellationToken)
    {
        await Git.CheckoutDetachedAsync(clone, request.UpstreamCommit, cancellationToken);
        var workflowsDirectory = Path.Combine(clone, ".github", "workflows");
        if (Directory.Exists(workflowsDirectory))
        {
            Directory.Delete(workflowsDirectory, recursive: true);
        }

        Directory.CreateDirectory(workflowsDirectory);
        File.Copy(request.WorkflowPath, Path.Combine(workflowsDirectory, WorkflowFileName));
        return await Git.CommitAllAsync(clone, $"Replace the workflows with {WorkflowFileName}", request.UpstreamCommit, cancellationToken);
    }

    /// <returns>The first run that fails, or null if every run passes.</returns>
    async Task<WorkflowRun?> RunBaselineAsync(int runs, string fork, PushedBranches pushedBranches, string baseCommit, CancellationToken cancellationToken)
    {
        var branches = Enumerable.Range(1, runs).Select(run => $"{BranchPrefix}baseline-{run}").ToList();
        foreach (var branch in branches)
        {
            await pushedBranches.PushAsync(baseCommit, branch, cancellationToken);
        }

        foreach (var branch in branches)
        {
            var run = await gitHub.WaitForPushRunAsync(fork, WorkflowFileName, branch, baseCommit, cancellationToken);
            log.WriteLine($"Baseline run on {branch}: {run.Conclusion} {run.Url}");
            if (!run.Succeeded)
            {
                return run;
            }
        }

        return null;
    }

    async Task<WorkflowRun> RunRefactoredAsync(string fork, string clone, PushedBranches pushedBranches, string baseCommit, IReadOnlyList<RefactoringAction> actions, CancellationToken cancellationToken)
    {
        var result = await riktigPy.RunBatchAsync(clone, actions, apply: true, cancellationToken);
        if (result.Status != "success")
        {
            throw new RiktigPyException($"riktig-py accepted the batch, then refused to apply it: {result.Status}.");
        }

        var refactoredCommit = await Git.CommitAllAsync(clone, $"Apply {actions.Count} refactorings with riktig-py", baseCommit, cancellationToken);
        var branch = $"{BranchPrefix}refactored";
        await pushedBranches.PushAsync(refactoredCommit, branch, cancellationToken);
        var run = await gitHub.WaitForPushRunAsync(fork, WorkflowFileName, branch, refactoredCommit, cancellationToken);
        log.WriteLine($"Refactored run: {run.Conclusion} {run.Url}");
        return run;
    }
}
