using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Tests;

public class CuratorTests : IDisposable
{
    const string TrimmedWorkflow = "on: [push, workflow_dispatch]\njobs: {}\n";

    readonly TemporaryDirectory _directory = new();
    readonly string _fork;
    readonly string _upstreamCommit;

    public CuratorTests()
    {
        var upstream = $"{this._directory.Path}/upstream";
        Directory.CreateDirectory($"{upstream}/.github/workflows");
        Directory.CreateDirectory($"{upstream}/pkg");
        File.WriteAllText($"{upstream}/.github/workflows/ci.yml", "on: push\n");
        File.WriteAllText($"{upstream}/.github/workflows/release.yml", "on: release\n");
        File.WriteAllText($"{upstream}/pkg/shapes.py", "def area(width, height):\n    product = width * height\n    return product\n");
        File.WriteAllText($"{upstream}/README.md", "# Project\n");
        RunGit(upstream, "init", "--quiet");
        RunGit(upstream, "add", "--all");
        RunGit(upstream, "-c", "user.name=Upstream", "-c", "user.email=upstream@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "Initial");
        this._upstreamCommit = RunGit(upstream, "rev-parse", "HEAD").Trim();

        this._fork = $"{this._directory.Path}/fork.git";
        Git.CloneAsync(upstream, this._fork, CancellationToken.None).GetAwaiter().GetResult();
        RunGit(this._fork, "config", "receive.denyCurrentBranch", "ignore");
        File.WriteAllText($"{this._directory.Path}/riktig-fuzz.yml", TrimmedWorkflow);
    }

    string CorpusDirectory => $"{this._directory.Path}/corpus";

    [Fact]
    public async Task WritesAnEntryWhenTheRefactoredCodePasses()
    {
        var gitHub = new FakeGitHub(this._fork);
        var riktigPy = RenamingRiktigPy();

        var outcome = await new Curator(gitHub, riktigPy, new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay).CurateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(CurationVerdict.Passed, outcome.Verdict);
        var entry = Assert.Single(CorpusLoader.LoadDirectory(CorpusDirectory)).Value;
        Assert.Equal(CorpusWriter.EntryFileName("example/project"), Path.GetFileName(outcome.EntryPath));
        Assert.Equal("example/project", entry.Upstream);
        Assert.Equal("RiktigRefactor-Corpus/project", entry.Fork);
        Assert.Equal(this._upstreamCommit, entry.UpstreamCommit);
        Assert.Equal("riktig-fuzz.yml", entry.Workflow);
        Assert.Equal(1, entry.Seed);
        Assert.Equal(riktigPy.Batches[^1].Select(action => action.Location), entry.Actions.Select(action => action.Location));
        Assert.Equal(["example/project"], gitHub.Forked);
        Assert.Equal(["RiktigRefactor-Corpus/project"], gitHub.ActionsEnabled);
    }

    [Fact]
    public async Task WaitsAfterForkingBeforeTheNextGitHubCall()
    {
        var gitHub = new FakeGitHub(this._fork);
        List<(TimeSpan Time, int ActionsEnabledSoFar)> waits = [];
        Task RecordWait(TimeSpan time, CancellationToken cancellationToken)
        {
            waits.Add((time, gitHub.ActionsEnabled.Count));
            return Task.CompletedTask;
        }

        await new Curator(gitHub, RenamingRiktigPy(), new RefactoringSiteFinder("python"), TextWriter.Null, RecordWait).CurateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal([(TimeSpan.FromSeconds(10), 0)], waits);
    }

    [Fact]
    public async Task StartsFromANewCloneWhenAnEarlierAttemptLeftOne()
    {
        var staleFile = $"{this._directory.Path}/work/project/left-by-earlier-attempt.txt";
        Directory.CreateDirectory($"{this._directory.Path}/work/project");
        File.WriteAllText(staleFile, "stale");

        var outcome = await new Curator(new FakeGitHub(this._fork), RenamingRiktigPy(), new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay).CurateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(CurationVerdict.Passed, outcome.Verdict);
        Assert.False(File.Exists(staleFile));
    }

    [Fact]
    public async Task TheBaseCommitReplacesTheWorkflowsAndIsTagged()
    {
        var outcome = await new Curator(new FakeGitHub(this._fork), RenamingRiktigPy(), new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay).CurateAsync(Request(), TestContext.Current.CancellationToken);

        var baseCommit = CorpusLoader.Parse(File.ReadAllText(outcome.EntryPath!)).BaseCommit;
        Assert.Equal(baseCommit, RunGit(this._fork, "rev-parse", "refs/tags/riktig-fuzz/base").Trim());
        Assert.Equal(this._upstreamCommit, RunGit(this._fork, "rev-parse", $"{baseCommit}^").Trim());
        Assert.Equal(".github/workflows/riktig-fuzz.yml\nREADME.md\npkg/shapes.py\n", RunGit(this._fork, "ls-tree", "-r", "--name-only", baseCommit));
        Assert.Equal(TrimmedWorkflow, RunGit(this._fork, "show", $"{baseCommit}:.github/workflows/riktig-fuzz.yml"));
    }

    [Fact]
    public async Task RunsTheWorkflowOnTheBaseCommitThenOnTheRefactoredCommit()
    {
        var gitHub = new FakeGitHub(this._fork);

        var outcome = await new Curator(gitHub, RenamingRiktigPy(), new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay).CurateAsync(Request(), TestContext.Current.CancellationToken);

        var baseCommit = CorpusLoader.Parse(File.ReadAllText(outcome.EntryPath!)).BaseCommit;
        Assert.Equal(
            ["riktig-fuzz/curation/baseline-1", "riktig-fuzz/curation/baseline-2", "riktig-fuzz/curation/baseline-3", "riktig-fuzz/curation/refactored"],
            gitHub.Runs.Select(run => run.Branch));
        Assert.All(gitHub.Runs.Take(3), run => Assert.Equal(baseCommit, run.Commit));
        var refactoredCommit = gitHub.Runs[3].Commit;
        Assert.Equal(baseCommit, RunGit(this._fork, "rev-parse", $"{refactoredCommit}^").Trim());
        Assert.Contains("# refactored", RunGit(this._fork, "show", $"{refactoredCommit}:pkg/shapes.py"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeletesTheBranchesItPushed()
    {
        await new Curator(new FakeGitHub(this._fork), RenamingRiktigPy(), new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay).CurateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.DoesNotContain("riktig-fuzz/", RunGit(this._fork, "branch", "--list"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RejectsAProjectWhoseBaselineFailsOnce()
    {
        var gitHub = new FakeGitHub(this._fork) { Conclusion = (branch, _) => branch.EndsWith("baseline-2", StringComparison.Ordinal) ? "failure" : "success" };

        var outcome = await new Curator(gitHub, RenamingRiktigPy(), new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay).CurateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(CurationVerdict.Rejected, outcome.Verdict);
        Assert.Contains("runs/2", outcome.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(CorpusDirectory));
        Assert.Equal(string.Empty, RunGit(this._fork, "tag", "--list"));
        Assert.DoesNotContain("riktig-fuzz/", RunGit(this._fork, "branch", "--list"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeepsTheEntryWhenTheRefactoredCodeFails()
    {
        var gitHub = new FakeGitHub(this._fork) { Conclusion = (branch, _) => branch.EndsWith("refactored", StringComparison.Ordinal) ? "failure" : "success" };

        var outcome = await new Curator(gitHub, RenamingRiktigPy(), new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay).CurateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(CurationVerdict.RefactoredWorkflowFailed, outcome.Verdict);
        Assert.True(File.Exists(outcome.EntryPath));
    }

    [Fact]
    public async Task RejectsAProjectWhenNoCandidateIsAccepted()
    {
        var outcome = await new Curator(new FakeGitHub(this._fork), new FakeRiktigPy { Accepts = _ => false }, new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay)
            .CurateAsync(Request(), TestContext.Current.CancellationToken);

        Assert.Equal(CurationVerdict.Rejected, outcome.Verdict);
        Assert.False(Directory.Exists(CorpusDirectory));
    }

    [Fact]
    public async Task CuratingAgainGivesTheSameEntry()
    {
        var first = await new Curator(new FakeGitHub(this._fork), RenamingRiktigPy(), new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay).CurateAsync(Request(), TestContext.Current.CancellationToken);
        var firstJson = File.ReadAllText(first.EntryPath!);
        Directory.Delete(CorpusDirectory, recursive: true);

        var second = await new Curator(new FakeGitHub(this._fork), RenamingRiktigPy(), new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay)
            .CurateAsync(Request() with { WorkDirectory = $"{this._directory.Path}/work-again" }, TestContext.Current.CancellationToken);

        Assert.Equal(firstJson, File.ReadAllText(second.EntryPath!));
    }

    [Fact]
    public async Task RefusesAnAbbreviatedUpstreamCommitBeforeForking()
    {
        var gitHub = new FakeGitHub(this._fork);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new Curator(gitHub, RenamingRiktigPy(), new RefactoringSiteFinder("python"), TextWriter.Null, NoDelay).CurateAsync(Request() with { UpstreamCommit = this._upstreamCommit[..7] }, TestContext.Current.CancellationToken));
        Assert.Empty(gitHub.Forked);
    }

    public void Dispose()
    {
        this._directory.Dispose();
        GC.SuppressFinalize(this);
    }

    static FakeRiktigPy RenamingRiktigPy()
    {
        return new FakeRiktigPy
        {
            Accepts = action => action.Refactoring == "rename",
            Apply = (workspace, _) => File.AppendAllText(Path.Combine(workspace, "pkg", "shapes.py"), "# refactored\n"),
        };
    }

    static Task NoDelay(TimeSpan time, CancellationToken cancellationToken) => Task.CompletedTask;

    static string RunGit(string repository, params string[] arguments)
    {
        return Git.RunAsync(repository, arguments, CancellationToken.None).GetAwaiter().GetResult();
    }

    CurationRequest Request()
    {
        return new CurationRequest(
            "example/project",
            this._upstreamCommit,
            $"{this._directory.Path}/riktig-fuzz.yml",
            Seed: 1,
            CountPerRefactoring: 2,
            MaxCandidates: 50,
            CandidateTimeLimit: TimeSpan.FromSeconds(60),
            SelectionTimeLimit: TimeSpan.FromHours(1),
            BaselineRuns: 3,
            CorpusDirectory,
            $"{this._directory.Path}/work");
    }
}
