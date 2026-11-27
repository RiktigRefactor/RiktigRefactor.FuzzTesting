using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Tests;

public class CorpusLoaderTests
{
    const string ValidEntryJson = """
        {
          "upstream": "example/project",
          "upstreamCommit": "0123456789abcdef0123456789abcdef01234567",
          "fork": "RiktigRefactor-Corpus/project",
          "baseCommit": "89abcdef0123456789abcdef0123456789abcdef",
          "workflow": "riktig-fuzz.yml",
          "seed": 1,
          "actions": [
            {
              "refactoring": "rename",
              "location": { "file": "src/project/order.py", "start": { "line": 12, "column": 5 }, "end": { "line": 12, "column": 5 } },
              "options": { "newName": "count" }
            }
          ]
        }
        """;

    [Fact]
    public void ParsesAValidEntry()
    {
        var entry = CorpusLoader.Parse(ValidEntryJson);

        Assert.Equal("example/project", entry.Upstream);
        Assert.Equal(1, entry.Seed);
        var action = Assert.Single(entry.Actions);
        Assert.Equal("rename", action.Refactoring);
        Assert.Equal(new Position(12, 5), action.Location.Start);
        Assert.Equal("count", (string?)action.Options["newName"]);
    }

    [Fact]
    public void RefusesAnAbbreviatedCommit()
    {
        var json = ValidEntryJson.Replace("0123456789abcdef0123456789abcdef01234567", "0123456", StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidCorpusEntryException>(() => CorpusLoader.Parse(json));
        Assert.Contains("UpstreamCommit", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefusesAnEntryWithNoActions()
    {
        var json = """
            {
              "upstream": "example/project",
              "upstreamCommit": "0123456789abcdef0123456789abcdef01234567",
              "fork": "RiktigRefactor-Corpus/project",
              "baseCommit": "89abcdef0123456789abcdef0123456789abcdef",
              "workflow": "riktig-fuzz.yml",
              "seed": 1,
              "actions": []
            }
            """;

        Assert.Throws<InvalidCorpusEntryException>(() => CorpusLoader.Parse(json));
    }

    [Fact]
    public void RefusesAMissingProperty()
    {
        var json = ValidEntryJson.Replace("\"workflow\": \"riktig-fuzz.yml\",", string.Empty, StringComparison.Ordinal);

        Assert.Throws<InvalidCorpusEntryException>(() => CorpusLoader.Parse(json));
    }

    [Fact]
    public void TheRepositoryCorpusIsValid()
    {
        var corpusDirectory = Path.Combine(RepositoryPaths.Root, "corpus");

        CorpusLoader.LoadDirectory(corpusDirectory);
    }
}
