namespace RiktigRefactor.FuzzTesting.Curation;

/// <param name="EntryPath">The written corpus entry, unless the project was rejected.</param>
public record CurationOutcome(CurationVerdict Verdict, string Message, string? EntryPath = null);
