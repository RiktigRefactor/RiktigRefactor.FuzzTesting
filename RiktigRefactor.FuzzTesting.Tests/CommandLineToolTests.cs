using RiktigRefactor.FuzzTesting.Local;

namespace RiktigRefactor.FuzzTesting.Tests;

public class CommandLineToolTests
{
    [Fact]
    public void ReadsTheFlagsThatAHelpOfOneRefactoringLists()
    {
        var flags = CommandLineTool.FlagsIn("Options:\n  --from <from>\n  --experimental\n", "extract-method");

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
