namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <summary>Pushes branches from <paramref name="repository"/> to its <c>origin</c>, and remembers them, so they can all be deleted at the end.</summary>
public class PushedBranches(string repository)
{
    readonly List<string> _branches = [];

    public async Task PushAsync(string commit, string branch, CancellationToken cancellationToken)
    {
        await Git.PushBranchAsync(repository, commit, branch, cancellationToken);
        this._branches.Add(branch);
    }

    public async Task DeleteAllAsync(CancellationToken cancellationToken)
    {
        foreach (var branch in this._branches)
        {
            await Git.DeleteRemoteBranchAsync(repository, branch, cancellationToken);
        }

        this._branches.Clear();
    }
}
