namespace RiktigRefactor.FuzzTesting.ExternalTools;

public record ProcessResult(int ExitCode, string StandardOutput, string StandardError);
