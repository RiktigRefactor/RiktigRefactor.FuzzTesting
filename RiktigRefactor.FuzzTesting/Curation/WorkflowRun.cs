namespace RiktigRefactor.FuzzTesting.Curation;

/// <param name="Conclusion">The GitHub Actions conclusion, such as <c>success</c> or <c>failure</c>.</param>
public record WorkflowRun(string Url, string Conclusion)
{
    public bool Succeeded => this.Conclusion == "success";
}
