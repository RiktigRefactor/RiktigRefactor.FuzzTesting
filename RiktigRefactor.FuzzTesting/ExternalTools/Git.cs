namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <summary>Runs <c>git</c> on local repositories; a push goes to the <c>origin</c> remote.</summary>
public static class Git
{
    const string CommitterName = "riktig-fuzz";
    const string CommitterEmail = "riktig-fuzz@users.noreply.github.com";

    public static async Task CloneAsync(string url, string directory, CancellationToken cancellationToken)
    {
        await ProcessRunner.RunCheckedAsync("git", ["clone", "--quiet", url, directory], cancellationToken: cancellationToken);
    }

    /// <summary>Deletes a clone left by an earlier attempt, including git's read-only object files; does nothing if there is none.</summary>
    public static void DeleteCloneDirectory(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            file.Attributes = FileAttributes.Normal;
        }

        Directory.Delete(directory, recursive: true);
    }

    public static async Task<string> RunAsync(string repository, IEnumerable<string> arguments, CancellationToken cancellationToken)
    {
        return await ProcessRunner.RunCheckedAsync("git", ["-C", repository, .. arguments], cancellationToken: cancellationToken);
    }

    /// <summary>Checks out <paramref name="commit"/> with a detached HEAD, fetching it from a remote if the clone lacks it.</summary>
    public static async Task CheckoutDetachedAsync(string repository, string commit, CancellationToken cancellationToken)
    {
        var hasCommit = await ProcessRunner.RunAsync("git", ["-C", repository, "cat-file", "-e", $"{commit}^{{commit}}"], cancellationToken: cancellationToken);
        if (hasCommit.ExitCode != 0)
        {
            await FetchFromAnyRemoteAsync(repository, commit, cancellationToken);
        }

        await RunAsync(repository, ["checkout", "--quiet", "--detach", commit], cancellationToken);
    }

    /// <returns>The tracked files whose paths match <paramref name="pathspec"/>, relative to the repository, with <c>/</c> separators.</returns>
    public static async Task<IReadOnlyList<string>> ListTrackedFilesAsync(string repository, string pathspec, CancellationToken cancellationToken)
    {
        var output = await RunAsync(repository, ["ls-files", "-z", "--", pathspec], cancellationToken);
        return output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Commits every change in the work tree, with a fixed identity, and with the date of <paramref name="dateFromCommit"/>,
    /// so the same changes on the same parent give the same commit.
    /// </summary>
    /// <returns>The new commit's SHA.</returns>
    public static async Task<string> CommitAllAsync(string repository, string message, string dateFromCommit, CancellationToken cancellationToken)
    {
        var date = (await RunAsync(repository, ["show", "--no-patch", "--format=%cI", dateFromCommit], cancellationToken)).Trim();
        await RunAsync(repository, ["add", "--all"], cancellationToken);
        var environment = new Dictionary<string, string>
        {
            ["GIT_AUTHOR_NAME"] = CommitterName,
            ["GIT_AUTHOR_EMAIL"] = CommitterEmail,
            ["GIT_AUTHOR_DATE"] = date,
            ["GIT_COMMITTER_NAME"] = CommitterName,
            ["GIT_COMMITTER_EMAIL"] = CommitterEmail,
            ["GIT_COMMITTER_DATE"] = date,
        };
        await ProcessRunner.RunCheckedAsync("git", ["-C", repository, "-c", "commit.gpgsign=false", "commit", "--quiet", "--no-verify", "-m", message], environment: environment, cancellationToken: cancellationToken);
        return (await RunAsync(repository, ["rev-parse", "HEAD"], cancellationToken)).Trim();
    }

    public static async Task PushBranchAsync(string repository, string commit, string branch, CancellationToken cancellationToken)
    {
        await RunAsync(repository, ["push", "--quiet", "--force", "origin", $"{commit}:refs/heads/{branch}"], cancellationToken);
    }

    /// <summary>Pushes a lightweight tag; fails if the remote has the tag on another commit.</summary>
    public static async Task PushTagAsync(string repository, string commit, string tag, CancellationToken cancellationToken)
    {
        await RunAsync(repository, ["push", "--quiet", "origin", $"{commit}:refs/tags/{tag}"], cancellationToken);
    }

    public static async Task DeleteRemoteBranchAsync(string repository, string branch, CancellationToken cancellationToken)
    {
        await RunAsync(repository, ["push", "--quiet", "origin", "--delete", $"refs/heads/{branch}"], cancellationToken);
    }

    static async Task FetchFromAnyRemoteAsync(string repository, string commit, CancellationToken cancellationToken)
    {
        var remotes = (await RunAsync(repository, ["remote"], cancellationToken)).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var remote in remotes)
        {
            var fetch = await ProcessRunner.RunAsync("git", ["-C", repository, "fetch", "--quiet", remote, commit], cancellationToken: cancellationToken);
            if (fetch.ExitCode == 0)
            {
                return;
            }
        }

        throw new InvalidOperationException($"No remote of {repository} has the commit {commit}.");
    }
}
