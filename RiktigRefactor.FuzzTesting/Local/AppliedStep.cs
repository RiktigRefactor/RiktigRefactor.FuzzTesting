using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Local;

public record AppliedStep(RefactoringAction Action, string Command, string Site = "");
