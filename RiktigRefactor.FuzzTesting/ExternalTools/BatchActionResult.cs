namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <param name="Line">The action's 1-based line in the batch.</param>
/// <param name="ConflictsWith">The lines of the actions this one conflicts with.</param>
public record BatchActionResult(int Line, string Status, IReadOnlyList<RefusalReason> Reasons, IReadOnlyList<int> ConflictsWith);
