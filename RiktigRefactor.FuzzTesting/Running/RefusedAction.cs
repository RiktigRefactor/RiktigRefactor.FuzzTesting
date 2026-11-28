using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Running;

/// <param name="Line">The action's 1-based line in the batch.</param>
/// <param name="ConflictsWith">The lines of the actions this one conflicts with.</param>
public record RefusedAction(int Line, RefactoringAction Action, IReadOnlyList<RefusalReason> Reasons, IReadOnlyList<int> ConflictsWith);
