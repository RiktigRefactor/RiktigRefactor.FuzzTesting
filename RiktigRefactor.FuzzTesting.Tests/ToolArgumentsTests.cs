using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Local;

namespace RiktigRefactor.FuzzTesting.Tests;

public class ToolArgumentsTests
{
    [Fact]
    public void GivesACursorAsAtAndOptionsAsFlags()
    {
        var action = Action("convert-to-instance-method", new Position(3, 9), new Position(3, 9), new JsonObject { ["receiver"] = "order" });

        var arguments = ToolArguments.For("App.csproj", action, Flags("--at", "--receiver", "--experimental"));

        Assert.Equal("convert-to-instance-method --workspace App.csproj --file Order.cs --at 3:9 --receiver order --experimental --apply --json", string.Join(' ', arguments));
    }

    [Fact]
    public void GivesARangeAsFromAndTo()
    {
        var action = Action("extract-method", new Position(3, 9), new Position(4, 2), new JsonObject { ["newName"] = "Total" });

        var arguments = ToolArguments.For("App.csproj", action, Flags("--from", "--to", "--new-name"));

        Assert.Equal("extract-method --workspace App.csproj --file Order.cs --from 3:9 --to 4:2 --new-name Total --apply --json", string.Join(' ', arguments));
    }

    [Fact]
    public void GivesARangeAsOneRangeToAToolThatTakesThat()
    {
        var action = Action("extract-method", new Position(3, 9), new Position(4, 2), []);

        var arguments = ToolArguments.For("src", action, Flags("--range"));

        Assert.Contains("--range 3:9-4:2", string.Join(' ', arguments), StringComparison.Ordinal);
    }

    [Fact]
    public void CallsTheNameOptionNewNameForAToolThatRenamedIt()
    {
        var action = Action("extract-constant", new Position(1, 1), new Position(1, 3), new JsonObject { ["name"] = "Rate" });

        var arguments = ToolArguments.For("App.csproj", action, Flags("--from", "--new-name"));

        Assert.Contains("--new-name Rate", string.Join(' ', arguments), StringComparison.Ordinal);
    }

    [Fact]
    public void JoinsAListWithCommas()
    {
        var action = Action("reorder-parameters", new Position(1, 1), new Position(1, 1), new JsonObject { ["parameters"] = new JsonArray("b", "a") });

        var arguments = ToolArguments.For("App.csproj", action, Flags("--at"));

        Assert.Contains("--parameters b,a", string.Join(' ', arguments), StringComparison.Ordinal);
    }

    static HashSet<string> Flags(params string[] flags) => [.. flags];

    static RefactoringAction Action(string refactoring, Position start, Position end, JsonObject options) => new(refactoring, new Location("Order.cs", start, end), options);
}
