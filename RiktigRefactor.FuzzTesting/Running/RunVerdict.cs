namespace RiktigRefactor.FuzzTesting.Running;

/// <summary>The verdicts of "A run" in the design.</summary>
public enum RunVerdict
{
    /// <summary>The workflow passes on the base commit and on the refactored code.</summary>
    Pass,

    /// <summary>The workflow fails on the base commit, so the environment changed under the pinned commit.</summary>
    Stale,

    /// <summary>riktig-py refuses an action that it accepted when the entry was curated.</summary>
    NewlyRefused,

    /// <summary>riktig-py errors or crashes on the batch.</summary>
    ToolError,

    /// <summary>The workflow passes on the base commit, but fails on the refactored code: a refactoring broke the project.</summary>
    RefactoredWorkflowFailed,

    /// <summary>The run could not finish, for example because git or gh failed, so there is no verdict on riktig-py.</summary>
    Error,
}
