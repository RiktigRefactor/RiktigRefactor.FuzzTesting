using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>One logical line of Python code: a simple statement, or the header of a compound statement.</summary>
/// <param name="IndentWidth">The indentation, with a tab counting up to the next multiple of 8.</param>
/// <param name="Start">The position of the first token.</param>
/// <param name="End">The position just after the last token, before any trailing comment.</param>
/// <param name="FirstToken">The first token: a name or keyword, or else its first character.</param>
public record PythonStatement(int IndentWidth, Position Start, Position End, string FirstToken);
