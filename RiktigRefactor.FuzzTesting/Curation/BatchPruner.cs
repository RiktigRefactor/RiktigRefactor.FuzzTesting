using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Curation;

public static class BatchPruner
{
    /// <summary>
    /// Drops every action the batch refuses, and runs it again, until the batch succeeds.
    /// When two actions conflict, the tool refuses the later one, so dropping the refused actions keeps the earlier ones.
    /// </summary>
    /// <returns>The actions that succeed together, in their original order; possibly none.</returns>
    public static async Task<IReadOnlyList<RefactoringAction>> PruneAsync(IRiktigPy riktigPy, string workspace, IReadOnlyList<RefactoringAction> actions, TextWriter log, CancellationToken cancellationToken)
    {
        var remaining = actions;
        while (remaining.Count > 0)
        {
            var result = await riktigPy.RunBatchAsync(workspace, remaining, apply: false, cancellationToken);
            if (result.Status == "success")
            {
                return remaining;
            }

            var refusedLines = result.Results.Where(actionResult => actionResult.Status != "success").Select(actionResult => actionResult.Line).ToHashSet();
            if (refusedLines.Count == 0)
            {
                throw new RiktigPyException($"The batch has status '{result.Status}', but refuses none of its actions.");
            }

            LogRefusals(log, remaining, result);
            remaining = [.. remaining.Where((_, index) => !refusedLines.Contains(index + 1))];
        }

        return remaining;
    }

    static void LogRefusals(TextWriter log, IReadOnlyList<RefactoringAction> actions, BatchResult result)
    {
        foreach (var refused in result.Results.Where(actionResult => actionResult.Status != "success"))
        {
            var action = actions[refused.Line - 1];
            var conflicts = refused.ConflictsWith.Count == 0 ? "no other action" : $"line(s) {string.Join(", ", refused.ConflictsWith)}";
            log.WriteLine($"Dropping batch line {refused.Line} ({Describe(action)}): {string.Join(", ", refused.ReasonCodes)}, conflicting with {conflicts}.");
        }
    }

    static string Describe(RefactoringAction action)
    {
        return $"{action.Refactoring} {action.Location.File} {action.Location.Start.Line}:{action.Location.Start.Column}-{action.Location.End.Line}:{action.Location.End.Column}";
    }
}
