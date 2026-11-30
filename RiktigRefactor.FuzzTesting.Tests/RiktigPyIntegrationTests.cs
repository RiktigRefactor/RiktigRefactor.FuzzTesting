using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Tests;

/// <summary>Runs the real riktig-py from a sibling clone of RiktigRefactor.Python, and skips when there is none.</summary>
public class RiktigPyIntegrationTests : IDisposable
{
    static readonly PythonSourceFile[] Files =
    [
        new("shapes.py", """
            def shout(word):
                return word.upper()


            def greet(greeting, name):
                return greeting + name


            def welcome(name):
                unused = 0
                mark = "!"
                return greet("Hello ", name) + mark


            def sign(number):
                if number < 0:
                    result = "-"
                else:
                    result = "+"
                return result


            def count_up():
                total = 0
                for step in range(3):
                    total += step
                return total


            def twice(number):
                def double(value):
                    return value * 2

                return double(number)


            def widen(self):
                return self.width + 1


            class Box:
                def __init__(self):
                    self.width = 1

                def wider(self):
                    return widen(self)


            def area(width, height):
                product = width * height
                return product


            def perimeter(width, height):
                doubled_width = 2 * width
                doubled_height = 2 * height
                return doubled_width + doubled_height


            class Rectangle:
                def __init__(self, width, height):
                    self.width = width
                    self.height = height

                def describe(self):
                    label = f"{self.width}x{self.height}"
                    total = area(self.width, self.height)
                    return label + " has area " + str(total)
            """),
        new("main.py", """
            from shapes import Box, Rectangle, area, count_up, perimeter, shout, sign, twice, welcome


            def check():
                rectangle = Rectangle(2, 3)
                assert rectangle.describe() == "2x3 has area 6"
                assert area(4, 5) == 20
                assert perimeter(4, 5) == 18
                assert shout("a") == "A"
                assert welcome("Ana") == "Hello Ana!"
                assert sign(-1) == "-"
                assert count_up() == 3
                assert twice(4) == 8
                assert Box().wider() == 2


            check()
            """),
    ];

    readonly TemporaryDirectory _workspace = new();

    public RiktigPyIntegrationTests()
    {
        foreach (var file in Files)
        {
            File.WriteAllText(Path.Combine(this._workspace.Path, file.Path), file.Text);
        }
    }

    [Fact]
    public async Task SelectsABatchThatRiktigPyAppliesAndThatKeepsTheProgramWorking()
    {
        var riktigPyPath = RepositoryPaths.SiblingRiktigPy;
        if (riktigPyPath is null)
        {
            Assert.Skip("riktig-py is not built in a sibling RiktigRefactor.Python clone.");
        }

        var riktigPy = new RiktigPyProcess(riktigPyPath);
        var log = new StringWriter();
        var cancellationToken = TestContext.Current.CancellationToken;

        var sites = await new RefactoringSiteFinder("python").FindAsync(this._workspace.Path, Files, cancellationToken);

        var batch = await new ActionSelector(riktigPy, log).SelectAsync(this._workspace.Path, Files, sites, seed: 1, count: 36, maxCandidates: 400, TimeSpan.FromSeconds(60), TimeSpan.FromMinutes(10), cancellationToken);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        Assert.NotEmpty(batch);
        Assert.Contains(batch, action => action.Refactoring == "rename");
        string[] refactoringsThisProjectSuits =
        [
            "convert-to-instance-method", "extract-constant", "extract-iife", "extract-variable", "inline-function", "inline-variable",
            "move-to-module-level", "remove-dead-assignment", "replace-parameter-with-value", "return-from-each-branch", "unroll-loop",
        ];
        foreach (var refactoring in refactoringsThisProjectSuits)
        {
            var site = sites.Concat(new CandidateGenerator(Files, seed: 1).Candidates().Take(100)).Where(candidate => candidate.Refactoring == refactoring);
            Assert.True(await IsAnyAccepted(riktigPy, site, cancellationToken), $"riktig-py accepts no {refactoring}.");
        }

        var applied = await riktigPy.RunBatchAsync(this._workspace.Path, batch, apply: true, cancellationToken);
        Assert.Equal("success", applied.Status);
        Assert.Contains(Files, file => file.Text != File.ReadAllText(Path.Combine(this._workspace.Path, file.Path)));
        await AssertTheProgramStillWorks(cancellationToken);
    }

    async Task<bool> IsAnyAccepted(RiktigPyProcess riktigPy, IEnumerable<RefactoringAction> candidates, CancellationToken cancellationToken)
    {
        foreach (var candidate in candidates)
        {
            var filled = new CandidateGenerator([], seed: 1, [candidate]).Candidates().Single();
            if (await riktigPy.TryAsync(this._workspace.Path, filled, TimeSpan.FromSeconds(60), cancellationToken) == SingleRefactoringOutcome.Accepted)
            {
                return true;
            }
        }

        return false;
    }

    public void Dispose()
    {
        this._workspace.Dispose();
        GC.SuppressFinalize(this);
    }

    async Task AssertTheProgramStillWorks(CancellationToken cancellationToken)
    {
        if (RepositoryPaths.SiblingPython is not { } python)
        {
            return;
        }

        var run = await ProcessRunner.RunAsync(python, ["main.py"], this._workspace.Path, cancellationToken: cancellationToken);
        Assert.True(run.ExitCode == 0, run.StandardError);
    }
}
