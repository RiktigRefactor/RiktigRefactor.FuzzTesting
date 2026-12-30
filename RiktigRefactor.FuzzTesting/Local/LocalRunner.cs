using System.Globalization;
using System.Text.RegularExpressions;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>
/// Applies random refactorings, one after another, to a clone of a checkout, and compares the project's own tests before and after.
/// When they fail afterwards, finds the first refactoring that breaks them.
/// </summary>
/// <param name="progress">Gets what the run has done so far, after each candidate tried, so that a run that is killed keeps it.</param>
public partial class LocalRunner(IRefactoringTool tool, ICandidateSource candidates, ITestCommand testCommand, TextWriter log, Func<LocalOutcome, Task>? progress = null, TimeProvider? clock = null)
{
    readonly TimeProvider _clock = clock ?? TimeProvider.System;

    const int TestOutputLength = 4000;

    public async Task<LocalOutcome> RunAsync(LocalRequest request, CancellationToken cancellationToken)
    {
        var clone = Path.Combine(request.WorkDirectory, "checkout");
        Git.DeleteCloneDirectory(clone);
        await Git.CloneAsync(Path.GetFullPath(request.Checkout), clone, cancellationToken);
        await CopyOriginAsync(Path.GetFullPath(request.Checkout), clone, cancellationToken);
        var commit = (await Git.RunAsync(clone, ["rev-parse", "HEAD"], cancellationToken)).Trim();
        var session = new Session(clone, request, this._clock.GetTimestamp());

        if (request.SetupCommand is not null && (await testCommand.RunAsync(clone, request.SetupCommand, request.TestTimeLimit, cancellationToken)) is { ExitCode: not 0 } setup)
        {
            return session.Outcome(LocalVerdict.Stale, commit, testOutput: Tail(setup));
        }

        var baselineStart = this._clock.GetTimestamp();
        var baseline = await TestAsync(session, cancellationToken);
        session.TestDuration = this._clock.GetElapsedTime(baselineStart);
        if (baseline.ExitCode != 0)
        {
            return session.Outcome(LocalVerdict.Stale, commit, testOutput: Tail(baseline));
        }

        await ResetAsync(clone, cancellationToken);
        await RefactorAsync(session, commit, cancellationToken);
        var after = await TestAsync(session, cancellationToken);
        if (after.ExitCode == 0)
        {
            return session.Outcome(session.Errors.Count == 0 ? LocalVerdict.Passed : LocalVerdict.ToolError, commit);
        }

        await ResetAsync(clone, cancellationToken);
        if ((await TestAsync(session, cancellationToken)).ExitCode != 0)
        {
            log.WriteLine("The tests also fail on the unchanged code now, so they are unreliable.");
            return session.Outcome(LocalVerdict.Stale, commit, testOutput: Tail(after));
        }

        // Finding the step that breaks them takes a test run for each halving.
        await ReportProgressAsync(session, commit, Tail(after));
        var (guilty, diff, output) = await FindGuiltyAsync(session, after, cancellationToken);
        return session.Outcome(LocalVerdict.Broken, commit, guilty, diff, output);
    }

    /// <summary>
    /// Gives the clone the checkout's <c>origin</c>, or none. Builds read it (Source Link),
    /// and a path on this machine is not a valid repository URL to them.
    /// </summary>
    static async Task CopyOriginAsync(string checkout, string clone, CancellationToken cancellationToken)
    {
        var origin = await ProcessRunner.RunAsync("git", ["-C", checkout, "remote", "get-url", "origin"], cancellationToken: cancellationToken);
        if (origin.ExitCode == 0)
        {
            await Git.RunAsync(clone, ["remote", "set-url", "origin", origin.StandardOutput.Trim()], cancellationToken);
        }
        else
        {
            await Git.RunAsync(clone, ["remote", "remove", "origin"], cancellationToken);
        }
    }

