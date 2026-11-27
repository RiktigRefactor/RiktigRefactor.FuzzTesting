using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace RiktigRefactor.FuzzTesting.Corpus;

public static partial class CorpusLoader
{
    static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static CorpusEntry Parse(string json)
    {
        CorpusEntry? entry;
        try
        {
            entry = JsonSerializer.Deserialize<CorpusEntry>(json, JsonOptions);
        }
        catch (JsonException e)
        {
            throw new InvalidCorpusEntryException(e.Message, e);
        }

        if (entry is null)
        {
            throw new InvalidCorpusEntryException("The corpus entry is null.");
        }

        ThrowIfNotFullCommitSha(nameof(CorpusEntry.UpstreamCommit), entry.UpstreamCommit);
        ThrowIfNotFullCommitSha(nameof(CorpusEntry.BaseCommit), entry.BaseCommit);
        if (entry.Actions.Count == 0)
        {
            throw new InvalidCorpusEntryException("A corpus entry needs at least one action.");
        }

        return entry;
    }

    /// <summary>Loads every <c>*.json</c> file under <paramref name="directory"/>, keyed by its path relative to it with <c>/</c> separators.</summary>
    public static IReadOnlyDictionary<string, CorpusEntry> LoadDirectory(string directory)
    {
        var entriesByRelativePath = new SortedDictionary<string, CorpusEntry>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(directory, "*.json", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(directory, path).Replace('\\', '/');
            try
            {
                entriesByRelativePath[relativePath] = Parse(File.ReadAllText(path));
            }
            catch (InvalidCorpusEntryException e)
            {
                throw new InvalidCorpusEntryException($"{relativePath}: {e.Message}", e);
            }
        }

        return entriesByRelativePath;
    }

    static void ThrowIfNotFullCommitSha(string propertyName, string value)
    {
        if (!FullCommitSha().IsMatch(value))
        {
            throw new InvalidCorpusEntryException($"{propertyName} must be a full 40-character commit SHA, but is '{value}'.");
        }
    }

    [GeneratedRegex("^[0-9a-f]{40}$")]
    private static partial Regex FullCommitSha();
}
