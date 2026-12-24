using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;
using RiktigRefactor.FuzzTesting.Local;

namespace RiktigRefactor.FuzzTesting.Tests;

/// <summary>Runs the scripts that find places in TypeScript and Java, with the <c>node</c> and <c>java</c> on the path.</summary>
public class ScriptCandidateSourceTests : IDisposable
{
    readonly TemporaryDirectory _checkout = new();

    [Fact]
    public async Task PutsATypeScriptCursorOnTheMethodsName()
    {
        await WriteAsync("tsconfig.json", """{ "include": ["src"] }""");
        await WriteAsync("src/order.ts", "class Order {\n    total(quantity: number) { return quantity; }\n}\n");

        var sites = await TypeScriptSitesAsync();

        Assert.Equal(new Position(2, 5), Assert.Single(sites, site => site.Refactoring == "make-method-static").Location.Start);
    }

    [Fact]
    public async Task LeavesOutTypeScriptFilesThatTheTsconfigDoesNotInclude()
    {
        await WriteAsync("tsconfig.json", """{ "include": ["src"] }""");
        await WriteAsync("src/order.ts", "const total = 1;\n");
        await WriteAsync("test/order.ts", "const sum = 2;\n");

        var sites = await TypeScriptSitesAsync();

        Assert.Equal(["src/order.ts"], sites.Select(site => site.Location.File).Distinct());
    }

    [Fact]
    public async Task GivesAJavaFileRelativeToTheWorkspaceAndCountsColumnsInCharacters()
    {
        await WriteAsync("main/shop/Order.java", "package shop;\n\nclass Order {\n    String a = \"\U0001F600\"; int total() { return 1; }\n}\n");

        var sites = await JavaSitesAsync("main");

        var site = Assert.Single(sites, site => site.Refactoring == "make-method-static");
        Assert.Equal("shop/Order.java 4:25-4:25", site.Location.File + " " + site.Describe().Split(' ')[^1]);
    }

    [Fact]
    public async Task TheSameSeedGivesTheSameJavaCandidates()
    {
        await WriteAsync("Order.java", "class Order {\n    static int sum(int a, int b) {\n        int c = a + b;\n        return c;\n    }\n}\n");

        var first = await JavaSitesAsync(".");
        var second = await JavaSitesAsync(".");

        Assert.Equal(first.Select(Text), second.Select(Text));
    }

    public void Dispose()
    {
        this._checkout.Dispose();
        GC.SuppressFinalize(this);
    }

    static string Text(RefactoringAction action) => action.Describe() + action.Options.ToJsonString();

    /// <summary>TypeScript is loaded from this repository's <c>node_modules</c>, as if a tool there ran the script.</summary>
    Task<IReadOnlyList<RefactoringAction>> TypeScriptSitesAsync() => SitesAsync(new ScriptCandidateSource("node", "find_typescript_sites.js", ".", ["*.ts"], ["tsconfig.json", Path.Combine(RepositoryPaths.Root, "package.json")]));

    Task<IReadOnlyList<RefactoringAction>> JavaSitesAsync(string workspace) => SitesAsync(new ScriptCandidateSource("java", "FindJavaSites.java", workspace, ["*.java"], []));

    async Task<IReadOnlyList<RefactoringAction>> SitesAsync(ScriptCandidateSource source)
    {
        await ProcessRunner.RunCheckedAsync("git", ["init", "--quiet"], this._checkout.Path, cancellationToken: TestContext.Current.CancellationToken);
        await ProcessRunner.RunCheckedAsync("git", ["add", "--all"], this._checkout.Path, cancellationToken: TestContext.Current.CancellationToken);
        return await source.FindAsync(this._checkout.Path, seed: 1, TestContext.Current.CancellationToken);
    }

    async Task WriteAsync(string path, string text)
    {
        var file = Path.Combine(this._checkout.Path, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, text, TestContext.Current.CancellationToken);
    }
}