    async Task RefactorAsync(Session session, string commit, CancellationToken cancellationToken)
    {
        var random = new Random(session.Request.Seed);
        var pool = new List<RefactoringAction>();
        var poolIsStale = true;
        var triedSinceLastChange = new HashSet<string>(StringComparer.Ordinal);
        var restoredMethods = new HashSet<string>(StringComparer.Ordinal);
        while (session.Steps.Count < session.Request.Count && session.Tried < session.Request.MaxTries && HasTimeToApply(session))
        {
            if (poolIsStale)
            {
                var found = await candidates.FindAsync(session.Clone, random.Next(), cancellationToken);
                pool = [.. found.Where(session.Wants)];
                poolIsStale = false;
                triedSinceLastChange.Clear();
            }

            if (pool.Count == 0)
            {
                break;
            }

            var candidate = Take(pool, random);
            if (!triedSinceLastChange.Add(candidate.Describe() + candidate.Options.ToJsonString()))
            {
                continue;
            }

            var before = session.Request.RoundTrip ? await ReadSourcesAsync(session.Clone, cancellationToken) : null;
            var method = before is null ? null : $"{candidate.Location.File} {RoundTripInverse.MethodAt(candidate.Location.Start, before[candidate.Location.File])}";
            if (method is not null && restoredMethods.Contains(method))
            {
                continue;
            }

            session.Tried++;
            var applyStart = this._clock.GetTimestamp();
            var isApplied = await TryApplyAsync(session, candidate, cancellationToken);
            var applyDuration = this._clock.GetElapsedTime(applyStart);
            session.LongestApply = applyDuration > session.LongestApply ? applyDuration : session.LongestApply;
            if (isApplied)
            {
                session.TimeApplying += applyDuration;
            }

            await ReportProgressAsync(session, commit);
            if (!isApplied)
            {
                continue;
            }

            poolIsStale = true;
            if (before is not null && await InvertAsync(session, candidate, before, cancellationToken))
            {
                restoredMethods.Add(method!);

                // The text is as it was, so the candidates still fit it.
                poolIsStale = false;
            }

            await ReportProgressAsync(session, commit);
        }
    }

    /// <summary>
    /// Whether another refactoring still leaves time to test the result.
    /// A third of the budget is kept back, to find the step that breaks the tests.
    /// </summary>
    bool HasTimeToApply(Session session)
    {
        if (session.Request.TimeBudget is not { } budget)
        {
            return true;
        }

        var testingTwice = (2 * session.TestDuration) + session.LongestApply;
        var kept = testingTwice > budget / 3 ? testingTwice : budget / 3;
        return this._clock.GetElapsedTime(session.Start) < budget - kept;
    }

    /// <summary>Whether the first <paramref name="count"/> steps can be applied again and tested before the budget is up.</summary>
    bool HasTimeToTestFirst(Session session, int count)
    {
        if (session.Request.TimeBudget is not { } budget)
        {
            return true;
        }

        var replay = session.TimeApplying * count / session.Steps.Count;
        return this._clock.GetElapsedTime(session.Start) + replay + session.TestDuration <= budget;
    }

    async Task ReportProgressAsync(Session session, string commit, string? testOutput = null)
    {
        if (progress is not null)
        {
            await progress(session.Outcome(LocalVerdict.Unfinished, commit, testOutput: testOutput));
        }
    }

    /// <summary>A random candidate of a random refactoring, so a refactoring with many places doesn't crowd out the others.</summary>
    static RefactoringAction Take(List<RefactoringAction> pool, Random random)
    {
        var refactorings = pool.Select(action => action.Refactoring).Distinct().Order(StringComparer.Ordinal).ToList();
        var refactoring = refactorings[random.Next(refactorings.Count)];
        var ofRefactoring = pool.Where(action => action.Refactoring == refactoring).ToList();
        var candidate = ofRefactoring[random.Next(ofRefactoring.Count)];
        pool.Remove(candidate);
        return candidate;
    }

