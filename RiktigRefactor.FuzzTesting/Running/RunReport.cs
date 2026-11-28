using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Running;

/// <summary>What a run of one entry prints, and writes to the GitHub step summary.</summary>
/// <param name="EntryPath">The entry's file, as given on the command line.</param>
/// <param name="RiktigPyCommit">The RiktigRefactor.Python commit that riktig-py was built from, if known.</param>
public record RunReport(string EntryPath, CorpusEntry Entry, string? RiktigPyCommit, RunOutcome Outcome)
{
    public const string RiktigPyRepository = "RiktigRefactor/RiktigRefactor.Python";

    /// <summary>0 for a pass, 1 for a failure, 2 for a run that could not finish, and 3 for a stale entry.</summary>
    public int ExitCode => Outcome.Verdict switch
    {
        RunVerdict.Pass => 0,
        RunVerdict.Error => 2,
        RunVerdict.Stale => 3,
        _ => 1,
    };

    public string Headline => Outcome.Verdict switch
    {
        RunVerdict.Pass => "Pass",
        RunVerdict.Stale => "Stale",
        RunVerdict.NewlyRefused => "Fail: newly refused",
        RunVerdict.ToolError => "Fail: tool error",
        RunVerdict.RefactoredWorkflowFailed => "Fail: CI",
        RunVerdict.Error => "Error: the run could not finish",
        _ => throw new InvalidOperationException($"Unknown verdict {Outcome.Verdict}."),
    };

    string RiktigPyCommitUrl => $"https://github.com/{RiktigPyRepository}/commit/{RiktigPyCommit}";

    public string ToText()
    {
        List<string> lines =
        [
            $"{Entry.Upstream}: {Headline}",
            Outcome.Message,
            $"Baseline run: {DescribeRun(Outcome.BaselineRun)}",
            $"Refactored run: {DescribeRun(Outcome.RefactoredRun)}",
            $"riktig-py: {DescribeRiktigPyCommit()}",
            .. Outcome.RefusedActions.Select(action => $"Refused: {DescribeRefusal(action)}"),
        ];
        return string.Join('\n', lines) + '\n';
    }

    public string ToMarkdown()
    {
        var shortBaseCommit = Entry.BaseCommit[..7];
        var markdown = $"""
            ### {Entry.Upstream}: {Headline}

            {Outcome.Message}

            | Entry | Fork | Baseline CI | Refactored CI | riktig-py |
            |---|---|---|---|---|
            | `{EntryPath}` | [{Entry.Fork}](https://github.com/{Entry.Fork}) at [`{shortBaseCommit}`](https://github.com/{Entry.Fork}/commit/{Entry.BaseCommit}) | {MarkdownRun(Outcome.BaselineRun)} | {MarkdownRun(Outcome.RefactoredRun)} | {MarkdownRiktigPyCommit()} |

            """;
        if (Outcome.RefusedActions.Count > 0)
        {
            markdown += "Refused actions:\n\n" + string.Concat(Outcome.RefusedActions.Select(action => $"- {MarkdownRefusal(action)}\n")) + "\n";
        }

        return markdown;
    }

    static string DescribeRun(WorkflowRun? run) => run is null ? "not run" : $"{run.Conclusion} {run.Url}";

    static string MarkdownRun(WorkflowRun? run) => run is null ? "not run" : $"[{run.Conclusion}]({run.Url})";

    static string DescribeRefusal(RefusedAction action)
    {
        return $"line {action.Line} ({action.Action.Describe()}): {string.Join("; ", action.Reasons.Select(reason => $"{reason.Code}: {reason.Message}"))}{DescribeConflicts(action)}";
    }

    static string MarkdownRefusal(RefusedAction action)
    {
        return $"line {action.Line}, `{action.Action.Describe()}`: {string.Join("; ", action.Reasons.Select(reason => $"`{reason.Code}` {reason.Message}"))}{DescribeConflicts(action)}";
    }

    static string DescribeConflicts(RefusedAction action)
    {
        return action.ConflictsWith.Count == 0 ? string.Empty : $" (conflicts with line {string.Join(", ", action.ConflictsWith)})";
    }

    string DescribeRiktigPyCommit() => RiktigPyCommit is null ? "commit unknown" : RiktigPyCommitUrl;

    string MarkdownRiktigPyCommit() => RiktigPyCommit is null ? "commit unknown" : $"[`{RiktigPyCommit[..Math.Min(7, RiktigPyCommit.Length)]}`]({RiktigPyCommitUrl})";
}
