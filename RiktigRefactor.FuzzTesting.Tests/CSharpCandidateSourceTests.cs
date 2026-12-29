using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Local;

namespace RiktigRefactor.FuzzTesting.Tests;

public class CSharpCandidateSourceTests
{
    const string Order = """
        class Order
        {
            int Total(int quantity, int price)
            {
                var sum = quantity * price;
                return sum;
            }
        }
        """;

    const string Rates = """
        namespace Shop;

        class Rates
        {
            static int Basic = 1;
            static int Double() => Basic * 2;
        }

        static class Sums;
        """;

    const string Commented = """
        /// <summary>Totals.</summary>
        /// <remarks>Rounded.</remarks>
        class Totals
        {
            // get the rows
            // and sort them
            int rows; // the rows
            int sorted; // whether they are
            // NOSONAR
            // done
        }
        """;

    [Fact]
    public void SelectsEachWholeCommentToRemove()
    {
        var comments = CSharpCandidateSource.Find([("Totals.cs", Commented)], seed: 1).Where(site => site.Refactoring == "remove-comment");

        Assert.Equal(
            ["1:1-2:32", "5:5-6:21", "7:15-7:26", "8:17-8:36", "9:5-9:15", "10:5-10:12"],
            comments.Select(site => $"{site.Location.Start.Line}:{site.Location.Start.Column}-{site.Location.End.Line}:{site.Location.End.Column}"));
    }

    [Fact]
    public void ChangesADocumentationCommentToAnotherOne()
    {
        var change = CSharpCandidateSource.Find([("Totals.cs", Commented)], seed: 1).First(site => site.Refactoring == "change-comment");

        Assert.StartsWith("/// <summary>", (string)change.Options["newText"]!, StringComparison.Ordinal);
    }

    [Fact]
    public void FindsAPlaceToMakeAMethodStaticAtItsName()
    {
        var site = Assert.Single(Sites("make-method-static"));

        Assert.Equal(new Position(3, 9), site.Location.Start);
    }

    [Fact]
    public void SelectsWholeStatementsForExtractMethod()
    {
        var site = Sites("extract-method").First();

        Assert.Equal(new Position(5, 9), site.Location.Start);
    }

    [Fact]
    public void GivesALocalACamelCaseNewName()
    {
        var site = Sites("rename").Single(site => site.Location.Start == new Position(5, 13));

        Assert.True(char.IsLower(((string)site.Options["newName"]!)[0]));
    }

    [Fact]
    public void TheSameSeedGivesTheSameCandidates()
    {
        var first = CSharpCandidateSource.Find([("Order.cs", Order)], seed: 7);
        var second = CSharpCandidateSource.Find([("Order.cs", Order)], seed: 7);

        Assert.Equal(first.Select(Text), second.Select(Text));
    }

    [Fact]
    public void OffersToMoveStaticMethodsAndFields()
    {
        var moved = MoveSites().Select(site => site.Location.Start).Distinct();

        Assert.Equal([new Position(5, 16), new Position(6, 16)], moved);
    }

    [Fact]
    public void LetsAMoveWidenAccessibility() => Assert.All(MoveSites(), site => Assert.True((bool)site.Options["widenAccessibility"]!));

    [Fact]
    public void MovesAlsoToANewClassInTheSameNamespace()
    {
        var created = MoveSites().Where(site => site.Options.ContainsKey("createTarget")).Select(site => (string)site.Options["target"]!);

        Assert.All(created, target => Assert.Matches("^Shop\\.[A-Z]", target));
        Assert.NotEmpty(created);
    }

    [Fact]
    public void MovesIntoOtherTypesOfTheSameProjectOnly()
    {
        (string, string)[] files = [("App/Rates.cs", Rates), ("App/Totals.cs", "namespace Shop; class Totals; class Box<T>;"), ("Lib/Other.cs", "namespace Lib; static class Other;")];

        var targets = Enumerable.Range(1, 40)
            .SelectMany(seed => CSharpCandidateSource.Find(files, seed, path => path.Split('/')[0]))
            .Where(site => site.Refactoring == "move-static-member" && site.Location.File == "App/Rates.cs" && !site.Options.ContainsKey("createTarget"))
            .Select(site => (string)site.Options["target"]!)
            .Distinct()
            .Order(StringComparer.Ordinal);

        Assert.Equal(["Shop.Sums", "Shop.Totals"], targets);
    }

    [Fact]
    public void MovesAnExtensionMethodOnlyIntoAStaticClass()
    {
        (string, string)[] files = [("Twice.cs", "static class Numbers { static int Twice(this int number) => number * 2; } static class Sums; class Totals;")];

        var targets = Enumerable.Range(1, 40)
            .SelectMany(seed => CSharpCandidateSource.Find(files, seed))
            .Where(site => site.Refactoring == "move-static-member" && !site.Options.ContainsKey("createTarget"))
            .Select(site => (string)site.Options["target"]!)
            .Distinct();

        Assert.Equal(["Sums"], targets);
    }

    static IEnumerable<RefactoringAction> MoveSites() => Enumerable.Range(1, 8)
        .SelectMany(seed => CSharpCandidateSource.Find([("Rates.cs", Rates)], seed))
        .Where(site => site.Refactoring == "move-static-member");

    static string Text(RefactoringAction action) => action.Describe() + action.Options.ToJsonString();

    static IEnumerable<RefactoringAction> Sites(string refactoring) => CSharpCandidateSource.Find([("Order.cs", Order)], seed: 1).Where(site => site.Refactoring == refactoring);
}
