using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>Runs a command line in a directory, such as the project's tests.</summary>
public interface ITestCommand
{
    Task<ProcessResult> RunAsync(string directory, string command, TimeSpan timeLimit, CancellationToken cancellationToken);
}
