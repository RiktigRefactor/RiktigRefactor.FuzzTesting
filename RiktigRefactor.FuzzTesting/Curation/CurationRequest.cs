namespace RiktigRefactor.FuzzTesting.Curation;

/// <param name="Upstream">The upstream repository, <c>owner/repo</c>.</param>
/// <param name="UpstreamCommit">The full SHA of the upstream commit to curate.</param>
/// <param name="WorkflowPath">The local path of the hand-trimmed workflow, which becomes <c>riktig-fuzz.yml</c>.</param>
/// <param name="CountPerRefactoring">How many candidates of each refactoring riktig-py must accept before they are tried as one batch.</param>
/// <param name="MaxCandidates">How many candidates to try at most, or null for 25 times the batch size.</param>
/// <param name="CandidateTimeLimit">How long riktig-py may take on one candidate before it is killed and the candidate skipped.</param>
/// <param name="SelectionTimeLimit">How long selecting candidates may take in all.</param>
/// <param name="BaselineRuns">How many times the workflow must pass on the base commit.</param>
/// <param name="WorkDirectory">An empty or missing directory to clone the fork into.</param>
public record CurationRequest(
    string Upstream,
    string UpstreamCommit,
    string WorkflowPath,
    int Seed,
    int CountPerRefactoring,
    int? MaxCandidates,
    TimeSpan CandidateTimeLimit,
    TimeSpan SelectionTimeLimit,
    int BaselineRuns,
    string CorpusDirectory,
    string WorkDirectory);
