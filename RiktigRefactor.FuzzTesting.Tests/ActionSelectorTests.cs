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

    static readonly TimeSpan CandidateLimit = TimeSpan.FromSeconds(60);
    static readonly TimeSpan SelectionLimit = TimeSpan.FromHours(1);

    [Fact]
    public async Task SkipsACandidateThatTimesOutAndDoesNotAcceptIt()
    {
        var riktigPy = new FakeRiktigPy { TimesOut = action => action.Refactoring == "rename" };
        var log = new StringWriter();

        var batch = await new ActionSelector(riktigPy, log).SelectAsync("workspace", Files, [], seed: 1, countPerRefactoring: 2, maxCandidates: 100, TimeSpan.FromSeconds(7), SelectionLimit, TestContext.Current.CancellationToken);

        Assert.Equal(4, batch.Count);
        Assert.All(batch, action => Assert.NotEqual("rename", action.Refactoring));
        Assert.Contains(riktigPy.Tried, action => action.Refactoring == "rename");
        Assert.All(riktigPy.TimeLimits, limit => Assert.Equal(TimeSpan.FromSeconds(7), limit));
        Assert.Contains("timed out", log.ToString(), StringComparison.Ordinal);
        Assert.Contains("Skipped a candidate that ran past", log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StopsSelectingWhenTheTimeLimitOnSelectionIsUp()
    {
        var riktigPy = new FakeRiktigPy { HangsUntilCancelled = true };

        var batch = await new ActionSelector(riktigPy, TextWriter.Null).SelectAsync("workspace", Files, [], seed: 1, countPerRefactoring: 3, maxCandidates: 100, CandidateLimit, TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);

        Assert.Single(riktigPy.Tried);
        Assert.Empty(batch);
    }

    [Fact]
    public async Task TriesCandidatesUntilEveryRefactoringHasItsShare()
    {
        var riktigPy = new FakeRiktigPy();

        await new ActionSelector(riktigPy, TextWriter.Null).SelectAsync("workspace", Files, [], seed: 1, countPerRefactoring: 2, maxCandidates: 100, CandidateLimit, SelectionLimit, TestContext.Current.CancellationToken);

        Assert.Equal(6, riktigPy.Tried.Count);
        Assert.Equal(2, riktigPy.Batches[0].Count(action => action.Refactoring == "rename"));
        Assert.Equal(2, riktigPy.Batches[0].Count(action => action.Refactoring == "extract-iife"));
        Assert.Equal(2, riktigPy.Batches[0].Count(action => action.Refactoring == "extract-method"));
    }

    [Fact]
    public async Task GivesPlacesThatOneRefactoringCannotFillToTheOthers()
    {
        var riktigPy = new FakeRiktigPy { Accepts = action => action.Refactoring == "rename" };

        await new ActionSelector(riktigPy, TextWriter.Null).SelectAsync("workspace", Files, [], seed: 1, countPerRefactoring: 2, maxCandidates: 100, CandidateLimit, SelectionLimit, TestContext.Current.CancellationToken);

        Assert.Equal(6, riktigPy.Batches[0].Count);
        Assert.All(riktigPy.Batches[0], action => Assert.Equal("rename", action.Refactoring));
    }

    [Fact]
    public async Task StopsAfterTheMaximumNumberOfCandidates()
    {
        var riktigPy = new FakeRiktigPy { Accepts = _ => false };

        var batch = await new ActionSelector(riktigPy, TextWriter.Null).SelectAsync("workspace", Files, [], seed: 1, countPerRefactoring: 2, maxCandidates: 7, CandidateLimit, SelectionLimit, TestContext.Current.CancellationToken);

        Assert.Equal(7, riktigPy.Tried.Count);
        Assert.Empty(batch);
    }

    [Fact]
    public async Task ReturnsTheBatchWithoutConflicts()
    {
        var riktigPy = new FakeRiktigPy();

        var batch = await new ActionSelector(riktigPy, TextWriter.Null).SelectAsync("workspace", Files, [], seed: 2, countPerRefactoring: 5, maxCandidates: 100, CandidateLimit, SelectionLimit, TestContext.Current.CancellationToken);

        Assert.Equal(batch.Count, batch.Select(action => (action.Location.File, action.Location.Start.Line)).Distinct().Count());
        Assert.True(riktigPy.Batches.Count > 1);
    }

    [Fact]
    public async Task TheSameSeedSelectsTheSameBatch()
    {
        var first = await new ActionSelector(new FakeRiktigPy(), TextWriter.Null).SelectAsync("workspace", Files, [], seed: 9, countPerRefactoring: 3, maxCandidates: 100, CandidateLimit, SelectionLimit, TestContext.Current.CancellationToken);
        var second = await new ActionSelector(new FakeRiktigPy(), TextWriter.Null).SelectAsync("workspace", Files, [], seed: 9, countPerRefactoring: 3, maxCandidates: 100, CandidateLimit, SelectionLimit, TestContext.Current.CancellationToken);

        Assert.Equal(first.Select(action => action.Location), second.Select(action => action.Location));
    }
}
