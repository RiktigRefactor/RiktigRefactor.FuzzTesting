using System.Globalization;
using System.Text;
using System.Text.Json;
using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>What a local run did, with what it takes to repeat it.</summary>
public record LocalReport(string Language, int Seed, string? ToolCommit, LocalOutcome Outcome)
{
    static readonly JsonSerializerOptions JsonOptions = new(CorpusJson.Options) { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    public int ExitCode => Outcome.Verdict switch
    {
        LocalVerdict.Passed => 0,
        LocalVerdict.Stale => 3,
        _ => 1,
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>Replaces the file in one step, so that it is whole when the run is killed.</summary>
    public async Task WriteAsync(string path, CancellationToken cancellationToken)
    {
        await File.WriteAllTextAsync(path + ".partial", ToJson(), cancellationToken);
        File.Move(path + ".partial", path, overwrite: true);
    }

    public string ToText()
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"{Outcome.Verdict}: {Language}, seed {Seed}, commit {Outcome.Commit}, tool commit {ToolCommit ?? "unknown"}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Tried {Outcome.Tried} candidates, applied {Outcome.Steps.Count}, {Outcome.Errors.Count} tool errors.");
        foreach (var group in Outcome.Steps.GroupBy(step => step.Action.Refactoring).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {group.Key}: {group.Count()}");
        }

        foreach (var group in Outcome.RoundTrips.GroupBy(roundTrip => roundTrip.Result).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  round trip {group.Key}: {group.Count()}");
        }

        foreach (var (refusal, count) in Outcome.Refusals.OrderByDescending(pair => pair.Value).Take(10))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  refused, {refusal}: {count}");
        }

        if (Outcome.Guilty is not null)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"The tests fail from this refactoring on: {Outcome.Guilty.Command}");
            text.AppendLine(Outcome.GuiltyDiff);
        }

        // The same cause, such as a workspace that doesn't load, fails every request; report.json has them all.
        foreach (var error in Outcome.Errors.Take(5))
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"Tool error: {error.Command}\n{error.Output}");
        }

        if (Outcome.TestOutput is not null)
        {
            text.AppendLine(Outcome.TestOutput);
        }

        return text.ToString();
    }
}
