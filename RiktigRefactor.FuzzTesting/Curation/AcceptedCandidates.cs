using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>The candidates accepted so far, by refactoring, from which a batch is shared out equally.</summary>
public class AcceptedCandidates(IReadOnlyList<string> refactorings, int batchSize)
{
    readonly Dictionary<string, List<RefactoringAction>> _byRefactoring = refactorings.ToDictionary(refactoring => refactoring, _ => new List<RefactoringAction>());

    public int Total => this._byRefactoring.Values.Sum(actions => actions.Count);

    /// <summary>Whether the batch can be filled with every refactoring having its equal share.</summary>
    public bool FillsEveryShare => Total >= batchSize && this._byRefactoring.Values.All(actions => actions.Count >= EqualShare);

    int EqualShare => batchSize / Math.Max(1, this._byRefactoring.Count);

    /// <summary>Whether more of this refactoring could never be used, because it alone could fill the batch.</summary>
    public bool HasEnoughOf(string refactoring) => CountOf(refactoring) >= batchSize;

    public int CountOf(string refactoring) => this._byRefactoring[refactoring].Count;

    public void Add(RefactoringAction action) => this._byRefactoring[action.Refactoring].Add(action);

    /// <summary>Takes one of each refactoring in turn until the batch is full or none are left.</summary>
    public IReadOnlyList<RefactoringAction> TakeBatch()
    {
        var rounds = this._byRefactoring.Values.Select(actions => actions.Count).DefaultIfEmpty().Max();
        return
        [
            .. Enumerable.Range(0, rounds)
                .SelectMany(round => refactorings.Where(refactoring => CountOf(refactoring) > round).Select(refactoring => this._byRefactoring[refactoring][round]))
                .Take(batchSize),
        ];
    }
}
