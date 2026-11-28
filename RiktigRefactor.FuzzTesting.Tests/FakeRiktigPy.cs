using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Tests;

/// <summary>
/// Accepts the actions that <see cref="Accepts"/> accepts.
/// In a batch, an action conflicts with every earlier one that starts on the same line of the same file.
/// </summary>
public class FakeRiktigPy : IRiktigPy
{
    public Func<RefactoringAction, bool> Accepts { get; init; } = _ => true;

    /// <summary>What applying a successful batch does to the workspace.</summary>
    public Action<string, IReadOnlyList<RefactoringAction>> Apply { get; init; } = (_, _) => { };

    /// <summary>When set, every batch fails with a <see cref="RiktigPyException"/> with this message, as when riktig-py crashes.</summary>
    public string? BatchError { get; init; }

    /// <summary>Actions that run past their time limit, and are killed.</summary>
    public Func<RefactoringAction, bool> TimesOut { get; init; } = _ => false;

    /// <summary>When set, a single attempt runs until cancelled, as when riktig-py hangs.</summary>
    public bool HangsUntilCancelled { get; init; }

    public List<RefactoringAction> Tried { get; } = [];

    public List<TimeSpan> TimeLimits { get; } = [];

    public List<IReadOnlyList<RefactoringAction>> Batches { get; } = [];

    public async Task<SingleRefactoringOutcome> TryAsync(string workspace, RefactoringAction action, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        Tried.Add(action);
        TimeLimits.Add(timeLimit);
        if (HangsUntilCancelled)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        if (TimesOut(action))
        {
            return SingleRefactoringOutcome.TimedOut;
        }

        return Accepts(action) ? SingleRefactoringOutcome.Accepted : SingleRefactoringOutcome.Refused;
    }

    public Task<BatchResult> RunBatchAsync(string workspace, IReadOnlyList<RefactoringAction> actions, bool apply, CancellationToken cancellationToken)
    {
        Batches.Add(actions);
        if (BatchError is not null)
        {
            throw new RiktigPyException(BatchError);
        }

        var results = actions.Select((action, index) => ResultFor(actions, index)).ToList();
        var status = results.All(result => result.Status == "success") ? "success" : "refused";
        if (apply && status == "success")
        {
            Apply(workspace, actions);
        }

        return Task.FromResult(new BatchResult(status, results));
    }

    BatchActionResult ResultFor(IReadOnlyList<RefactoringAction> actions, int index)
    {
        var action = actions[index];
        var conflictsWith = Enumerable.Range(0, index)
            .Where(earlier => actions[earlier].Location.File == action.Location.File && actions[earlier].Location.Start.Line == action.Location.Start.Line)
            .Select(earlier => earlier + 1)
            .ToList();
        if (conflictsWith.Count > 0)
        {
            return new BatchActionResult(index + 1, "refused", [new RefusalReason("batch-edits-overlap", "The edits overlap.")], conflictsWith);
        }

        if (!Accepts(action))
        {
            return new BatchActionResult(index + 1, "refused", [new RefusalReason("refused", "The fake refuses this action.")], []);
        }

        return new BatchActionResult(index + 1, "success", [], []);
    }
}
