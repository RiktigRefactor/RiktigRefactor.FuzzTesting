namespace RiktigRefactor.FuzzTesting.Local;

/// <param name="Checkout">A git repository; its <c>HEAD</c> is cloned, so the checkout itself is never changed.</param>
/// <param name="SetupCommand">Run once in the clone before the first test run.</param>
/// <param name="TestCommand">Decides pass or fail, by its exit code; it must also build.</param>
/// <param name="Count">How many refactorings to apply.</param>
/// <param name="MaxTries">How many candidates to try at most, refused ones included.</param>
/// <param name="Refactorings">The refactorings to try; all when empty.</param>
/// <param name="TimeBudget">How long the run may take; it stops applying in time to test the result, and finds the step that breaks the tests only if there is time.</param>
/// <param name="RoundTrip">Apply Make Method Static, each followed by its inverse.</param>
public record LocalRequest(
    string Checkout,
    string WorkDirectory,
    string? SetupCommand,
    string TestCommand,
    TimeSpan TestTimeLimit,
    int Seed,
    int Count,
    int MaxTries,
    IReadOnlyList<string> Refactorings,
    bool RoundTrip,
    TimeSpan? TimeBudget = null);
