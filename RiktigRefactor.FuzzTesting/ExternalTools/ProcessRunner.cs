using System.Diagnostics;

namespace RiktigRefactor.FuzzTesting.ExternalTools;

public static class ProcessRunner
{
    /// <summary>Runs a program to its end, capturing its output, whatever its exit code.</summary>
    /// <param name="environment">Variables to set for the program, on top of this process's environment.</param>
    /// <param name="timeLimit">When given, the program and its child processes are killed after this long, and a <see cref="TimeoutException"/> is thrown.</param>
    public static async Task<ProcessResult> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        string? workingDirectory = null,
        IReadOnlyDictionary<string, string>? environment = null,
        TimeSpan? timeLimit = null,
        CancellationToken cancellationToken = default)
    {
        var startInfo = new ProcessStartInfo(fileName, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            WorkingDirectory = workingDirectory ?? string.Empty,
        };
        foreach (var (name, value) in environment ?? new Dictionary<string, string>())
        {
            startInfo.Environment[name] = value;
        }

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Could not start {fileName}.");
        process.StandardInput.Close();
        var standardOutput = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var standardError = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using var timeLimitSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (timeLimit is { } limit)
        {
            timeLimitSource.CancelAfter(limit);
        }

        try
        {
            await process.WaitForExitAsync(timeLimitSource.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(standardOutput, standardError);
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"{fileName} ran longer than {timeLimit}, and was killed.");
        }

        return new ProcessResult(process.ExitCode, await standardOutput, await standardError);
    }

    /// <summary>Runs a program to its end, and throws if it exits with anything but 0.</summary>
    /// <returns>Its standard output.</returns>
    public static async Task<string> RunCheckedAsync(
        string fileName,
        IEnumerable<string> arguments,
        string? workingDirectory = null,
        IReadOnlyDictionary<string, string>? environment = null,
        CancellationToken cancellationToken = default)
    {
        var argumentList = arguments.ToList();
        var result = await RunAsync(fileName, argumentList, workingDirectory, environment, cancellationToken: cancellationToken);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"'{fileName} {string.Join(' ', argumentList)}' exited with {result.ExitCode}: {result.StandardError}{result.StandardOutput}");
        }

        return result.StandardOutput;
    }
}
