using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <summary>The tool under test.</summary>
public interface IRiktigPy
{
    /// <summary>Tries one action alone, without applying it; kills the tool, and its child processes, after <paramref name="timeLimit"/>.</summary>
    Task<SingleRefactoringOutcome> TryAsync(string workspace, RefactoringAction action, TimeSpan timeLimit, CancellationToken cancellationToken);

    /// <summary>Runs an atomic batch; with <paramref name="apply"/>, a successful batch writes its edits to the workspace.</summary>
    Task<BatchResult> RunBatchAsync(string workspace, IReadOnlyList<RefactoringAction> actions, bool apply, CancellationToken cancellationToken);
}
