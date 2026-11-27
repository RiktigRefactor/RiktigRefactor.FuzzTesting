using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;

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

    public List<RefactoringAction> Tried { get; } = [];

    public List<IReadOnlyList<RefactoringAction>> Batches { get; } = [];

    public Task<SingleRefactoringOutcome> TryAsync(string workspace, RefactoringAction action, CancellationToken cancellationToken)
    {
        this.Tried.Add(action);
        return Task.FromResult(this.Accepts(action) ? SingleRefactoringOutcome.Accepted : SingleRefactoringOutcome.Refused);
    }

    public Task<BatchResult> RunBatchAsync(string workspace, IReadOnlyList<RefactoringAction> actions, bool apply, CancellationToken cancellationToken)
    {
        this.Batches.Add(actions);
        var results = actions.Select((action, index) => this.ResultFor(actions, index)).ToList();
        var status = results.All(result => result.Status == "success") ? "success" : "refused";
        if (apply && status == "success")
        {
            this.Apply(workspace, actions);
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
            return new BatchActionResult(index + 1, "refused", ["batch-edits-overlap"], conflictsWith);
        }

        if (!this.Accepts(action))
        {
            return new BatchActionResult(index + 1, "refused", ["refused"], []);
        }

        return new BatchActionResult(index + 1, "success", [], []);
    }
}
