using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Tests;

public class BatchPrunerTests
{
    [Fact]
    public async Task KeepsABatchThatSucceeds()
    {
        var riktigPy = new FakeRiktigPy();
        RefactoringAction[] actions = [Rename(1, "a"), Rename(2, "b")];

        var pruned = await BatchPruner.PruneAsync(riktigPy, "workspace", actions, TextWriter.Null, TestContext.Current.CancellationToken);

        Assert.Equal(actions, pruned);
        Assert.Single(riktigPy.Batches);
    }

    [Fact]
    public async Task DropsTheLaterActionOfEachConflict()
    {
        var riktigPy = new FakeRiktigPy();
        var log = new StringWriter();

        var pruned = await BatchPruner.PruneAsync(
            riktigPy, "workspace", [Rename(1, "a"), Rename(1, "b"), Rename(2, "c"), Rename(1, "d")], log, TestContext.Current.CancellationToken);

        Assert.Equal(["a", "c"], pruned.Select(action => (string)action.Options["newName"]!));
        Assert.Equal(2, riktigPy.Batches.Count);
        Assert.Contains("Dropping batch line 4 (rename main.py 1:1-1:1): batch-edits-overlap, conflicting with line(s) 1, 2.", log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RepeatsUntilTheBatchSucceeds()
    {
        var batchCount = 0;
        var riktigPy = new FakeRiktigPy
        {
            Accepts = action => (string)action.Options["newName"]! switch
            {
                "b" => batchCount < 2,
                "c" => false,
                _ => true,
            },
        };

        var pruned = await BatchPruner.PruneAsync(
            new CountingRiktigPy(riktigPy, () => batchCount++), "workspace", [Rename(1, "a"), Rename(2, "b"), Rename(3, "c")], TextWriter.Null, TestContext.Current.CancellationToken);

        Assert.Equal(["a"], pruned.Select(action => (string)action.Options["newName"]!));
        Assert.Equal(3, riktigPy.Batches.Count);
    }

    [Fact]
    public async Task CanDropEveryAction()
    {
        var riktigPy = new FakeRiktigPy { Accepts = _ => false };

        var pruned = await BatchPruner.PruneAsync(riktigPy, "workspace", [Rename(1, "a")], TextWriter.Null, TestContext.Current.CancellationToken);

        Assert.Empty(pruned);
    }

    [Fact]
    public async Task ThrowsWhenTheBatchIsRefusedButNoActionIs()
    {
        var riktigPy = new RefusingWithoutReason();

        await Assert.ThrowsAsync<RiktigPyException>(() => BatchPruner.PruneAsync(riktigPy, "workspace", [Rename(1, "a")], TextWriter.Null, TestContext.Current.CancellationToken));
    }

    static RefactoringAction Rename(int line, string newName)
    {
        return new("rename", new Location("main.py", new Position(line, 1), new Position(line, 1)), new JsonObject { ["newName"] = newName });
    }

    class CountingRiktigPy(IRiktigPy inner, Action beforeEachBatch) : IRiktigPy
    {
        public Task<SingleRefactoringOutcome> TryAsync(string workspace, RefactoringAction action, TimeSpan timeLimit, CancellationToken cancellationToken)
        {
            return inner.TryAsync(workspace, action, timeLimit, cancellationToken);
        }

        public Task<BatchResult> RunBatchAsync(string workspace, IReadOnlyList<RefactoringAction> actions, bool apply, CancellationToken cancellationToken)
        {
            beforeEachBatch();
            return inner.RunBatchAsync(workspace, actions, apply, cancellationToken);
        }
    }

    class RefusingWithoutReason : IRiktigPy
    {
        public Task<SingleRefactoringOutcome> TryAsync(string workspace, RefactoringAction action, TimeSpan timeLimit, CancellationToken cancellationToken)
        {
            return Task.FromResult(SingleRefactoringOutcome.Accepted);
        }

        public Task<BatchResult> RunBatchAsync(string workspace, IReadOnlyList<RefactoringAction> actions, bool apply, CancellationToken cancellationToken)
        {
            return Task.FromResult(new BatchResult("refused", [new BatchActionResult(1, "success", [], [])]));
        }
    }
}
