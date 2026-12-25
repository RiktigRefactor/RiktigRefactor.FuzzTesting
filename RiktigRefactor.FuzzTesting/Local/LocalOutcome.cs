namespace RiktigRefactor.FuzzTesting.Local;

public enum LocalVerdict
{
    Passed,

    /// <summary>The tests fail after the refactorings: at least one changed behavior or broke the build.</summary>
    Broken,

    /// <summary>The tests pass, but the tool failed on a request without refusing it.</summary>
    ToolError,

    /// <summary>The setup or the tests fail on the checkout as it is, so there is nothing to compare with.</summary>
    Stale,

    /// <summary>The run has not ended, or was killed before it did: its tests were not run after the refactorings, or the step that breaks them was not found.</summary>
    Unfinished,
}

/// <param name="Refusals">How often each "refactoring: reason code" refused.</param>
/// <param name="Guilty">The first step after which the tests fail, when the verdict is <see cref="LocalVerdict.Broken"/>.</param>
/// <param name="GuiltyDiff">What that step changed.</param>
public record LocalOutcome(
    LocalVerdict Verdict,
    string Commit,
    int Tried,
    IReadOnlyList<AppliedStep> Steps,
    IReadOnlyList<ToolAttempt> Errors,
    IReadOnlyList<RoundTripResult> RoundTrips,
    IReadOnlyDictionary<string, int> Refusals,
    AppliedStep? Guilty = null,
    string? GuiltyDiff = null,
    string? TestOutput = null);
