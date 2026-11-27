namespace RiktigRefactor.FuzzTesting.Corpus;

/// <param name="UpstreamCommit">The upstream commit the corpus entry was curated from.</param>
/// <param name="BaseCommit">The commit on the fork that adds the trimmed CI workflow to <paramref name="UpstreamCommit"/>; every action's location refers to this commit.</param>
/// <param name="Seed">The seed that curation picked the candidate refactorings with.</param>
/// <param name="Workflow">The file name, under <c>.github/workflows</c> on the fork, of the workflow whose result decides pass or fail.</param>
public record CorpusEntry(
    string Upstream,
    string UpstreamCommit,
    string Fork,
    string BaseCommit,
    string Workflow,
    int Seed,
    IReadOnlyList<RefactoringAction> Actions);
