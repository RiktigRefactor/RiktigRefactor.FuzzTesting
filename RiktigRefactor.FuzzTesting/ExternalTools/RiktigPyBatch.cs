namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <summary>
/// Runs riktig-py's batch mode, which is switched off for users, so <c>riktig-py batch</c> only refuses.
/// The implementation is still there, and this turns it on in a process of its own.
/// </summary>
public static class RiktigPyBatch
{
    public const string SwitchOnAndRun = "import sys; from riktigrefactor import batch_switch; batch_switch.BATCH_IS_ON = True; from riktigrefactor import cli; sys.exit(cli.main(['batch', *sys.argv[1:]]))";

    /// <param name="riktigPyPath">The <c>riktig-py</c> of a virtual environment, whose Python is in the same directory.</param>
    /// <param name="arguments">The arguments of <c>riktig-py batch</c>.</param>
    public static async Task<ProcessResult> RunAsync(string riktigPyPath, IEnumerable<string> arguments, TimeSpan? timeLimit, CancellationToken cancellationToken)
        => await ProcessRunner.RunAsync(PythonBeside(riktigPyPath), ["-c", SwitchOnAndRun, .. arguments], timeLimit: timeLimit, cancellationToken: cancellationToken);

    static string PythonBeside(string riktigPyPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(riktigPyPath))!;
        string[] candidates = [Path.Combine(directory, "python.exe"), Path.Combine(directory, "python")];
        return candidates.FirstOrDefault(File.Exists)
            ?? throw new RiktigPyException($"There is no Python beside {riktigPyPath}. Give the riktig-py of a virtual environment.");
    }
}
