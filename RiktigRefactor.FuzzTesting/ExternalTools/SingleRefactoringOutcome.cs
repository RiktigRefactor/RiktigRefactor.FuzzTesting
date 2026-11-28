namespace RiktigRefactor.FuzzTesting.ExternalTools;

public enum SingleRefactoringOutcome
{
    Accepted,
    Refused,

    /// <summary>The tool failed, for example because the file does not parse.</summary>
    Error,
}
