namespace RiktigRefactor.FuzzTesting.Curation;

public enum CurationVerdict
{
    /// <summary>The entry is written, and the workflow passes on the refactored code.</summary>
    Passed,

    /// <summary>The entry is written, but the workflow fails on the refactored code: riktig-py has a bug.</summary>
    RefactoredWorkflowFailed,

    /// <summary>The project can't be an entry, and nothing is written.</summary>
    Rejected,
}
