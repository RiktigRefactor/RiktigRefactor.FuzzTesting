using System.Text.Json;
using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <summary>Runs the <c>riktig-py</c> executable at <paramref name="executablePath"/>.</summary>
public class RiktigPyProcess(string executablePath) : IRiktigPy
{
    public async Task<SingleRefactoringOutcome> TryAsync(string workspace, RefactoringAction action, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        ProcessResult result;
        try
        {
            result = await RunBatchProcessAsync(workspace, [action], apply: false, timeLimit, cancellationToken);
        }
        catch (TimeoutException)
        {
            return SingleRefactoringOutcome.TimedOut;
        }

        return result.ExitCode switch
        {
            0 => SingleRefactoringOutcome.Accepted,
            1 => SingleRefactoringOutcome.Refused,
            _ => SingleRefactoringOutcome.Error,
        };
    }

    public async Task<BatchResult> RunBatchAsync(string workspace, IReadOnlyList<RefactoringAction> actions, bool apply, CancellationToken cancellationToken)
    {
        var result = await RunBatchProcessAsync(workspace, actions, apply, timeLimit: null, cancellationToken);
        if (result.ExitCode is not (0 or 1))
        {
            throw new RiktigPyException($"riktig-py batch exited with {result.ExitCode}: {result.StandardError}{result.StandardOutput}");
        }

        return ParseBatchResult(result.StandardOutput);
    }

    async Task<ProcessResult> RunBatchProcessAsync(string workspace, IReadOnlyList<RefactoringAction> actions, bool apply, TimeSpan? timeLimit, CancellationToken cancellationToken)
    {
        var actionsFile = Path.GetTempFileName();
        try
        {
            await File.WriteAllLinesAsync(actionsFile, actions.Select(action => JsonSerializer.Serialize(action, CorpusJson.Options)), cancellationToken);
            List<string> arguments = ["batch", "--workspace", workspace, actionsFile, "--json", "--experimental"];
            if (apply)
            {
                arguments.Add("--apply");
            }

            return await ProcessRunner.RunAsync(executablePath, arguments, timeLimit: timeLimit, cancellationToken: cancellationToken);
        }
        finally
        {
            File.Delete(actionsFile);
        }
    }

    public static BatchResult ParseBatchResult(string json)
    {
        var root = ParseJson(json) ?? throw new RiktigPyException("riktig-py batch printed null.");
        var results = root["results"]?.AsArray().Select(result => ParseActionResult(result!)).ToList() ?? [];
        return new BatchResult((string?)root["status"] ?? throw new RiktigPyException($"riktig-py batch printed no status: {json}"), results);
    }

    static JsonNode? ParseJson(string json)
    {
        try
        {
            return JsonNode.Parse(json);
        }
        catch (JsonException e)
        {
            throw new RiktigPyException($"riktig-py batch printed something that is not JSON ({e.Message}): {json}");
        }
    }

    static BatchActionResult ParseActionResult(JsonNode result)
    {
        var reasons = result["reasons"]?.AsArray().Select(reason => new RefusalReason((string?)reason?["code"] ?? string.Empty, (string?)reason?["message"] ?? string.Empty)).ToList() ?? [];
        var conflictsWith = result["conflictsWith"]?.AsArray().Select(line => (int)line!).ToList() ?? [];
        return new BatchActionResult((int)result["line"]!, (string)result["status"]!, reasons, conflictsWith);
    }
}
