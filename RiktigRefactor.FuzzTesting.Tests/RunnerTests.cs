using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;
using RiktigRefactor.FuzzTesting.Running;

namespace RiktigRefactor.FuzzTesting.Tests;

public class RunnerTests : IDisposable
{
    const string RunId = "42-1";
    const string BaselineBranch = $"riktig-fuzz/{RunId}/baseline";
    const string RefactoredBranch = $"riktig-fuzz/{RunId}/refactored";

    static readonly RefactoringAction[] Actions =
    [
        new("rename", new Location("pkg/shapes.py", new Position(2, 5), new Position(2, 5)), new JsonObject { ["newName"] = "area_value" }),
        new("extract-iife", new Location("pkg/shapes.py", new Position(3, 5), new Position(3, 19)), []),
    ];

    readonly TemporaryDirectory _directory = new();
    readonly string _fork;
    readonly CorpusEntry _entry;

    public RunnerTests()
    {
        var upstream = $"{this._directory.Path}/upstream";
        Directory.CreateDirectory($"{upstream}/.github/workflows");
        Directory.CreateDirectory($"{upstream}/pkg");
        File.WriteAllText($"{upstream}/.github/workflows/riktig-fuzz.yml", "on: [push, workflow_dispatch]\njobs: {}\n");
        File.WriteAllText($"{upstream}/pkg/shapes.py", "def area(width, height):\n    product = width * height\n    return product\n");
        RunGit(upstream, "init", "--quiet");
        RunGit(upstream, "add", "--all");
        RunGit(upstream, "-c", "user.name=Upstream", "-c", "user.email=upstream@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "Base");
        var baseCommit = RunGit(upstream, "rev-parse", "HEAD").Trim();

        this._fork = $"{this._directory.Path}/fork.git";
        Git.CloneAsync(upstream, this._fork, CancellationToken.None).GetAwaiter().GetResult();
        RunGit(this._fork, "config", "receive.denyCurrentBranch", "ignore");
        this._entry = new CorpusEntry("example/project", baseCommit, "RiktigRefactor-Corpus/project", baseCommit, "riktig-fuzz.yml", 1, Actions);
    }

    [Fact]
    public async Task PassesWhenTheWorkflowPassesOnTheBaseCommitAndOnTheRefactoredCode()
    {
        var gitHub = new FakeGitHub(this._fork);
        var riktigPy = AcceptingRiktigPy();

        var outcome = await RunAsync(gitHub, riktigPy);

        Assert.Equal(RunVerdict.Pass, outcome.Verdict);
        Assert.Equal([BaselineBranch, RefactoredBranch], gitHub.Runs.Select(run => run.Branch));
        Assert.Equal(this._entry.BaseCommit, gitHub.Runs[0].Commit);
        Assert.Equal(new WorkflowRun("https://github.com/RiktigRefactor-Corpus/project/actions/runs/1", "success"), outcome.BaselineRun);
        Assert.Equal(new WorkflowRun("https://github.com/RiktigRefactor-Corpus/project/actions/runs/2", "success"), outcome.RefactoredRun);
        Assert.Equal(Actions, Assert.Single(riktigPy.Batches));
    }

    [Fact]
    public async Task StartsFromANewCloneWhenAnEarlierAttemptLeftOne()
    {
        var staleFile = $"{this._directory.Path}/work/project/left-by-earlier-attempt.txt";
        Directory.CreateDirectory($"{this._directory.Path}/work/project");
        File.WriteAllText(staleFile, "stale");

        var outcome = await RunAsync(new FakeGitHub(this._fork), AcceptingRiktigPy());

        Assert.Equal(RunVerdict.Pass, outcome.Verdict);
        Assert.False(File.Exists(staleFile));
    }

    [Fact]
    public async Task TheRefactoredCommitAppliesTheBatchToTheBaseCommit()
    {
        var gitHub = new FakeGitHub(this._fork);

        await RunAsync(gitHub, AcceptingRiktigPy());

        var refactoredCommit = gitHub.Runs[1].Commit;
        Assert.Equal(this._entry.BaseCommit, RunGit(this._fork, "rev-parse", $"{refactoredCommit}^").Trim());
        Assert.Contains("# refactored", RunGit(this._fork, "show", $"{refactoredCommit}:pkg/shapes.py"), StringComparison.Ordinal);
        Assert.Equal("riktig-fuzz <riktig-fuzz@users.noreply.github.com>\n", RunGit(this._fork, "show", "--no-patch", "--format=%an <%ae>", refactoredCommit));
    }

    [Fact]
    public async Task IsStaleWhenTheWorkflowFailsOnTheBaseCommit()
    {
        var gitHub = new FakeGitHub(this._fork) { Conclusion = (branch, _) => branch == BaselineBranch ? "failure" : "success" };

        var outcome = await RunAsync(gitHub, AcceptingRiktigPy());

        Assert.Equal(RunVerdict.Stale, outcome.Verdict);
        Assert.Equal("failure", outcome.BaselineRun?.Conclusion);
        Assert.Null(outcome.RefactoredRun);
    }

    [Fact]
    public async Task IsStaleWhenTheWorkflowFailsOnTheBaseCommitEvenIfRiktigPyRefusesTheBatch()
    {
        var gitHub = new FakeGitHub(this._fork) { Conclusion = (_, _) => "failure" };

        var outcome = await RunAsync(gitHub, new FakeRiktigPy { Accepts = _ => false });

        Assert.Equal(RunVerdict.Stale, outcome.Verdict);
    }

    [Fact]
    public async Task FailsWhenRiktigPyNewlyRefusesAnAction()
    {
        var gitHub = new FakeGitHub(this._fork);

        var outcome = await RunAsync(gitHub, new FakeRiktigPy { Accepts = action => action.Refactoring == "rename" });

        Assert.Equal(RunVerdict.NewlyRefused, outcome.Verdict);
        var refused = Assert.Single(outcome.RefusedActions);
        Assert.Equal(2, refused.Line);
        Assert.Equal(Actions[1], refused.Action);
        Assert.Equal([new RefusalReason("refused", "The fake refuses this action.")], refused.Reasons);
        Assert.Equal([BaselineBranch], gitHub.Runs.Select(run => run.Branch));
        Assert.Null(outcome.RefactoredRun);
    }

    [Fact]
    public async Task FailsWhenRiktigPyErrors()
    {
        var outcome = await RunAsync(new FakeGitHub(this._fork), new FakeRiktigPy { BatchError = "riktig-py batch exited with 3: Traceback" });

        Assert.Equal(RunVerdict.ToolError, outcome.Verdict);
        Assert.Contains("Traceback", outcome.Message, StringComparison.Ordinal);
        Assert.NotNull(outcome.BaselineRun);
    }

    [Fact]
    public async Task FailsWhenTheWorkflowFailsOnTheRefactoredCode()
    {
        var gitHub = new FakeGitHub(this._fork) { Conclusion = (branch, _) => branch == RefactoredBranch ? "failure" : "success" };

        var outcome = await RunAsync(gitHub, AcceptingRiktigPy());

        Assert.Equal(RunVerdict.RefactoredWorkflowFailed, outcome.Verdict);
        Assert.Equal("success", outcome.BaselineRun?.Conclusion);
        Assert.Equal("failure", outcome.RefactoredRun?.Conclusion);
    }

    [Fact]
    public async Task DeletesBothBranches()
    {
        await RunAsync(new FakeGitHub(this._fork), AcceptingRiktigPy());

        Assert.DoesNotContain("riktig-fuzz/", RunGit(this._fork, "branch", "--list"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeletesBothBranchesWhenWaitingForARunFails()
    {
        var gitHub = new FakeGitHub(this._fork)
        {
            Conclusion = (branch, _) => branch == RefactoredBranch ? throw new InvalidOperationException("gh run list failed") : "success",
        };

        var outcome = await RunAsync(gitHub, AcceptingRiktigPy());

        Assert.Equal(RunVerdict.Error, outcome.Verdict);
        Assert.Equal("gh run list failed", outcome.Message);
        Assert.DoesNotContain("riktig-fuzz/", RunGit(this._fork, "branch", "--list"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeletesTheBaselineBranchWhenRiktigPyRefusesTheBatch()
    {
        await RunAsync(new FakeGitHub(this._fork), new FakeRiktigPy { Accepts = _ => false });

        Assert.DoesNotContain("riktig-fuzz/", RunGit(this._fork, "branch", "--list"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefusesARunIdThatCannotBePartOfABranchName()
    {
        var gitHub = new FakeGitHub(this._fork);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new Runner(gitHub, AcceptingRiktigPy(), TextWriter.Null).RunAsync(new RunRequest(this._entry, "a/b", $"{this._directory.Path}/work"), TestContext.Current.CancellationToken));
        Assert.Empty(gitHub.Runs);
    }

    public void Dispose()
    {
        this._directory.Dispose();
        GC.SuppressFinalize(this);
    }

    static FakeRiktigPy AcceptingRiktigPy()
    {
        return new FakeRiktigPy { Apply = (workspace, _) => File.AppendAllText(Path.Combine(workspace, "pkg", "shapes.py"), "# refactored\n") };
    }

    static string RunGit(string repository, params string[] arguments)
    {
        return Git.RunAsync(repository, arguments, CancellationToken.None).GetAwaiter().GetResult();
    }

    Task<RunOutcome> RunAsync(FakeGitHub gitHub, FakeRiktigPy riktigPy)
    {
        return new Runner(gitHub, riktigPy, TextWriter.Null).RunAsync(new RunRequest(this._entry, RunId, $"{this._directory.Path}/work"), TestContext.Current.CancellationToken);
    }
}
