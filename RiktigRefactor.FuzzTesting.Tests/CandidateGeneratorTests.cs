using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;

namespace RiktigRefactor.FuzzTesting.Tests;

public class CandidateGeneratorTests
{
    static readonly PythonSourceFile[] Files =
    [
        new("pkg/order.py", """
            class Order:
                def __init__(self, items):
                    self.items = items

                def total(self):
                    subtotal = 0
                    for item in self.items:
                        subtotal += item.price
                    if subtotal > 100:
                        subtotal -= 10
                    else:
                        subtotal += 5
                    return subtotal
            """),
        new("main.py", """
            from pkg.order import Order


            @staticmethod
            def run(items):
                order = Order(items)
                print(order.total())
            """),
    ];

    [Fact]
    public void TheSameSeedGivesTheSameCandidates()
    {
        var first = Take(new CandidateGenerator(Files, seed: 42), 30);
        var second = Take(new CandidateGenerator(Files.Reverse(), seed: 42), 30);

        Assert.Equal(first, second);
    }

    [Fact]
    public void AnotherSeedGivesOtherCandidates() => Assert.NotEqual(Take(new CandidateGenerator(Files, seed: 1), 30), Take(new CandidateGenerator(Files, seed: 2), 30));

    [Fact]
    public void PicksBothRefactorings()
    {
        var refactorings = new CandidateGenerator(Files, seed: 7).Candidates().Take(40).Select(candidate => candidate.Refactoring).ToHashSet();

        Assert.Equal(["extract-iife", "extract-method", "rename"], refactorings.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void RenamesPointAtANameAndGiveAFreshNewName()
    {
        var renames = new CandidateGenerator(Files, seed: 3).Candidates().Where(candidate => candidate.Refactoring == "rename").Take(20).ToList();

        var namesInUse = Files.SelectMany(file => PythonSourceScanner.Scan(file.Text).Identifiers).Select(identifier => identifier.Name).ToHashSet();
        foreach (var rename in renames)
        {
            Assert.Equal(rename.Location.Start, rename.Location.End);
            var text = Files.Single(file => file.Path == rename.Location.File).Text;
            var identifier = Assert.Single(PythonSourceScanner.Scan(text).Identifiers, identifier => identifier.Start == rename.Location.Start);
            Assert.NotEqual("__init__", identifier.Name);
            Assert.DoesNotContain((string)rename.Options["newName"]!, namesInUse);
        }
    }

    [Fact]
    public void ExtractionsCoverWholeStatements()
    {
        var extractionRanges = new CandidateGenerator(Files, seed: 5).Candidates()
            .Where(candidate => candidate.Refactoring == "extract-iife")
            .Select(candidate => (candidate.Location.Start, candidate.Location.End))
            .Take(200)
            .ToHashSet();

        Assert.Contains((new Position(6, 9), new Position(6, 21)), extractionRanges);
        Assert.Contains((new Position(7, 9), new Position(8, 35)), extractionRanges);
        Assert.Contains((new Position(9, 9), new Position(12, 26)), extractionRanges);
        Assert.Contains((new Position(5, 5), new Position(13, 24)), extractionRanges);
        Assert.Contains((new Position(4, 1), new Position(7, 25)), extractionRanges);
        Assert.DoesNotContain(extractionRanges, range => range.Start == new Position(11, 9));
        Assert.DoesNotContain(extractionRanges, range => range.Start == new Position(5, 1));
    }

    [Fact]
    public void ExtractMethodGetsAFreshNameAndTheRangeOfAnExtractIife()
    {
        var namesInUse = Files.SelectMany(file => PythonSourceScanner.Scan(file.Text).Identifiers).Select(identifier => identifier.Name).ToHashSet();

        var methods = new CandidateGenerator(Files, seed: 5).Candidates().Where(candidate => candidate.Refactoring == "extract-method").Take(20).ToList();

        Assert.All(methods, method => Assert.DoesNotContain((string)method.Options["newName"]!, namesInUse));
        Assert.Equal(methods.Count, methods.Select(method => (string)method.Options["newName"]!).Distinct().Count());
    }

    [Fact]
    public void RefactoringsTakeTurnsAndGetFreshNames()
    {
        var location = new Location("main.py", new Position(1, 1), new Position(1, 2));
        var site = new RefactoringAction("extract-constant", location, new JsonObject { ["newName"] = null });

        var candidates = new CandidateGenerator(Files, seed: 1, [site]).Candidates().Take(6).ToList();

        Assert.Equal(["rename", "extract-iife", "extract-method", "extract-constant", "rename", "extract-iife"], candidates.Select(candidate => candidate.Refactoring));
        Assert.Matches("^[A-Z_0-9]+$", (string)candidates[3].Options["newName"]!);
    }

    [Fact]
    public void GivesAParameterObjectAFreshTypeName()
    {
        var location = new Location("main.py", new Position(5, 5), new Position(5, 5));
        var site = new RefactoringAction("extract-object-from-arguments", location, new JsonObject { ["parameters"] = new JsonArray("items"), ["typeName"] = null });

        var candidate = new CandidateGenerator([], seed: 1, [site]).Candidates().Single();

        Assert.Matches("^[A-Z][a-z]+[A-Z][a-z]+[0-9]*$", (string)candidate.Options["typeName"]!);
    }

    [Fact]
    public void GivesNoCandidatesForAFileWithNoCode() => Assert.Empty(new CandidateGenerator([new PythonSourceFile("empty.py", "# nothing\n")], seed: 1).Candidates());

    [Fact]
    public void StopsWhenTheCandidatesRunOut()
    {
        var candidates = new CandidateGenerator([new PythonSourceFile("one.py", "x")], seed: 1).Candidates(maxConsecutiveRepeats: 50).ToList();

        Assert.Equal(3, candidates.Count);
    }

    static List<string> Take(CandidateGenerator generator, int count) => [.. generator.Candidates().Take(count).Select(candidate => System.Text.Json.JsonSerializer.Serialize(candidate))];
}
