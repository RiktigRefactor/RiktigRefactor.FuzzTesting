using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Local;

namespace RiktigRefactor.FuzzTesting.Tests;

public class RoundTripInverseTests
{
    static readonly RefactoringAction MakeTotalStatic = new("make-method-static", new Location("Order.cs", new Position(1, 19), new Position(1, 19)), []);

    [Fact]
    public void ConvertsBackWithTheNewParameterAsReceiver()
    {
        var inverse = RoundTripInverse.Of(MakeTotalStatic, "class Order { int Total() => price; }", "class Order { static int Total(Order order) => order.price; }");

        Assert.Equal("convert-to-instance-method Order.cs 1:26-1:26", inverse!.Describe());
        Assert.Equal("order", (string?)inverse.Options["receiver"]);
    }

    [Theory]
    [InlineData("ref")]
    [InlineData("in")]
    public void LeavesOutAStructReceiverThatIsPassedByReference(string modifier)
    {
        var inverse = RoundTripInverse.Of(MakeTotalStatic, "class Order { int Total() => price; }", $"class Order {{ static int Total({modifier} Order order) => order.price; }}");

        Assert.Null(inverse);
    }
}
