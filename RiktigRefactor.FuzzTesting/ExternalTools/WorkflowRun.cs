namespace RiktigRefactor.FuzzTesting.ExternalTools;

/// <param name="Conclusion">The GitHub Actions conclusion, such as <c>success</c> or <c>failure</c>.</param>
public record WorkflowRun(string Url, string Conclusion)
{
    public bool Succeeded => Conclusion == "success";
}
