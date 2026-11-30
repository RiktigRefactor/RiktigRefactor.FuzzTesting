namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>
/// The refactorings of riktig-py that curation does not try, each with the reason.
/// Every other refactoring in riktig-py's registry (riktigrefactor.refactorings) must have places to try,
/// from <see cref="CandidateGenerator"/> or find_refactoring_sites.py; RiktigPyIntegrationTests checks.
/// </summary>
public static class RefactoringsNotFuzzed
{
    public static IReadOnlyDictionary<string, string> Reasons { get; } = new Dictionary<string, string>(StringComparer.Ordinal);
}
