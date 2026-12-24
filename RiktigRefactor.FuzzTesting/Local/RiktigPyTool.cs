using System.Text.Json;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>Runs <c>riktig-py</c> at <paramref name="executablePath"/>, as a batch of one, so that a request needs no translation.</summary>
public class RiktigPyTool(string executablePath, TimeSpan timeLimit) : IRefactoringTool
{
    public async Task<ToolAttempt> ApplyAsync(string checkout, RefactoringAction action, CancellationToken cancellationToken)
    {
        var request = JsonSerializer.Serialize(action, CorpusJson.Options);
        var actionsFile = Path.GetTempFileName();
        var command = $"echo '{request}' > actions.jsonl && riktig-py batch --workspace . actions.jsonl --json --experimental --apply";
        try
        {
            await File.WriteAllTextAsync(actionsFile, request + "\n", cancellationToken);
            var result = await ProcessRunner.RunAsync(executablePath, ["batch", "--workspace", checkout, actionsFile, "--json", "--experimental", "--apply"], timeLimit: timeLimit, cancellationToken: cancellationToken);
            return new ToolAttempt(OutcomeOf(result), command, result.StandardOutput + result.StandardError);
        }
        catch (TimeoutException e)
        {
            return new ToolAttempt(ToolOutcome.TimedOut, command, e.Message);
        }
        finally
        {
            File.Delete(actionsFile);
        }
    }

    static ToolOutcome OutcomeOf(ProcessResult result)
    {
        if (result.ExitCode == 0)
        {
            return ToolOutcome.Applied;
        }

        if (result.ExitCode == 1 && result.StandardOutput.Contains("\"refused\"", StringComparison.Ordinal))
        {
            return ToolOutcome.Refused;
        }

        return ToolOutcome.Error;
    }
}
