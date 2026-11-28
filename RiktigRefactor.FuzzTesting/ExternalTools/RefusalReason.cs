namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <summary>Why riktig-py refused an action.</summary>
/// <param name="Code">A refusal code, such as <c>batch-semantic-conflict</c>.</param>
public record RefusalReason(string Code, string Message);
