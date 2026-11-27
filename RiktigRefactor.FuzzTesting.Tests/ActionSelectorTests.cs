using RiktigRefactor.FuzzTesting.Curation;

namespace RiktigRefactor.FuzzTesting.Tests;

public class ActionSelectorTests
{
    static readonly PythonSourceFile[] Files =
    [
        new("main.py", """
            def area(width, height):
                product = width * height
                return product


            def perimeter(width, height):
                total = 2 * (width + height)
                return total
            """),
    ];

    [Fact]
    public async Task TriesCandidatesUntilEnoughAreAccepted()
    {
        var riktigPy = new FakeRiktigPy { Accepts = action => action.Refactoring == "rename" };

        await new ActionSelector(riktigPy, TextWriter.Null).SelectAsync("workspace", Files, seed: 1, count: 4, maxCandidates: 100, TestContext.Current.CancellationToken);

        Assert.Equal(4, riktigPy.Tried.Count(action => action.Refactoring == "rename"));
        Assert.Equal("rename", riktigPy.Tried[^1].Refactoring);
        Assert.Equal(4, riktigPy.Batches[0].Count);
    }

    [Fact]
    public async Task StopsAfterTheMaximumNumberOfCandidates()
    {
        var riktigPy = new FakeRiktigPy { Accepts = _ => false };

        var batch = await new ActionSelector(riktigPy, TextWriter.Null).SelectAsync("workspace", Files, seed: 1, count: 4, maxCandidates: 7, TestContext.Current.CancellationToken);

        Assert.Equal(7, riktigPy.Tried.Count);
        Assert.Empty(batch);
    }

    [Fact]
    public async Task ReturnsTheBatchWithoutConflicts()
    {
        var riktigPy = new FakeRiktigPy();

        var batch = await new ActionSelector(riktigPy, TextWriter.Null).SelectAsync("workspace", Files, seed: 2, count: 10, maxCandidates: 100, TestContext.Current.CancellationToken);

        Assert.Equal(batch.Count, batch.Select(action => (action.Location.File, action.Location.Start.Line)).Distinct().Count());
        Assert.True(riktigPy.Batches.Count > 1);
    }

    [Fact]
    public async Task TheSameSeedSelectsTheSameBatch()
    {
        var first = await new ActionSelector(new FakeRiktigPy(), TextWriter.Null).SelectAsync("workspace", Files, seed: 9, count: 5, maxCandidates: 100, TestContext.Current.CancellationToken);
        var second = await new ActionSelector(new FakeRiktigPy(), TextWriter.Null).SelectAsync("workspace", Files, seed: 9, count: 5, maxCandidates: 100, TestContext.Current.CancellationToken);

        Assert.Equal(first.Select(action => action.Location), second.Select(action => action.Location));
    }
}
