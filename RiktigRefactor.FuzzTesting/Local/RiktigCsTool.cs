using System.Text.RegularExpressions;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>Runs <c>riktig-cs</c> at <paramref name="executablePath"/> on the solution or project at <paramref name="workspace"/>, relative to the checkout.</summary>
public partial class RiktigCsTool(string executablePath, string workspace, TimeSpan timeLimit) : IRefactoringTool
{
    readonly Dictionary<string, IReadOnlySet<string>> _flagsByRefactoring = [];

    public async Task<ToolAttempt> ApplyAsync(string checkout, RefactoringAction action, CancellationToken cancellationToken)
    {
        var flags = await FlagsAsync(action.Refactoring, cancellationToken);
        var arguments = ToolArguments.For(workspace, action, flags);
        var command = $"riktig-cs {string.Join(' ', arguments)}";
        try
        {
            var result = await ProcessRunner.RunAsync(executablePath, arguments, checkout, timeLimit: timeLimit, cancellationToken: cancellationToken);
            return new ToolAttempt(OutcomeOf(result), command, result.StandardOutput + result.StandardError);
        }
        catch (TimeoutException e)
        {
            return new ToolAttempt(ToolOutcome.TimedOut, command, e.Message);
        }
    }

    /// <summary>Exit code 1 also means a usage error, so a refusal must say that it is one.</summary>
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

    async Task<IReadOnlySet<string>> FlagsAsync(string refactoring, CancellationToken cancellationToken)
    {
        if (!this._flagsByRefactoring.TryGetValue(refactoring, out var flags))
        {
            var help = await ProcessRunner.RunAsync(executablePath, [refactoring, "--help"], cancellationToken: cancellationToken);
            flags = HelpOptionPattern().Matches(help.StandardOutput).Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
            this._flagsByRefactoring[refactoring] = flags;
        }

        return flags;
    }

    [GeneratedRegex(@"^\s+(--[a-z-]+)", RegexOptions.Multiline)]
    private static partial Regex HelpOptionPattern();
}
