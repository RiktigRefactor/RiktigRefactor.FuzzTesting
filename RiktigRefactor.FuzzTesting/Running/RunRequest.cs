using System.Text.RegularExpressions;
using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Running;

/// <param name="RunId">Names the run's branches, <c>riktig-fuzz/&lt;run id&gt;/baseline</c> and <c>riktig-fuzz/&lt;run id&gt;/refactored</c>.</param>
/// <param name="WorkDirectory">An empty or missing directory to clone the fork into.</param>
public partial record RunRequest(CorpusEntry Entry, string RunId, string WorkDirectory)
{
    /// <summary>Whether <paramref name="runId"/> is safe in a branch name: letters, digits, <c>.</c>, <c>_</c> and <c>-</c>, starting with a letter or digit.</summary>
    public static bool IsValidRunId(string runId) => ValidRunId().IsMatch(runId);

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]*$")]
    private static partial Regex ValidRunId();
}
