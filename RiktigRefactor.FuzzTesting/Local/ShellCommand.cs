using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Local;

public class ShellCommand : ITestCommand
{
    public async Task<ProcessResult> RunAsync(string directory, string command, TimeSpan timeLimit, CancellationToken cancellationToken)
    {
        var (shell, switchForCommand) = OperatingSystem.IsWindows() ? ("cmd", "/c") : ("bash", "-c");
        try
        {
            return await ProcessRunner.RunAsync(shell, [switchForCommand, command], directory, timeLimit: timeLimit, cancellationToken: cancellationToken);
        }
        catch (TimeoutException e)
        {
            return new ProcessResult(-1, string.Empty, e.Message);
        }
    }
}
