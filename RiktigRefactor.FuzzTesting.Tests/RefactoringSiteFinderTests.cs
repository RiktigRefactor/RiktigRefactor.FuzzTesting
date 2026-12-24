using RiktigRefactor.FuzzTesting.Curation;

namespace RiktigRefactor.FuzzTesting.Tests;

public class RefactoringSiteFinderTests
{
    [Fact]
    public async Task ReordersOnlyNeighborsThatCanChangePlaces()
    {
        var orders = await FindOrdersAsync("def area(a, b, /, c, d=1, e=2, *rest, g, h=3, **others): pass");

        Assert.Equal(["b a c d e rest g h others", "a b c e d rest g h others", "a b c d e rest h g others"], orders.Select(site => site.Order));
    }

    [Fact]
    public async Task PutsTheCursorOnTheNameAndNotInTheKeyword()
    {
        var orders = await FindOrdersAsync("async def f(a, b): pass");

        Assert.Equal([11], orders.Select(site => site.Column));
    }

    static async Task<List<(int Column, string Order)>> FindOrdersAsync(string code)
    {
        using var workspace = new TemporaryDirectory();
        var file = new PythonSourceFile("main.py", code);
        await File.WriteAllTextAsync(Path.Combine(workspace.Path, file.Path), file.Text, TestContext.Current.CancellationToken);

        var sites = await new RefactoringSiteFinder("python").FindAsync(workspace.Path, [file], TestContext.Current.CancellationToken);

        return [.. sites.Where(site => site.Refactoring == "reorder-parameters").Select(site => (site.Location.Start.Column, string.Join(' ', site.Options["parameters"]!.AsArray())))];
    }
}
