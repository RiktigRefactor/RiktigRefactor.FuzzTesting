using System.Text.Json.Nodes;

namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <summary>Talks to GitHub with the <c>gh</c> command-line tool, which must be signed in.</summary>
/// <param name="runGh">Runs <c>gh</c> with the given arguments, and returns its standard output, or throws if it fails.</param>
/// <param name="pollInterval">How long to wait between checks on a workflow run.</param>
/// <param name="maxWaitForRunToStart">How long a pushed commit may take to get a workflow run, before giving up.</param>
public class GhCli(Func<IReadOnlyList<string>, CancellationToken, Task<string>> runGh, TimeSpan pollInterval, TimeSpan maxWaitForRunToStart) : IGitHub
{
    public static GhCli Create()
    {
        return new GhCli(
            (arguments, cancellationToken) => ProcessRunner.RunCheckedAsync("gh", arguments, cancellationToken: cancellationToken),
            TimeSpan.FromSeconds(30),
            TimeSpan.FromMinutes(10));
    }

    public async Task<string> ForkAsync(string upstream, string organization, CancellationToken cancellationToken)
    {
        await runGh(["repo", "fork", upstream, "--org", organization, "--default-branch-only", "--clone=false"], cancellationToken);
        var fork = $"{organization}/{upstream.Split('/')[^1]}";
        var view = JsonNode.Parse(await runGh(["repo", "view", fork, "--json", "nameWithOwner,isFork,parent"], cancellationToken))!;
        var parent = $"{view["parent"]?["owner"]?["login"]}/{view["parent"]?["name"]}";
        if (view["isFork"]?.GetValue<bool>() != true || !string.Equals(parent, upstream, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"{fork} exists, but is not a fork of {upstream}.");
        }

        return (string)view["nameWithOwner"]!;
    }

    public async Task EnableActionsAsync(string repository, CancellationToken cancellationToken)
    {
        await runGh(["api", "--method", "PUT", $"repos/{repository}/actions/permissions", "-F", "enabled=true", "-f", "allowed_actions=all"], cancellationToken);
    }

    public async Task CloneAsync(string repository, string directory, CancellationToken cancellationToken)
    {
        await runGh(["repo", "clone", repository, directory, "--", "--quiet", "--config", "core.longpaths=true"], cancellationToken);
    }

    public async Task<WorkflowRun> WaitForPushRunAsync(string repository, string workflowFileName, string branch, string commit, CancellationToken cancellationToken)
    {
        var waitingSince = DateTimeOffset.UtcNow;
        while (true)
        {
            var output = await runGh(
                ["run", "list", "--repo", repository, "--workflow", workflowFileName, "--branch", branch, "--event", "push", "--commit", commit, "--json", "databaseId,headSha,status,conclusion,url"],
                cancellationToken);
            var run = FindRun(output, commit);
            if (run is { Status: "completed" })
            {
                return new WorkflowRun(run.Url, run.Conclusion);
            }

            if (run is null && DateTimeOffset.UtcNow - waitingSince > maxWaitForRunToStart)
            {
                throw new InvalidOperationException(
                    $"No run of {workflowFileName} started for {commit} on {repository} branch {branch}. Are Actions enabled, and does the workflow run on push?");
            }

            await Task.Delay(pollInterval, cancellationToken);
        }
    }

    /// <summary>The latest run for <paramref name="commit"/> in the output of <c>gh run list --json</c>, if any.</summary>
    public static ListedRun? FindRun(string runListJson, string commit)
    {
        return JsonNode.Parse(runListJson)!.AsArray()
            .Select(run => new ListedRun((long)run!["databaseId"]!, (string)run["headSha"]!, (string)run["status"]!, (string?)run["conclusion"] ?? string.Empty, (string)run["url"]!))
            .Where(run => run.HeadSha == commit)
            .MaxBy(run => run.DatabaseId);
    }

    public record ListedRun(long DatabaseId, string HeadSha, string Status, string Conclusion, string Url);
}
