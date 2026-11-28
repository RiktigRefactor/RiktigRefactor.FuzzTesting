using RiktigRefactor.FuzzTesting.Curation;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Tests;

/// <summary>Runs the real riktig-py from a sibling clone of RiktigRefactor.Python, and skips when there is none.</summary>
public class RiktigPyIntegrationTests : IDisposable
{
    static readonly PythonSourceFile[] Files =
    [
        new("shapes.py", """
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
            from shapes import Rectangle, area, perimeter


            def check():
                rectangle = Rectangle(2, 3)
                assert rectangle.describe() == "2x3 has area 6"
                assert area(4, 5) == 20
                assert perimeter(4, 5) == 18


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

        var batch = await new ActionSelector(riktigPy, log).SelectAsync(this._workspace.Path, Files, seed: 1, count: 6, maxCandidates: 150, TimeSpan.FromSeconds(60), TimeSpan.FromMinutes(10), cancellationToken);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        Assert.NotEmpty(batch);
        Assert.Contains(batch, action => action.Refactoring == "rename");
        Assert.Contains(batch, action => action.Refactoring == "extract-iife");
        var applied = await riktigPy.RunBatchAsync(this._workspace.Path, batch, apply: true, cancellationToken);
        Assert.Equal("success", applied.Status);
        Assert.Contains(Files, file => file.Text != File.ReadAllText(Path.Combine(this._workspace.Path, file.Path)));
        await AssertTheProgramStillWorks(cancellationToken);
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
