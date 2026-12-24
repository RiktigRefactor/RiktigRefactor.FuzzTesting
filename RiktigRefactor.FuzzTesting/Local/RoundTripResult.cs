using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Local;

/// <param name="Result">Such as "restored", "text differs in ..." or "inverse refused".</param>
public record RoundTripResult(RefactoringAction MakeStatic, string Result);
