using System.Diagnostics;

namespace RiktigRefactor.FuzzTesting.Tests;

public class CommandLineTests
{
    [Fact]
    public Task HelpOutput()
    {
        var helpOutput = RunRiktigFuzz("--help");

        return Verify(helpOutput);
    }

    static string RunRiktigFuzz(string arguments)
    {
        var startInfo = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "riktig-fuzz.dll"), arguments])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(startInfo)!;
        var standardError = process.StandardError.ReadToEndAsync();
        var standardOutput = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        return $"""
            Exit code: {process.ExitCode}

            Standard output:
            {standardOutput}
            Standard error:
            {standardError.Result}
            """;
    }
}
