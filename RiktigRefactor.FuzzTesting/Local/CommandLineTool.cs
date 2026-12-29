using System.Text.RegularExpressions;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>
/// Runs a tool that takes one refactoring per command line, such as <c>riktig-cs</c>, on the workspace at <paramref name="workspace"/>, relative to the checkout.
/// </summary>
/// <param name="name">What the commands in the report call the tool.</param>
/// <param name="executablePath">The program to start: the tool, or what runs it.</param>
/// <param name="leadingArguments">The arguments before the tool's own, such as the script that <paramref name="executablePath"/> runs.</param>
/// <param name="skippedWarnings">
/// Leave out a change that warns one of these: <c>visible-outside-workspace</c> for a project whose tests use the code from outside the workspace,
/// <c>framework-may-use</c> for one whose tests a framework finds by what the change alters.
/// </param>
public partial class CommandLineTool(string name, string executablePath, IReadOnlyList<string> leadingArguments, string workspace, TimeSpan timeLimit, IReadOnlyList<string>? skippedWarnings = null) : IRefactoringTool
{
    readonly Dictionary<string, IReadOnlySet<string>> _flagsByRefactoring = [];

    public async Task<ToolAttempt> ApplyAsync(string checkout, RefactoringAction action, CancellationToken cancellationToken)
    {
        var flags = await FlagsAsync(action.Refactoring, cancellationToken);
        var arguments = ToolArguments.For(workspace, action, flags);
        var command = $"{name} {string.Join(' ', arguments.Select(Quoted))}";
        try
        {
            if (skippedWarnings is { Count: > 0 })
            {
                var preview = await ProcessRunner.RunAsync(executablePath, [.. leadingArguments, .. arguments.Where(argument => argument != "--apply")], checkout, timeLimit: timeLimit, cancellationToken: cancellationToken);
                if (preview.ExitCode == 0 && skippedWarnings.Any(warning => preview.StandardOutput.Contains($"\"{warning}\"", StringComparison.Ordinal)))
                {
                    return new ToolAttempt(ToolOutcome.Refused, command, preview.StandardOutput);
                }
            }

            var result = await ProcessRunner.RunAsync(executablePath, [.. leadingArguments, .. arguments], checkout, timeLimit: timeLimit, cancellationToken: cancellationToken);
            return new ToolAttempt(OutcomeOf(result), command, result.StandardOutput + result.StandardError);
        }
        catch (TimeoutException e)
        {
            return new ToolAttempt(ToolOutcome.TimedOut, command, e.Message);
        }
    }

    /// <summary>A comment has spaces, and can have line breaks.</summary>
    static string Quoted(string argument) => argument.Any(char.IsWhiteSpace) ? $"'{argument}'" : argument;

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
            flags = FlagsIn(await HelpAsync([refactoring, "--help"], cancellationToken), refactoring);
            this._flagsByRefactoring[refactoring] = flags;
        }

        return flags;
    }

    /// <summary>
    /// The flags in a help of one refactoring, which lists them one per line; or in the usage of the whole tool,
    /// which has one line per refactoring, such as <c>riktig-ts rename --workspace ...</c>.
    /// </summary>
    public static IReadOnlySet<string> FlagsIn(string help, string refactoring)
    {
        var usage = help.Split('\n').FirstOrDefault(line => line.Contains("--", StringComparison.Ordinal) && line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, var command, ..] && command == refactoring);
        var matches = usage is null ? HelpOptionPattern().Matches(help) : FlagPattern().Matches(usage);
        return matches.Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
    }

    async Task<string> HelpAsync(string[] arguments, CancellationToken cancellationToken)
    {
        var help = await ProcessRunner.RunAsync(executablePath, [.. leadingArguments, .. arguments], cancellationToken: cancellationToken);
        return help.StandardOutput + help.StandardError;
    }

    [GeneratedRegex(@"(--[a-z-]+)")]
    private static partial Regex FlagPattern();

    [GeneratedRegex(@"^\s+(--[a-z-]+)", RegexOptions.Multiline)]
    private static partial Regex HelpOptionPattern();
}