    async Task<bool> TryApplyAsync(Session session, RefactoringAction action, CancellationToken cancellationToken)
    {
        var site = await SiteAsync(session.Clone, action, cancellationToken);
        var attempt = await tool.ApplyAsync(session.Clone, action, cancellationToken);
        if (attempt.Outcome == ToolOutcome.Error && !session.Errors.Any(error => error.Command == attempt.Command))
        {
            log.WriteLine($"Tool error: {attempt.Command}");
            session.Errors.Add(attempt);
        }

        if (attempt.Outcome == ToolOutcome.Refused)
        {
            session.CountRefusal(action.Refactoring, attempt.Output);
        }

        if (attempt.Outcome != ToolOutcome.Applied)
        {
            return false;
        }

        log.WriteLine($"Applied {action.Describe()}");
        session.Steps.Add(new AppliedStep(action, attempt.Command, site));
        return true;
    }

    /// <summary>The file and the line's text, which name a place better than a line number that earlier steps move.</summary>
    static async Task<string> SiteAsync(string clone, RefactoringAction action, CancellationToken cancellationToken)
    {
        var (file, start, _) = action.Location;
        var lines = await File.ReadAllLinesAsync(Path.Combine(clone, file), cancellationToken);
        return $"{file}: {lines.ElementAtOrDefault(start.Line - 1)?.Trim()}";
    }

    /// <returns>Whether the inverse gave back the original text.</returns>
    async Task<bool> InvertAsync(Session session, RefactoringAction makeStatic, IReadOnlyDictionary<string, string> before, CancellationToken cancellationToken)
    {
        var file = makeStatic.Location.File;
        var after = await File.ReadAllTextAsync(Path.Combine(session.Clone, file), cancellationToken);
        var inverse = RoundTripInverse.Of(makeStatic, before[file], after);
        if (inverse is null)
        {
            session.RoundTrips.Add(new RoundTripResult(makeStatic, "not invertible"));
            return false;
        }

        var errorsBefore = session.Errors.Count;
        if (!await TryApplyAsync(session, inverse, cancellationToken))
        {
            var result = session.Errors.Count > errorsBefore ? "inverse failed" : "inverse refused";
            session.RoundTrips.Add(new RoundTripResult(makeStatic, result));
            return false;
        }

        var restored = await ReadSourcesAsync(session.Clone, cancellationToken);
        var differing = before.Keys.Union(restored.Keys).Where(path => before.GetValueOrDefault(path) != restored.GetValueOrDefault(path)).Order(StringComparer.Ordinal).ToList();
        session.RoundTrips.Add(new RoundTripResult(makeStatic, differing.Count == 0 ? "restored" : $"text differs in {string.Join(", ", differing)}"));
        return differing.Count == 0;
    }

    static async Task<IReadOnlyDictionary<string, string>> ReadSourcesAsync(string clone, CancellationToken cancellationToken)
    {
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in await Git.ListTrackedFilesAsync(clone, "*.cs", cancellationToken))
        {
            sources[path] = await File.ReadAllTextAsync(Path.Combine(clone, path), cancellationToken);
        }

