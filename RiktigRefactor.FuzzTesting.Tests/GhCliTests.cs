using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Tests;

public class GhCliTests
{
    const string Commit = "89abcdef0123456789abcdef0123456789abcdef";
    const string Organization = "RiktigRefactor-Corpus";

    readonly List<string> _commands = [];

    [Fact]
    public async Task ForksIntoTheOrganization()
    {
        var gh = GhAnswering(_ => """{"nameWithOwner":"RiktigRefactor-Corpus/project","isFork":true,"parent":{"name":"project","owner":{"login":"example"}}}""");

        var fork = await gh.ForkAsync("example/project", Organization, TestContext.Current.CancellationToken);

        Assert.Equal("RiktigRefactor-Corpus/project", fork);
        Assert.Equal(
            [
                "repo fork example/project --org RiktigRefactor-Corpus --default-branch-only --clone=false",
                "repo view RiktigRefactor-Corpus/project --json nameWithOwner,isFork,parent",
            ],
            this._commands);
    }

    [Fact]
    public async Task RefusesARepositoryInTheWayThatIsNotTheFork()
    {
        var gh = GhAnswering(_ => """{"nameWithOwner":"RiktigRefactor-Corpus/project","isFork":false,"parent":null}""");

        await Assert.ThrowsAsync<InvalidOperationException>(() => gh.ForkAsync("example/project", Organization, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EnablesActionsOnTheRepository()
    {
        await GhAnswering(_ => string.Empty).EnableActionsAsync("RiktigRefactor-Corpus/project", TestContext.Current.CancellationToken);

        Assert.Equal(["api --method PUT repos/RiktigRefactor-Corpus/project/actions/permissions -F enabled=true -f allowed_actions=all"], this._commands);
    }

    [Fact]
    public async Task ClonesWithLongPathsEnabledSoWindowsCanCheckOutDeepProjects()
    {
        await GhAnswering(_ => string.Empty).CloneAsync("RiktigRefactor-Corpus/project", "clone", TestContext.Current.CancellationToken);

        Assert.Equal(["repo clone RiktigRefactor-Corpus/project clone -- --quiet --config core.longpaths=true"], this._commands);
    }

    [Fact]
    public async Task WaitsForThePushRunToComplete()
    {
        var answers = new Queue<string>(
        [
            "[]",
            $$"""[{"databaseId":7,"headSha":"{{Commit}}","status":"in_progress","conclusion":"","url":"u7"}]""",
            $$"""[{"databaseId":7,"headSha":"{{Commit}}","status":"completed","conclusion":"failure","url":"u7"}]""",
        ]);
        var gh = GhAnswering(_ => answers.Dequeue());

        var run = await gh.WaitForPushRunAsync("RiktigRefactor-Corpus/project", "riktig-fuzz.yml", "riktig-fuzz/curation/baseline-1", Commit, TestContext.Current.CancellationToken);

        Assert.Equal(new WorkflowRun("u7", "failure"), run);
        Assert.Equal(3, this._commands.Count);
        Assert.Equal(
            $"run list --repo RiktigRefactor-Corpus/project --workflow riktig-fuzz.yml --branch riktig-fuzz/curation/baseline-1 --event push --commit {Commit} --json databaseId,headSha,status,conclusion,url",
            this._commands[0]);
    }

    [Fact]
    public async Task GivesUpWhenNoRunStarts()
    {
        var gh = new GhCli((_, _) => Task.FromResult("[]"), TimeSpan.Zero, TimeSpan.Zero);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gh.WaitForPushRunAsync("RiktigRefactor-Corpus/project", "riktig-fuzz.yml", "b", Commit, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void FindsTheLatestRunForTheCommit()
    {
        var json = $$"""
            [
              {"databaseId":3,"headSha":"{{Commit}}","status":"completed","conclusion":"failure","url":"u3"},
              {"databaseId":5,"headSha":"{{Commit}}","status":"completed","conclusion":"success","url":"u5"},
              {"databaseId":9,"headSha":"0000000000000000000000000000000000000000","status":"queued","conclusion":null,"url":"u9"}
            ]
            """;

        Assert.Equal("u5", GhCli.FindRun(json, Commit)?.Url);
    }

    GhCli GhAnswering(Func<IReadOnlyList<string>, string> answer)
    {
        return new GhCli(
            (arguments, _) =>
            {
                this._commands.Add(string.Join(' ', arguments));
                return Task.FromResult(answer(arguments));
            },
            TimeSpan.Zero,
            TimeSpan.FromHours(1));
    }
}
