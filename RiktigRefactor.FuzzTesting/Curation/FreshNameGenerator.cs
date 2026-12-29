using System.Globalization;

namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>Makes random names that no other name in the project uses, in the style of the name they replace.</summary>
public class FreshNameGenerator(Random random, IEnumerable<string> namesInUse)
{
    static readonly string[] Words =
    [
        "amber", "basin", "cedar", "delta", "ember", "fjord", "grove", "harbor", "island", "juniper",
        "kestrel", "lagoon", "meadow", "nectar", "orchid", "pebble", "quartz", "ripple", "summit", "tundra",
        "umber", "valley", "willow", "yarrow", "zephyr", "anchor", "beacon", "canyon", "dune", "falcon",
    ];

    readonly HashSet<string> _namesInUse = new(namesInUse, StringComparer.Ordinal);

    enum CaseStyle
    {
        Snake,
        UpperSnake,
        Pascal,
    }

    /// <summary>A new name for <paramref name="originalName"/>, which keeps its leading underscores and its case style.</summary>
    public string NewNameFor(string originalName)
    {
        var leadingUnderscores = originalName[..(originalName.Length - originalName.TrimStart('_').Length)];
        var words = new[] { Words[random.Next(Words.Length)], Words[random.Next(Words.Length)] };
        var baseName = leadingUnderscores + Join(words, CaseStyleOf(originalName.TrimStart('_')));
        var name = baseName;
        for (var suffix = 2; this._namesInUse.Contains(name); suffix++)
        {
            name = baseName + suffix.ToString(CultureInfo.InvariantCulture);
        }

        this._namesInUse.Add(name);
        return name;
    }

    /// <summary>A new line comment, on one line or two, to exercise the layout of the further lines.</summary>
    /// <param name="delimiter">What starts a line comment in the language.</param>
    public string NewComment(string delimiter)
    {
        var lines = Enumerable.Range(0, random.Next(1, 3)).Select(_ => $"{delimiter} {NewNameFor("value").Replace('_', ' ')}");
        return string.Join('\n', lines);
    }

    static CaseStyle CaseStyleOf(string name)
    {
        if (name.Any(char.IsLetter) && !name.Any(char.IsLower))
        {
            return CaseStyle.UpperSnake;
        }

        if (name.Length > 0 && char.IsUpper(name[0]))
        {
            return CaseStyle.Pascal;
        }

        return CaseStyle.Snake;
    }

    static string Join(string[] words, CaseStyle style) => style switch
    {
        CaseStyle.UpperSnake => string.Join('_', words).ToUpperInvariant(),
        CaseStyle.Pascal => string.Concat(words.Select(word => char.ToUpperInvariant(word[0]) + word[1..])),
        _ => string.Join('_', words),
    };
}
