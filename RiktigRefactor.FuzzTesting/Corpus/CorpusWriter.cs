using System.Text.Json;

namespace RiktigRefactor.FuzzTesting.Corpus;

public static class CorpusWriter
{
    static readonly JsonSerializerOptions IndentedOptions = new(CorpusJson.Options)
    {
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
    };

    public static string Serialize(CorpusEntry entry) => JsonSerializer.Serialize(entry, IndentedOptions) + "\n";

    /// <summary>Writes &lt;paramref name="entry"/&gt; to &lt;c&gt;&amp;lt;corpusDirectory&amp;gt;/&amp;lt;language&amp;gt;/&amp;lt;owner&amp;gt;__&amp;lt;repo&amp;gt;.json&lt;/c&gt;, after checking that &lt;see cref="CorpusLoader"/&gt; accepts it.</summary>
    /// <returns>The path of the written file.</returns>
    public static string WriteEntry(string corpusDirectory, string language, CorpusEntry entry)
    {
        var json = Serialize(entry);
        CorpusLoader.Parse(json);

        var path = Path.Combine(corpusDirectory, language, EntryFileName(entry.Upstream));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
        return path;
    }

    /// <summary>The file name for the upstream repository &lt;c&gt;owner/repo&lt;/c&gt;: &lt;c&gt;owner__repo.json&lt;/c&gt;.</summary>
    public static string EntryFileName(string upstream)
    {
        var parts = upstream.Split('/');
        if (parts is not [var owner, var repository] || owner.Length == 0 || repository.Length == 0)
        {
            throw new ArgumentException($"The upstream must be 'owner/repo', but is '{upstream}'.", nameof(upstream));
        }

        return $"{owner}__{repository}.json";
    }
}