        return sources;
    }

    /// <summary>Binary search for the shortest prefix of the steps after which the tests fail; the tool gives the same edits each time.</summary>
    async Task<(AppliedStep? Guilty, string? Diff, string TestOutput)> FindGuiltyAsync(Session session, ProcessResult failure, CancellationToken cancellationToken)
    {
        var passing = 0;
        var failing = session.Steps.Count;
        var failingOutput = Tail(failure);
        while (failing - passing > 1)
        {
            var middle = (passing + failing) / 2;
            if (!HasTimeToTestFirst(session, middle))
            {
                log.WriteLine("There is no time left to find the refactoring that breaks the tests.");
                return (null, null, failingOutput);
            }

            log.WriteLine($"Testing the first {middle.ToString(CultureInfo.InvariantCulture)} of {session.Steps.Count.ToString(CultureInfo.InvariantCulture)} refactorings.");
            await ReplayAsync(session, middle, cancellationToken);
            var result = await TestAsync(session, cancellationToken);
            if (result.ExitCode == 0)
            {
                passing = middle;
            }
            else
            {
                failing = middle;
                failingOutput = Tail(result);
            }
        }

        if (!HasTimeToTestFirst(session, failing))
        {
            return (null, null, failingOutput);
        }

        var guilty = session.Steps[failing - 1];
        await ReplayAsync(session, failing - 1, cancellationToken);
        await Git.RunAsync(session.Clone, ["add", "--all"], cancellationToken);
        await tool.ApplyAsync(session.Clone, guilty.Action, cancellationToken);
        await Git.RunAsync(session.Clone, ["add", "--all", "--intent-to-add"], cancellationToken);
        var diff = await Git.RunAsync(session.Clone, ["diff"], cancellationToken);
        return (guilty, diff, failingOutput);
    }

    async Task ReplayAsync(Session session, int count, CancellationToken cancellationToken)
    {
        await ResetAsync(session.Clone, cancellationToken);
        foreach (var step in session.Steps.Take(count))
        {
            var attempt = await tool.ApplyAsync(session.Clone, step.Action, cancellationToken);
            if (attempt.Outcome != ToolOutcome.Applied)
            {
                throw new InvalidOperationException($"Replaying did not repeat: {attempt.Command}\n{attempt.Output}");
            }
        }
    }

    /// <summary>Puts the clone back as committed, keeping ignored files such as build output.</summary>
    static async Task ResetAsync(string clone, CancellationToken cancellationToken)
    {
        await Git.RunAsync(clone, ["reset", "--quiet", "--hard", "HEAD"], cancellationToken);
        await Git.RunAsync(clone, ["clean", "--quiet", "--force", "-d"], cancellationToken);
    }

    Task<ProcessResult> TestAsync(Session session, CancellationToken cancellationToken)
    {
        log.WriteLine($"Running: {session.Request.TestCommand}");
        return testCommand.RunAsync(session.Clone, session.Request.TestCommand, session.Request.TestTimeLimit, cancellationToken);
    }

    static string Tail(ProcessResult result)
    {
        var output = result.StandardOutput + result.StandardError;
        return output.Length <= TestOutputLength ? output : output[^TestOutputLength..];
    }

    [GeneratedRegex("\"code\"\\s*:\\s*\"([a-z0-9-]+)\"")]
    private static partial Regex RefusalCodePattern();

    class Session(string clone, LocalRequest request, long start)
    {
        public string Clone => clone;

        public long Start => start;

        public TimeSpan TestDuration { get; set; }

        public TimeSpan LongestApply { get; set; }

        /// <summary>How long applying the steps took, which replaying them takes again.</summary>
        public TimeSpan TimeApplying { get; set; }

        public LocalRequest Request => request;

        public int Tried { get; set; }

        public List<AppliedStep> Steps { get; } = [];

        public List<ToolAttempt> Errors { get; } = [];

        public List<RoundTripResult> RoundTrips { get; } = [];

        public SortedDictionary<string, int> Refusals { get; } = [with(StringComparer.Ordinal)];

        public void CountRefusal(string refactoring, string output)
        {
            foreach (var code in RefusalCodePattern().Matches(output).Select(match => match.Groups[1].Value).Distinct())
            {
                var key = $"{refactoring}: {code}";
                Refusals[key] = Refusals.GetValueOrDefault(key) + 1;
            }
        }

        public bool Wants(RefactoringAction action)
        {
            if (request.RoundTrip)
            {
                return action.Refactoring == "make-method-static";
            }

            return request.Refactorings.Count == 0 || request.Refactorings.Contains(action.Refactoring);
        }

        public LocalOutcome Outcome(LocalVerdict verdict, string commit, AppliedStep? guilty = null, string? diff = null, string? testOutput = null) => new(verdict, commit, Tried, Steps, Errors, RoundTrips, Refusals, guilty, diff, testOutput);
    }
}
