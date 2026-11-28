using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Running;

/// <param name="Message">What the verdict means for this run, such as the tool's error.</param>
public record RunOutcome(RunVerdict Verdict, string Message)
{
    /// <summary>The workflow's run on the base commit, once it has finished.</summary>
    public WorkflowRun? BaselineRun { get; init; }

    /// <summary>The workflow's run on the refactored code, once it has finished.</summary>
    public WorkflowRun? RefactoredRun { get; init; }

    public IReadOnlyList<RefusedAction> RefusedActions { get; init; } = [];
}
