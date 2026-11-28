using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <summary>The tool under test.</summary>
public interface IRiktigPy
{
    Task<SingleRefactoringOutcome> TryAsync(string workspace, RefactoringAction action, CancellationToken cancellationToken);

    /// <summary>Runs an atomic batch; with <paramref name="apply"/>, a successful batch writes its edits to the workspace.</summary>
    Task<BatchResult> RunBatchAsync(string workspace, IReadOnlyList<RefactoringAction> actions, bool apply, CancellationToken cancellationToken);
}
