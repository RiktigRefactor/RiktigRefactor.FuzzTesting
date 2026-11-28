namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <param name="Status"><c>success</c>, <c>partial</c> or <c>refused</c>.</param>
public record BatchResult(string Status, IReadOnlyList<BatchActionResult> Results);
