using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Tests;

public class CorpusWriterTests
{
    static readonly CorpusEntry Entry = new(
        "example/project",
        "0123456789abcdef0123456789abcdef01234567",
        "RiktigRefactor-Corpus/project",
        "89abcdef0123456789abcdef0123456789abcdef",
        "riktig-fuzz.yml",
        42,
        [
            new RefactoringAction("rename", new Location("src/project/order.py", new Position(12, 5), new Position(12, 5)), new JsonObject { ["newName"] = "count" }),
            new RefactoringAction("extract-iife", new Location("src/project/order.py", new Position(14, 9), new Position(15, 20)), []),
        ]);

    [Fact]
    public void ASerializedEntryLoadsBackUnchanged()
    {
        var json = CorpusWriter.Serialize(Entry);

        var loaded = CorpusLoader.Parse(json);

        Assert.Equal(json, CorpusWriter.Serialize(loaded));
        Assert.Equal(Entry.Upstream, loaded.Upstream);
        Assert.Equal(Entry.BaseCommit, loaded.BaseCommit);
        Assert.Equal(Entry.Actions[1].Location, loaded.Actions[1].Location);
        Assert.Equal("count", (string?)loaded.Actions[0].Options["newName"]);
    }

    [Fact]
    public void SerializesWithTheFieldNamesOfTheDesign()
    {
        var json = CorpusWriter.Serialize(Entry);

        Assert.Contains("\"upstreamCommit\": \"0123456789abcdef0123456789abcdef01234567\"", json, StringComparison.Ordinal);
        Assert.Contains("\"newName\": \"count\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", json, StringComparison.Ordinal);
        Assert.EndsWith("}\n", json, StringComparison.Ordinal);
    }

    [Fact]
    public void WritesTheEntryWhereTheLoaderFindsIt()
    {
        var corpusDirectory = Directory.CreateTempSubdirectory("riktig-fuzz-corpus-").FullName;
        try
        {
            CorpusWriter.WriteEntry(corpusDirectory, "python", Entry);

            var entries = CorpusLoader.LoadDirectory(corpusDirectory);

            Assert.Equal("python/example__project.json", Assert.Single(entries.Keys));
        }
        finally
        {
            Directory.Delete(corpusDirectory, recursive: true);
        }
    }

    [Fact]
    public void RefusesToWriteAnInvalidEntry()
    {
        var corpusDirectory = Directory.CreateTempSubdirectory("riktig-fuzz-corpus-").FullName;
        try
        {
            var entryWithNoActions = Entry with { Actions = [] };

            Assert.Throws<InvalidCorpusEntryException>(() => CorpusWriter.WriteEntry(corpusDirectory, "python", entryWithNoActions));
            Assert.Empty(Directory.EnumerateFileSystemEntries(corpusDirectory));
        }
        finally
        {
            Directory.Delete(corpusDirectory, recursive: true);
        }
    }
}
