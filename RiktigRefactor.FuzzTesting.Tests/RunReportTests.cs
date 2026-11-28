using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;
using RiktigRefactor.FuzzTesting.Running;

namespace RiktigRefactor.FuzzTesting.Tests;

public class RunReportTests
{
    const string BaseCommit = "be3ebb631e90d9889d38cdc81b43659c38101eb0";
    const string RiktigPyCommit = "1c141ad0123456789abcdef0123456789abcdef0";
    const string EntryPath = "corpus/python/example__project.json";

    static readonly RefactoringAction Rename = new("rename", new Location("pkg/shapes.py", new Position(2, 5), new Position(2, 5)), new JsonObject { ["newName"] = "area_value" });

    static readonly CorpusEntry Entry = new("example/project", BaseCommit, "RiktigRefactor-Corpus/project", BaseCommit, "riktig-fuzz.yml", 1, [Rename, Rename]);

    static readonly WorkflowRun BaselineRun = new("https://github.com/RiktigRefactor-Corpus/project/actions/runs/1", "success");

    static readonly WorkflowRun RefactoredRun = new("https://github.com/RiktigRefactor-Corpus/project/actions/runs/2", "failure");

    [Theory]
    [InlineData(RunVerdict.Pass, 0, "Pass")]
    [InlineData(RunVerdict.Stale, 3, "Stale")]
    [InlineData(RunVerdict.NewlyRefused, 1, "Fail: newly refused")]
    [InlineData(RunVerdict.ToolError, 1, "Fail: tool error")]
    [InlineData(RunVerdict.RefactoredWorkflowFailed, 1, "Fail: CI")]
    [InlineData(RunVerdict.Error, 2, "Error: the run could not finish")]
    public void EachVerdictHasAHeadlineAndAnExitCode(RunVerdict verdict, int exitCode, string headline)
    {
        var report = new RunReport(EntryPath, Entry, RiktigPyCommit, new RunOutcome(verdict, "message"));

        Assert.Equal(exitCode, report.ExitCode);
        Assert.Equal(headline, report.Headline);
    }

    [Fact]
    public void TheTextLinksToBothRunsAndTheRiktigPyCommit()
    {
        var outcome = new RunOutcome(RunVerdict.RefactoredWorkflowFailed, "A refactoring broke the project.") { BaselineRun = BaselineRun, RefactoredRun = RefactoredRun };

        Assert.Equal(
            """
            example/project: Fail: CI
            A refactoring broke the project.
            Baseline run: success https://github.com/RiktigRefactor-Corpus/project/actions/runs/1
            Refactored run: failure https://github.com/RiktigRefactor-Corpus/project/actions/runs/2
            riktig-py: https://github.com/RiktigRefactor/RiktigRefactor.Python/commit/1c141ad0123456789abcdef0123456789abcdef0

            """,
            new RunReport(EntryPath, Entry, RiktigPyCommit, outcome).ToText());
    }

    [Fact]
    public void TheSummaryLinksToBothRunsAndTheRiktigPyCommit()
    {
        var outcome = new RunOutcome(RunVerdict.RefactoredWorkflowFailed, "A refactoring broke the project.") { BaselineRun = BaselineRun, RefactoredRun = RefactoredRun };

        Assert.Equal(
            """
            ### example/project: Fail: CI

            A refactoring broke the project.

            | Entry | Fork | Baseline CI | Refactored CI | riktig-py |
            |---|---|---|---|---|
            | `corpus/python/example__project.json` | [RiktigRefactor-Corpus/project](https://github.com/RiktigRefactor-Corpus/project) at [`be3ebb6`](https://github.com/RiktigRefactor-Corpus/project/commit/be3ebb631e90d9889d38cdc81b43659c38101eb0) | [success](https://github.com/RiktigRefactor-Corpus/project/actions/runs/1) | [failure](https://github.com/RiktigRefactor-Corpus/project/actions/runs/2) | [`1c141ad`](https://github.com/RiktigRefactor/RiktigRefactor.Python/commit/1c141ad0123456789abcdef0123456789abcdef0) |

            """,
            new RunReport(EntryPath, Entry, RiktigPyCommit, outcome).ToMarkdown());
    }

    [Fact]
    public void TheSummaryListsTheRefusedActionsWithTheirReasons()
    {
        var refused = new RefusedAction(2, Rename, [new RefusalReason("batch-edits-overlap", "The edits overlap.")], [1]);
        var outcome = new RunOutcome(RunVerdict.NewlyRefused, "riktig-py refuses 1 of the batch's 2 actions.") { BaselineRun = BaselineRun, RefusedActions = [refused] };

        var markdown = new RunReport(EntryPath, Entry, RiktigPyCommit, outcome).ToMarkdown();

        Assert.Contains("| not run |", markdown, StringComparison.Ordinal);
        Assert.EndsWith(
            """
            Refused actions:

            - line 2, `rename pkg/shapes.py 2:5-2:5`: `batch-edits-overlap` The edits overlap. (conflicts with line 1)


            """,
            markdown,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheTextListsTheRefusedActionsWithTheirReasons()
    {
        var refused = new RefusedAction(2, Rename, [new RefusalReason("batch-edits-overlap", "The edits overlap.")], [1]);
        var outcome = new RunOutcome(RunVerdict.NewlyRefused, "riktig-py refuses 1 of the batch's 2 actions.") { BaselineRun = BaselineRun, RefusedActions = [refused] };

        var text = new RunReport(EntryPath, Entry, RiktigPyCommit, outcome).ToText();

        Assert.Contains("Refactored run: not run\n", text, StringComparison.Ordinal);
        Assert.EndsWith("Refused: line 2 (rename pkg/shapes.py 2:5-2:5): batch-edits-overlap: The edits overlap. (conflicts with line 1)\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SaysWhenTheRiktigPyCommitIsUnknown()
    {
        var report = new RunReport(EntryPath, Entry, RiktigPyCommit: null, new RunOutcome(RunVerdict.Pass, "Passes."));

        Assert.Contains("riktig-py: commit unknown\n", report.ToText(), StringComparison.Ordinal);
        Assert.Contains("| commit unknown |", report.ToMarkdown(), StringComparison.Ordinal);
    }
}
