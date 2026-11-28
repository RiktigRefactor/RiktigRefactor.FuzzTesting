using System.Text.Json.Nodes;

namespace RiktigRefactor.FuzzTesting.Corpus;

/// <summary>One protocol request, without the workspace, which comes from where the fork is checked out.</summary>
public record RefactoringAction(string Refactoring, Location Location, JsonObject Options)
{
    /// <returns>The refactoring and its location, such as <c>rename pkg/a.py 3:5-3:5</c>.</returns>
    public string Describe()
    {
        return $"{Refactoring} {Location.File} {Location.Start.Line}:{Location.Start.Column}-{Location.End.Line}:{Location.End.Column}";
    }
}
