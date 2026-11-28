namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <summary>What curation needs from GitHub. Repositories are named <c>owner/repo</c>.</summary>
public interface IGitHub
{
    /// <summary>Forks <paramref name="upstream"/> into <paramref name="organization"/>, or finds the fork made earlier.</summary>
    /// <returns>The fork's name.</returns>
    Task<string> ForkAsync(string upstream, string organization, CancellationToken cancellationToken);

    /// <summary>Turns on Actions, which are off on a new fork.</summary>
    Task EnableActionsAsync(string repository, CancellationToken cancellationToken);

    /// <summary>Clones <paramref name="repository"/> into <paramref name="directory"/>, with <c>origin</c> set up so that pushes work.</summary>
    Task CloneAsync(string repository, string directory, CancellationToken cancellationToken);

    /// <summary>Waits for the run of the workflow that a push of <paramref name="commit"/> to <paramref name="branch"/> started, and for it to finish.</summary>
    /// <param name="workflowFileName">The workflow's file name under <c>.github/workflows</c>.</param>
    Task<WorkflowRun> WaitForPushRunAsync(string repository, string workflowFileName, string branch, string commit, CancellationToken cancellationToken);
}
