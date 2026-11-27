namespace RiktigRefactor.FuzzTesting.Curation;

/// <param name="Path">The path relative to the workspace, with <c>/</c> separators.</param>
public record PythonSourceFile(string Path, string Text);
