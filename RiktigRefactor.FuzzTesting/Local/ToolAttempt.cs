namespace RiktigRefactor.FuzzTesting.Local;

public enum ToolOutcome
{
    Applied,
    Refused,

    /// <summary>The tool crashed, or printed no protocol result.</summary>
    Error,
    TimedOut,
}

/// <param name="Command">What was run, for reproducing it by hand.</param>
public record ToolAttempt(ToolOutcome Outcome, string Command, string Output);
