using RiktigRefactor.FuzzTesting.Curation;

namespace RiktigRefactor.FuzzTesting.Tests;

public class RefactoringSiteFinderTests
{
    [Fact]
    public async Task PutsTheCursorOnANameThatIsNotSpelledAsAstHasItOrIsOnTheNextLine()
    {
        using var workspace = new TemporaryDirectory();
        var file = new PythonSourceFile("main.py", """
            def ﬁ(): pass
            @cache
            async def \
                later(): pass
            """);
        await File.WriteAllTextAsync(Path.Combine(workspace.Path, file.Path), file.Text, TestContext.Current.CancellationToken);

        var sites = await new RefactoringSiteFinder("python").FindAsync(workspace.Path, [file], TestContext.Current.CancellationToken);

        var places = sites.Where(site => site.Refactoring == "add-type-annotation").Select(site => $"{site.Location.Start.Line}:{site.Location.Start.Column}");
        Assert.Equal(["1:5", "4:5"], places);
    }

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

    [Fact]
    public async Task TakesAVariableWhoseNameStartsWithElifForAStatement()
    {
        using var workspace = new TemporaryDirectory();
        var file = new PythonSourceFile("main.py", "if a:\n    b = 1\nelse:\n    elif_map = 1\nc = 2\n");
        await File.WriteAllTextAsync(Path.Combine(workspace.Path, file.Path), file.Text, TestContext.Current.CancellationToken);

        var sites = await new RefactoringSiteFinder("python").FindAsync(workspace.Path, [file], TestContext.Current.CancellationToken);

        Assert.Contains(sites, site => site.Refactoring == "move-statement-into-branches");
    }

    [Fact]
    public async Task MarksMethodsThatMayOverrideAndTheirClasses()
    {
        using var workspace = new TemporaryDirectory();
        var file = new PythonSourceFile("main.py", """
            class Price:
                def __repr__(self): pass
                def total(self): pass

            class Rounded(Price):
                def __init__(self): pass
                def total(self): pass
                @override
                def tax(self): pass
            """);
        await File.WriteAllTextAsync(Path.Combine(workspace.Path, file.Path), file.Text, TestContext.Current.CancellationToken);

        var sites = await new RefactoringSiteFinder("python").FindAsync(workspace.Path, [file], TestContext.Current.CancellationToken);

        var places = sites.Where(site => site.Refactoring == "add-override-marker").Select(site => $"{site.Location.Start.Line}:{site.Location.Start.Column}");
        Assert.Equal(["2:9", "1:7", "7:9", "5:7"], places);
    }

    [Fact]
    public async Task ChangesOnlyTheTypesThatAreThere()
    {
        using var workspace = new TemporaryDirectory();
        var file = new PythonSourceFile("main.py", "def f(a, b: int) -> int:\n    c: int = 1\n    d = 2\n");
        await File.WriteAllTextAsync(Path.Combine(workspace.Path, file.Path), file.Text, TestContext.Current.CancellationToken);

        var sites = await new RefactoringSiteFinder("python").FindAsync(workspace.Path, [file], TestContext.Current.CancellationToken);

        var places = sites.Where(site => site.Refactoring == "change-type-annotation").Select(site => (site.Location.Start.Line, site.Location.Start.Column));
        Assert.Equal([(1, 5), (1, 10), (2, 5)], places.Order());
    }

    [Fact]
    public async Task SelectsEachWholeCommentToRemove()
    {
        using var workspace = new TemporaryDirectory();
        var file = new PythonSourceFile("main.py", """
            # get the rows
            # and sort them
            rows = 1  # the rows
            done = 2  # whether they are
            # noqa
            # done
            """);
        await File.WriteAllTextAsync(Path.Combine(workspace.Path, file.Path), file.Text, TestContext.Current.CancellationToken);

        var sites = await new RefactoringSiteFinder("python").FindAsync(workspace.Path, [file], TestContext.Current.CancellationToken);

        var comments = sites.Where(site => site.Refactoring == "remove-comment").Select(site => $"{site.Location.Start.Line}:{site.Location.Start.Column}-{site.Location.End.Line}:{site.Location.End.Column}");
        Assert.Equal(["1:1-2:16", "3:11-3:21", "4:11-4:29", "5:1-5:7", "6:1-6:7"], comments);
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
