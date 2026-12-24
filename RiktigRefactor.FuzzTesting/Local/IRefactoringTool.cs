using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>A refactoring tool under test, applying one refactoring at a time to a checkout.</summary>
public interface IRefactoringTool
{
    Task<ToolAttempt> ApplyAsync(string checkout, RefactoringAction action, CancellationToken cancellationToken);
}
