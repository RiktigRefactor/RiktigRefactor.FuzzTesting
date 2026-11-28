using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Tests;

public class RiktigPyProcessTests
{
    [Fact]
    public void BuildsARenameCommand()
    {
        var rename = new RefactoringAction("rename", new Location("src/order.py", new Position(12, 5), new Position(12, 5)), new JsonObject { ["newName"] = "count" });

        Assert.Equal(
            ["rename", "--workspace", "ws", "--file", "src/order.py", "--at", "12:5", "--new-name", "count", "--json"],
            RiktigPyProcess.SingleCommandArguments("ws", rename));
    }

    [Fact]
    public void BuildsAnExtractIifeCommand()
    {
        var extraction = new RefactoringAction("extract-iife", new Location("src/order.py", new Position(12, 5), new Position(14, 20)), []);

        Assert.Equal(
            ["extract-iife", "--workspace", "ws", "--file", "src/order.py", "--range", "12:5-14:20", "--json"],
            RiktigPyProcess.SingleCommandArguments("ws", extraction));
    }

    [Fact]
    public void ParsesABatchResult()
    {
        var json = """
            {
              "status": "refused",
              "workspaceRoot": "/home/ana/shop",
              "edits": [],
              "results": [
                { "line": 1, "refactoring": "rename", "status": "success", "edits": [] },
                { "line": 2, "refactoring": "rename", "status": "refused", "reasons": [ { "code": "batch-semantic-conflict", "message": "It changes what line 1 means." } ], "conflictsWith": [1] }
              ]
            }
            """;

        var result = RiktigPyProcess.ParseBatchResult(json);

        Assert.Equal("refused", result.Status);
        Assert.Equal(new BatchActionResult(1, "success", [], []), result.Results[0] with { Reasons = [], ConflictsWith = [] });
        Assert.Equal([new RefusalReason("batch-semantic-conflict", "It changes what line 1 means.")], result.Results[1].Reasons);
        Assert.Equal([1], result.Results[1].ConflictsWith);
    }

    [Fact]
    public void BatchOutputThatIsNotJsonIsARiktigPyError()
    {
        var error = Assert.Throws<RiktigPyException>(() => RiktigPyProcess.ParseBatchResult("Traceback (most recent call last):"));

        Assert.Contains("Traceback", error.Message, StringComparison.Ordinal);
    }
}
