namespace RiktigRefactor.FuzzTesting.Curation;

/// <param name="Identifiers">The names in the code, outside comments and strings, without keywords.</param>
public record ScannedPythonSource(IReadOnlyList<PythonIdentifier> Identifiers, IReadOnlyList<PythonStatement> Statements);
