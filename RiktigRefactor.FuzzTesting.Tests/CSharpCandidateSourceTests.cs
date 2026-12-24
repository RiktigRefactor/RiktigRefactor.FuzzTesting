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

    static string Text(RefactoringAction action) => action.Describe() + action.Options.ToJsonString();

    static IEnumerable<RefactoringAction> Sites(string refactoring) => CSharpCandidateSource.Find([("Order.cs", Order)], seed: 1).Where(site => site.Refactoring == refactoring);
}
