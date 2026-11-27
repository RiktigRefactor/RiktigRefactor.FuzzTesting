using RiktigRefactor.FuzzTesting.Curation;

namespace RiktigRefactor.FuzzTesting.Tests;

/// <summary>A GitHub whose forks are all the local bare repository <paramref name="forkPath"/>.</summary>
public class FakeGitHub(string forkPath) : IGitHub
{
    /// <summary>Decides each push run's conclusion, from its branch and commit.</summary>
    public Func<string, string, string> Conclusion { get; init; } = (_, _) => "success";

    public List<string> Forked { get; } = [];

    public List<string> ActionsEnabled { get; } = [];

    public List<(string Branch, string Commit)> Runs { get; } = [];

    public Task<string> ForkAsync(string upstream, string organization, CancellationToken cancellationToken)
    {
        this.Forked.Add(upstream);
        return Task.FromResult($"{organization}/{upstream.Split('/')[^1]}");
    }

    public Task EnableActionsAsync(string repository, CancellationToken cancellationToken)
    {
        this.ActionsEnabled.Add(repository);
        return Task.CompletedTask;
    }

    public Task CloneAsync(string repository, string directory, CancellationToken cancellationToken)
    {
        return Git.CloneAsync(forkPath, directory, cancellationToken);
    }

    public async Task<WorkflowRun> WaitForPushRunAsync(string repository, string workflowFileName, string branch, string commit, CancellationToken cancellationToken)
    {
        var pushed = (await Git.RunAsync(forkPath, ["rev-parse", $"refs/heads/{branch}"], cancellationToken)).Trim();
        Assert.Equal(commit, pushed);
        this.Runs.Add((branch, commit));
        return new WorkflowRun($"https://github.com/{repository}/actions/runs/{this.Runs.Count}", this.Conclusion(branch, commit));
    }
}
