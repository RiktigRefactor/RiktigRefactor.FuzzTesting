using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;
using RiktigRefactor.FuzzTesting.Local;

namespace RiktigRefactor.FuzzTesting.Tests;

public class LocalRunnerTests : IDisposable
{
    readonly TemporaryDirectory _directory = new();
    readonly string _checkout;

    public LocalRunnerTests()
    {
        this._checkout = $"{this._directory.Path}/checkout";
        Directory.CreateDirectory(this._checkout);
        File.WriteAllText($"{this._checkout}/code.txt", string.Empty);
        RunGit("init", "--quiet");
        RunGit("add", "--all");
        RunGit("-c", "user.name=Upstream", "-c", "user.email=upstream@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "Base");
    }

    [Fact]
    public async Task PassesWhenTheTestsPassAfterTheRefactorings()
    {
        var outcome = await RunAsync(Sites("one", "two"));

        Assert.Equal(LocalVerdict.Passed, outcome.Verdict);
        Assert.Equal(["one", "two"], outcome.Steps.Select(step => step.Action.Refactoring).Order());
        Assert.Empty(File.ReadAllText($"{this._checkout}/code.txt"));
    }

    [Fact]
    public async Task RecordsTheLineThatAStepWasAskedAbout()
    {
        File.WriteAllText($"{this._checkout}/code.txt", "  total = 0\n");
        RunGit("-c", "user.name=Upstream", "-c", "user.email=upstream@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "--all", "-m", "A line to ask about");

        var outcome = await RunAsync(Sites("one"));

        Assert.Equal("code.txt: total = 0", Assert.Single(outcome.Steps).Site);
    }

    [Fact]
    public async Task NamesTheRefactoringThatBreaksTheTests()
    {
        var outcome = await RunAsync(Sites("one", "two", "breaks", "three", "four"));

        Assert.Equal(LocalVerdict.Broken, outcome.Verdict);
        Assert.Equal("breaks", outcome.Guilty!.Action.Refactoring);
        Assert.Contains("+breaks", outcome.GuiltyDiff, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IsStaleWhenTheTestsFailBeforeAnyRefactoring()
    {
        var outcome = await RunAsync(Sites("one"), new FakeTests(_ => false));

        Assert.Equal(LocalVerdict.Stale, outcome.Verdict);
        Assert.Empty(outcome.Steps);
    }

    [Fact]
    public async Task ReportsAToolErrorEvenWhenTheTestsPass()
    {
        var outcome = await RunAsync(Sites("one", "crashes"));

        Assert.Equal(LocalVerdict.ToolError, outcome.Verdict);
        Assert.Equal("fake crashes", Assert.Single(outcome.Errors).Command);
    }

    [Fact]
    public async Task CountsTheReasonsForRefusals()
    {
        var outcome = await RunAsync(Sites("refused"));

        Assert.Equal(1, outcome.Refusals["refused: non-local-control-flow"]);
    }

    [Fact]
    public async Task TheSameSeedAppliesTheSameRefactoringsInTheSameOrder()
    {
        var first = await RunAsync(Sites("one", "two", "three", "four"));
        var second = await RunAsync(Sites("one", "two", "three", "four"));

        Assert.Equal(first.Steps.Select(step => step.Command), second.Steps.Select(step => step.Command));
    }

    [Fact]
    public async Task TheCloneHasTheCheckoutsOriginSoThatBuildsSeeAValidRepositoryUrl()
    {
        RunGit("remote", "add", "origin", "https://example.com/project.git");

        await RunAsync(Sites("one"));

        var origin = await ProcessRunner.RunCheckedAsync("git", ["remote", "get-url", "origin"], $"{this._directory.Path}/work/checkout", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("https://example.com/project.git", origin.Trim());
    }

    [Fact]
    public async Task ARoundTripThatRestoresTheTextDoesNotPickTheSameMethodAgain()
    {
        File.WriteAllText($"{this._checkout}/Order.cs", "class Order { int One() => 1; int Two() => 2; int Odd() => 3; }");
        RunGit("add", "--all");
        RunGit("-c", "user.name=Upstream", "-c", "user.email=upstream@example.com", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "Add methods");
        var request = new LocalRequest(this._checkout, $"{this._directory.Path}/work", null, "the tests", TimeSpan.FromMinutes(1), Seed: 1, Count: 10, MaxTries: 100, [], RoundTrip: true);
        var runner = new LocalRunner(new FakeStaticTool(), new CSharpCandidateSource(), new FakeTests(_ => true), TextWriter.Null);

        var outcome = await runner.RunAsync(request, CancellationToken.None);

        Assert.Equal(2, outcome.RoundTrips.Count(roundTrip => roundTrip.Result == "restored"));
    }

    public void Dispose()
    {
        this._directory.Dispose();
        GC.SuppressFinalize(this);
    }

    // A run that is killed keeps what it has reported so far.
    [Fact]
    public async Task ReportsTheStepsAndRefusalsSoFarAfterEachCandidate()
    {
        var progress = new List<(LocalVerdict Verdict, int Tried, int Applied, int Refused)>();

        await RunAsync(Sites("one", "refused"), progress: outcome =>
        {
            progress.Add((outcome.Verdict, outcome.Tried, outcome.Steps.Count, outcome.Refusals.Values.Sum()));
            return Task.CompletedTask;
        });

        Assert.All(progress, report => Assert.Equal(LocalVerdict.Unfinished, report.Verdict));
        Assert.Contains(progress, report => report.Tried == 1 && report.Applied + report.Refused == 1);
        Assert.Equal((LocalVerdict.Unfinished, 2, 1, 1), progress[^1]);
    }

    [Fact]
    public async Task StopsApplyingInTimeToTestTheResultWithinTheTimeBudget()
    {
        var clock = new FakeClock();

        var outcome = await RunWithinAsync(TimeSpan.FromMinutes(60), clock, Sites("one", "two", "three", "four", "five", "six", "seven", "eight"), Takes(clock, minutes: 1));

        Assert.Equal(LocalVerdict.Passed, outcome.Verdict);
        Assert.Equal(4, outcome.Steps.Count);
    }

    [Fact]
    public async Task GivesAVerdictWithoutTheGuiltyStepWhenThereIsNoTimeToFindIt()
    {
        var clock = new FakeClock();

        var outcome = await RunWithinAsync(TimeSpan.FromMinutes(40), clock, Sites("breaks", "breaks-too", "breaks-also"), Takes(clock, minutes: 10));

        Assert.Equal(LocalVerdict.Broken, outcome.Verdict);
        Assert.Null(outcome.Guilty);
        Assert.NotEmpty(outcome.Steps);
    }

    Task<LocalOutcome> RunWithinAsync(TimeSpan budget, FakeClock clock, ICandidateSource candidates, ITestCommand tests)
    {
        var request = new LocalRequest(this._checkout, $"{this._directory.Path}/work", null, "the tests", TimeSpan.FromMinutes(1), Seed: 1, Count: 10, MaxTries: 100, [], RoundTrip: false, budget);
        var runner = new LocalRunner(new FakeTool(() => clock.Advance(TimeSpan.FromMinutes(10))), candidates, tests, TextWriter.Null, clock: clock);
        return runner.RunAsync(request, CancellationToken.None);
    }

    /// <summary>Tests that each take <paramref name="minutes"/> on <paramref name="clock"/>, and fail when the code says <c>breaks</c>.</summary>
    static FakeTests Takes(FakeClock clock, int minutes) => new(code =>
    {
        clock.Advance(TimeSpan.FromMinutes(minutes));
        return !code.Contains("breaks", StringComparison.Ordinal);
    });

    static FakeCandidates Sites(params string[] refactorings) => new(refactorings);

    Task<LocalOutcome> RunAsync(ICandidateSource candidates, ITestCommand? tests = null, Func<LocalOutcome, Task>? progress = null)
    {
        var request = new LocalRequest(this._checkout, $"{this._directory.Path}/work", null, "the tests", TimeSpan.FromMinutes(1), Seed: 1, Count: 10, MaxTries: 100, [], RoundTrip: false);
        var runner = new LocalRunner(new FakeTool(), candidates, tests ?? new FakeTests(code => !code.Contains("breaks", StringComparison.Ordinal)), TextWriter.Null, progress);
        return runner.RunAsync(request, CancellationToken.None);
    }

    void RunGit(params string[] arguments) => ProcessRunner.RunCheckedAsync("git", arguments, this._checkout).GetAwaiter().GetResult();

    /// <summary>Offers each refactoring once, at the start of <c>code.txt</c>, until it has been applied.</summary>
    class FakeCandidates(IReadOnlyList<string> refactorings) : ICandidateSource
    {
        public Task<IReadOnlyList<RefactoringAction>> FindAsync(string checkout, int seed, CancellationToken cancellationToken)
        {
            var applied = File.ReadAllLines($"{checkout}/code.txt");
            var start = new Position(1, 1);
            IReadOnlyList<RefactoringAction> sites = [.. refactorings.Except(applied).Select(refactoring => new RefactoringAction(refactoring, new Location("code.txt", start, start), []))];
            return Task.FromResult(sites);
        }
    }

    /// <summary>Applying a refactoring appends its name to <c>code.txt</c>.</summary>
    class FakeTool(Action? onApply = null) : IRefactoringTool
    {
        public async Task<ToolAttempt> ApplyAsync(string checkout, RefactoringAction action, CancellationToken cancellationToken)
        {
            if (action.Refactoring == "refused")
            {
                return new ToolAttempt(ToolOutcome.Refused, "fake refused", """{ "status": "refused", "reasons": [ { "code": "non-local-control-flow" } ] }""");
            }

            if (action.Refactoring == "crashes")
            {
                return new ToolAttempt(ToolOutcome.Error, $"fake {action.Refactoring}", "boom");
            }

            onApply?.Invoke();
            await File.AppendAllTextAsync($"{checkout}/code.txt", action.Refactoring + "\n", cancellationToken);
            return new ToolAttempt(ToolOutcome.Applied, $"fake {action.Refactoring}", string.Empty);
        }
    }

    /// <summary>Makes a method static, and back, in <c>Order.cs</c>; for <c>Odd</c>, back to other text.</summary>
    class FakeStaticTool : IRefactoringTool
    {
        public async Task<ToolAttempt> ApplyAsync(string checkout, RefactoringAction action, CancellationToken cancellationToken)
        {
            var path = $"{checkout}/Order.cs";
            var code = await File.ReadAllTextAsync(path, cancellationToken);
            var name = code.Substring(action.Location.Start.Column - 1, 3);
            var (instance, isStatic) = ($"int {name}()", $"static int {name}(Order order)");
            var changed = action.Refactoring == "make-method-static" ? code.Replace(instance, isStatic, StringComparison.Ordinal) : code.Replace(isStatic, name == "Odd" ? $" {instance}" : instance, StringComparison.Ordinal);
            await File.WriteAllTextAsync(path, changed, cancellationToken);
            return new ToolAttempt(ToolOutcome.Applied, $"fake {action.Refactoring} {name}", string.Empty);
        }
    }

    class FakeClock : TimeProvider
    {
        long _ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => this._ticks;

        public void Advance(TimeSpan time) => this._ticks += time.Ticks;
    }

    class FakeTests(Func<string, bool> passes) : ITestCommand
    {
        public Task<ProcessResult> RunAsync(string directory, string command, TimeSpan timeLimit, CancellationToken cancellationToken)
        {
            var exitCode = passes(File.ReadAllText($"{directory}/code.txt")) ? 0 : 1;
            return Task.FromResult(new ProcessResult(exitCode, string.Empty, string.Empty));
        }
    }
}
