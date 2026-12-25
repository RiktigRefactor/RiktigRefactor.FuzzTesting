using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Local;

namespace RiktigRefactor.FuzzTesting.Tests;

public class CommandLineToolTests
{
    [Fact]
    public async Task LeavesOutAChangeThatCodeOutsideTheWorkspaceCouldSee()
    {
        using var checkout = new TemporaryDirectory();
        var script = Path.Combine(checkout.Path, "tool.js");
        await File.WriteAllTextAsync(
            script,
            """
            if (process.argv.includes("--apply")) require("fs").writeFileSync("applied", "");
            console.log('{ "status": "success", "warnings": [ { "code": "visible-outside-workspace" } ] }');
            """,
            TestContext.Current.CancellationToken);
        var tool = new CommandLineTool("tool", "node", [script], "src", TimeSpan.FromMinutes(1), skippedWarnings: ["visible-outside-workspace"]);
        var start = new Position(1, 1);

        var attempt = await tool.ApplyAsync(checkout.Path, new RefactoringAction("rename", new Location("A.java", start, start), []), TestContext.Current.CancellationToken);

        Assert.Equal(ToolOutcome.Refused, attempt.Outcome);
        Assert.False(File.Exists(Path.Combine(checkout.Path, "applied")));
    }

    [Fact]
    public void ReadsTheFlagsThatAHelpOfOneRefactoringLists()
    {
        var flags = CommandLineTool.FlagsIn("Options:\n  --from <from>\n  --experimental\n", "extract-method");

        Assert.Equal(["--experimental", "--from"], flags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ReadsTheListOfAHelpThatAlsoNamesTheRefactoringInItsUsageLine()
    {
        const string Help = """
            Usage:
              riktig-cs extract-iife [options]

            Options:
              --from <from>
              --experimental
            """;

        var flags = CommandLineTool.FlagsIn(Help, "extract-iife");

        Assert.Equal(["--experimental", "--from"], flags.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ReadsTheFlagsFromTheRefactoringsLineInTheUsageOfTheWholeTool()
    {
        const string Usage = """
            Unknown option '--help'
              riktig-ts rename --workspace W --new-name count
              riktig-ts extract-iife --range 12:19-12:30 [--apply]
            --keep-selection-pattern checks the location.
            """;

        var flags = CommandLineTool.FlagsIn(Usage, "extract-iife");

        Assert.Equal(["--apply", "--range"], flags.Order(StringComparer.Ordinal));
    }
}
