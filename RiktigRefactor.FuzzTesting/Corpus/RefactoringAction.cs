using System.Text.Json.Nodes;

namespace RiktigRefactor.FuzzTesting.Corpus;

/// <summary>One protocol request, without the workspace, which comes from where the fork is checked out.</summary>
public record RefactoringAction(string Refactoring, Location Location, JsonObject Options);
