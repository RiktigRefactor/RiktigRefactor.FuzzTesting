using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Tests;

/// <summary>Runs the real riktig-py from a sibling clone of RiktigRefactor.Python, and skips when there is none.</summary>
public class RiktigPyIntegrationTests : IDisposable
{
    static readonly PythonSourceFile[] Files =
    [
        new("shapes.py", """
            import json
            import units


            # Words and greetings,
            # as loud as they get.
            def shout(word):
                return word.upper()  # the word, in capitals


            def greet(greeting, name):
                return greeting + name


            def welcome(name):
                unused = 0
                mark = "!"
                return greet("Hello ", name) + mark


            def sign(number):
                if number < 0:
                    result = "-"
                else:
                    result = "+"
                return result


            def count_up():
                total = 0
                for step in range(3):
                    total += step
                return total


            def twice(number):
                def double(value):
                    return value * 2

                return double(number)


            def widen(self):
                return self.width + 1


            class Box:
                def __init__(self):
                    self.width = 1

                def wider(self):
                    return widen(self)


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


            def clamp(number):
                if number > 10:
                    return 10
                else:
                    return number


            def countdown(start):
                yield "go"
                for step in range(start, 0, -1):
                    yield step


            def triple(number):
                return number * 3


            def thrice(number):
                return number * 3


            def nine():
                return thrice(3)


            def quote(price, quantity):
                return price * quantity


            def order_total():
                return quote(2, 3)


            def halve(number):
                return number / 2


            def half_area(width, height):
                return halve(area(width, height))


            def scaled(number):
                return number * units.SCALE


            def rounded(number: float) -> int:
                return round(number)


            class Shape:
                def kind(self):
                    return "shape"


            class Circle(Shape):
                def kind(self):
                    return "circle"


            class Settings:
                RATE = 2


            class Doubler:
                LIMIT = 5

                @staticmethod
                def double(number):
                    return number * 2

                def triple(self, number):
                    return Doubler.double(number) + number


            class Counter:
                def __init__(self):
                    self.count = 0

                def step(self):
                    return self.count + 1

                def advance(self):
                    return self.step()


            def sum_of_successors(first, second):
                successor = first + 1
                total = successor
                successor = second + 1
                return total + successor


            def unit_name():
                if 1 == 2:
                    name = "inch"
                elif 2 == 2:
                    name = "meter"
                else:
                    name = "mile"
                return name


            def is_digit(number):
                if number >= 0 and number < 10:
                    return True
                return False


            def is_teen(age):
                if age > 12:
                    if age < 20:
                        return True
                return False


            def log_parity(number, log):
                if number % 2 == 0:
                    parity = "even"
                    log.append(parity)
                else:
                    parity = "odd"
                    log.append(parity)
                return log


            def parity_name(number):
                if number % 2 == 0:
                    parity = "even"
                else:
                    parity = "odd"
                parity += " number"
                return parity


            def love_or_fifteen(points):
                name = "other"
                if points == 0:
                    name = "Love"
                if points == 1:
                    name = "Fifteen"
                return name


            def shipping(kind):
                if kind is None:
                    price = 5
                    if kind is None:
                        price += 1
                else:
                    if kind == "air":
                        price = 9
                    elif kind == "sea":
                        price = 7
                    else:
                        price = 8
                if kind is None:
                    pass
                return price


            def extremes(first, second):
                label = "highest"
                high = max(first, second)
                return label, high


            def highest(first, second):
                label, high = extremes(first, second)
                return high


            def doubled_count():
                return Doubler.double(Counter().advance()) + Doubler().triple(1)
            """),
        new("units.py", """
            SCALE = 1


            class Limits:
                MAXIMUM = 10
            """),
        new("main.py", """
            from shapes import (
                Box,
                Circle,
                Rectangle,
                area,
                clamp,
                count_up,
                doubled_count,
                countdown,
                half_area,
                highest,
                is_digit,
                is_teen,
                log_parity,
                love_or_fifteen,
                nine,
                order_total,
                parity_name,
                perimeter,
                rounded,
                scaled,
                shipping,
                shout,
                sign,
                sum_of_successors,
                twice,
                unit_name,
                welcome,
            )


            def check():
                rectangle = Rectangle(2, 3)
                assert rectangle.describe() == "2x3 has area 6"
                assert area(4, 5) == 20
                assert perimeter(4, 5) == 18
                assert shout("a") == "A"
                assert welcome("Ana") == "Hello Ana!"
                assert sign(-1) == "-"
                assert count_up() == 3
                assert twice(4) == 8
                assert Box().wider() == 2
                assert Circle().kind() == "circle"
                assert clamp(12) == 10 and clamp(3) == 3
                assert list(countdown(2)) == ["go", 2, 1]
                assert nine() == 9
                assert order_total() == 6
                assert half_area(2, 3) == 3
                assert scaled(4) == 4
                assert rounded(1.6) == 2
                assert doubled_count() == 5
                assert sum_of_successors(1, 2) == 5
                assert unit_name() == "meter"
                assert is_digit(3) and not is_digit(-1) and not is_digit(10)
                assert is_teen(15) and not is_teen(12) and not is_teen(20)
                assert log_parity(3, log_parity(2, [])) == ["even", "odd"]
                assert parity_name(1) == "odd number" and parity_name(2) == "even number"
                assert [love_or_fifteen(points) for points in (0, 1, 2)] == ["Love", "Fifteen", "other"]
                assert [shipping(kind) for kind in (None, "air", "sea", "parcel")] == [6, 9, 7, 8]
                assert highest(1, 2) == 2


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

        var sites = await new RefactoringSiteFinder("python").FindAsync(this._workspace.Path, Files, cancellationToken);

        var batch = await new ActionSelector(riktigPy, log).SelectAsync(this._workspace.Path, Files, sites, seed: 1, countPerRefactoring: 100, maxCandidates: 400, TimeSpan.FromSeconds(60), TimeSpan.FromMinutes(10), cancellationToken);
        TestContext.Current.TestOutputHelper?.WriteLine(log.ToString());

        Assert.NotEmpty(batch);
        Assert.Contains(batch, action => action.Refactoring == "rename");
        foreach (var refactoring in await FuzzedRefactoringsOfRiktigPy(cancellationToken))
        {
            var site = sites.Concat(new CandidateGenerator(Files, seed: 1).Candidates().Take(100)).Where(candidate => candidate.Refactoring == refactoring);
            Assert.True(await IsAnyAccepted(riktigPy, site, cancellationToken), $"riktig-py accepts no {refactoring}.");
        }

        var applied = await riktigPy.RunBatchAsync(this._workspace.Path, batch, apply: true, cancellationToken);
        Assert.Equal("success", applied.Status);
        Assert.Contains(Files, file => file.Text != File.ReadAllText(Path.Combine(this._workspace.Path, file.Path)));
        await AssertTheProgramStillWorks(cancellationToken);
    }

    [Fact]
    public async Task RiktigPyAcceptsMovingAStaticMemberToAClassOfAnotherFile()
    {
        var riktigPy = RepositoryPaths.SiblingRiktigPy;
        if (riktigPy is null)
        {
            Assert.Skip("riktig-py is not built in a sibling RiktigRefactor.Python clone.");
        }

        var cancellationToken = TestContext.Current.CancellationToken;
        var sites = await new RefactoringSiteFinder("python").FindAsync(this._workspace.Path, Files, cancellationToken);
        var toAnotherFile = sites.Where(site => site.Refactoring == "move-static-member" && site.Options["target"]?.ToString() == "units.Limits");

        Assert.True(await IsAnyAccepted(new RiktigPyProcess(riktigPy), toAnotherFile, cancellationToken), "riktig-py accepts no move to units.Limits.");
    }

    /// <summary>
    /// Every refactoring that riktig-py's registry lists, which this project is written to suit,
    /// so a refactoring added to riktig-py fails this test until curation has places to try it.
    /// Curation may also have places for a refactoring that the sibling clone does not have yet; riktig-py gives an error for those, and curation skips them.
    /// </summary>
    [Fact]
    public async Task CurationHasPlacesToTryEveryRefactoringOfRiktigPy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var expected = await FuzzedRefactoringsOfRiktigPy(cancellationToken);

        var sites = await new RefactoringSiteFinder("python").FindAsync(this._workspace.Path, Files, cancellationToken);
        var withCandidates = new CandidateGenerator(Files, seed: 1, sites).RefactoringsWithCandidates;

        Assert.Empty(expected.Except(withCandidates));
    }

    /// <returns>The names in riktig-py's registry, riktigrefactor.refactorings, but those that curation does not try.</returns>
    static async Task<IReadOnlyList<string>> FuzzedRefactoringsOfRiktigPy(CancellationToken cancellationToken)
    {
        var python = RepositoryPaths.SiblingPython;
        if (python is null)
        {
            Assert.Skip("riktig-py is not built in a sibling RiktigRefactor.Python clone.");
        }

        const string PrintRefactorings = "from riktigrefactor.refactorings import REFACTORINGS\nfor refactoring in REFACTORINGS: print(refactoring.name)";
        var output = await ProcessRunner.RunCheckedAsync(python, ["-c", PrintRefactorings], cancellationToken: cancellationToken);
        var names = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return [.. names.Where(name => !RefactoringsNotFuzzed.Reasons.ContainsKey(name)).Order(StringComparer.Ordinal)];
    }

    async Task<bool> IsAnyAccepted(RiktigPyProcess riktigPy, IEnumerable<RefactoringAction> candidates, CancellationToken cancellationToken)
    {
        foreach (var candidate in candidates)
        {
            var filled = new CandidateGenerator([], seed: 1, [candidate]).Candidates().Single();
            if (await riktigPy.TryAsync(this._workspace.Path, filled, TimeSpan.FromSeconds(60), cancellationToken) == SingleRefactoringOutcome.Accepted)
            {
                return true;
            }
        }

        return false;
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
