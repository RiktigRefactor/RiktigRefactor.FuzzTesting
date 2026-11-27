using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;

namespace RiktigRefactor.FuzzTesting.Tests;

public class PythonSourceScannerTests
{
    [Fact]
    public void FindsNamesWithTheirPositions()
    {
        var scanned = PythonSourceScanner.Scan("total = price * count\n");

        Assert.Equal(
            [new PythonIdentifier("total", new Position(1, 1)), new PythonIdentifier("price", new Position(1, 9)), new PythonIdentifier("count", new Position(1, 17))],
            scanned.Identifiers);
    }

    [Fact]
    public void SkipsKeywords()
    {
        Assert.Equal(["x", "y"], Names("if x is not None and True:\n    return y\n"));
    }

    [Fact]
    public void SkipsSoftKeywordsOnlyAtTheStartOfAStatement()
    {
        Assert.Equal(["command", "y", "match", "type"], Names("match command:\n    case _:\n        y = match, type\n").Where(name => name != "_"));
    }

    [Fact]
    public void SkipsCommentsAndStrings()
    {
        var source = """
            a = "b 'c'"  # d
            e = 'f \' g'
            h = r"i\" j"
            k = b'l'
            """;

        Assert.Equal(["a", "e", "h", "k"], Names(source));
    }

    [Fact]
    public void SkipsTripleQuotedStringsAcrossLines()
    {
        var source = "a = '''b\nc ' d\n'''\ne = \"\"\"f\"\"\"\n";

        Assert.Equal(["a", "e"], Names(source));
        Assert.Equal(new Position(4, 1), PythonSourceScanner.Scan(source).Identifiers[1].Start);
    }

    [Fact]
    public void SkipsFormatStringsWithNestedQuotes()
    {
        var source = "a = f\"{b[\"c\"]} {{d}}\" + e\nf = F'{g}'\n";

        Assert.Equal(["a", "e", "f"], Names(source));
    }

    [Fact]
    public void CountsColumnsInUnicodeScalarValues()
    {
        var scanned = PythonSourceScanner.Scan("s = '\U0001F600'; ö = s\n");

        Assert.Equal(new PythonIdentifier("ö", new Position(1, 10)), scanned.Identifiers[1]);
    }

    [Fact]
    public void HandlesWindowsLineEndings()
    {
        var scanned = PythonSourceScanner.Scan("a = 1\r\nb = 2\r\n");

        Assert.Equal(new Position(2, 1), scanned.Identifiers[1].Start);
        Assert.Equal(2, scanned.Statements.Count);
        Assert.Equal(new Position(1, 6), scanned.Statements[0].End);
    }

    [Fact]
    public void FindsLogicalLinesWithTheirIndentation()
    {
        var source = """
            def f(a,
                  b):  # comment

                total = a + \
                    b
                return total
            """;

        var statements = PythonSourceScanner.Scan(source).Statements;

        Assert.Equal(
            [
                new PythonStatement(0, new Position(1, 1), new Position(2, 10), "def"),
                new PythonStatement(4, new Position(4, 5), new Position(5, 10), "total"),
                new PythonStatement(4, new Position(6, 5), new Position(6, 17), "return"),
            ],
            statements);
    }

    [Fact]
    public void AStatementThatStartsWithAStringIncludesTheWholeString()
    {
        var statements = PythonSourceScanner.Scan("def f():\n    \"\"\"Doc\n    string.\"\"\"\n").Statements;

        Assert.Equal(new PythonStatement(4, new Position(2, 5), new Position(3, 15), "\""), statements[1]);
    }

    static IEnumerable<string> Names(string source) => PythonSourceScanner.Scan(source).Identifiers.Select(identifier => identifier.Name);
}
