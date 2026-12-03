using System.CommandLine;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;
using RiktigRefactor.FuzzTesting.ExternalTools;
using RiktigRefactor.FuzzTesting.Running;

var corpusDirectoryArgument = new Argument<string>("corpus-directory") { Description = "The directory that holds the corpus entries." };
var validateCommand = new Command("validate", "Check that every corpus entry is valid.") { corpusDirectoryArgument };
validateCommand.SetAction(parseResult => Validate(parseResult.GetRequiredValue(corpusDirectoryArgument)));

var upstreamOption = new Option<string>("--upstream") { Description = "The upstream GitHub repository, owner/repo.", Required = true };
var commitOption = new Option<string>("--commit") { Description = "The full SHA of the upstream commit to curate.", Required = true };
var workflowOption = new Option<string>("--workflow") { Description = $"The hand-trimmed workflow file, which becomes {Curator.WorkflowFileName} on the fork.", Required = true };
var seedOption = new Option<int>("--seed") { Description = "The seed for picking candidate refactorings; record it to reproduce the entry.", Required = true };
var countPerRefactoringOption = new Option<int>("--count-per-refactoring") { Description = "How many accepted candidates of each refactoring to put in the batch, before dropping conflicts.", DefaultValueFactory = _ => 100 };
var maxCandidatesOption = new Option<int?>("--max-candidates") { Description = "How many candidates to try at most. The default is 25 times the batch size." };
var candidateTimeoutOption = new Option<int>("--candidate-timeout") { Description = "How many seconds riktig-py may take on one candidate; a candidate that takes longer is killed and skipped.", DefaultValueFactory = _ => 60 };
var selectionTimeoutOption = new Option<int>("--selection-timeout") { Description = "How many seconds selecting candidates may take in all; when it is up, the candidates accepted so far are used.", DefaultValueFactory = _ => 1800 };
var baselineRunsOption = new Option<int>("--baseline-runs") { Description = "How many times the workflow must pass on the base commit.", DefaultValueFactory = _ => 3 };
var riktigPyOption = new Option<string>("--riktig-py") { Description = "The riktig-py executable.", Required = true };
var pythonOption = new Option<string>("--python") { Description = "The Python that finds places to try refactorings; it must understand the project's syntax.", DefaultValueFactory = _ => "python" };
var corpusOption = new Option<string>("--corpus") { Description = "The corpus directory to write the entry to.", DefaultValueFactory = _ => "corpus" };
var workDirectoryOption = new Option<string?>("--work-directory") { Description = "Where to clone the fork. The default is a new temporary directory." };
var curateCommand = new Command("curate", $"Fork a project into {Curator.Organization}, pick a batch of refactorings, check it on the fork's CI, and write a corpus entry.")
{
    upstreamOption, commitOption, workflowOption, seedOption, countPerRefactoringOption, maxCandidatesOption, candidateTimeoutOption, selectionTimeoutOption, baselineRunsOption, riktigPyOption, pythonOption, corpusOption, workDirectoryOption,
};
curateCommand.SetAction((parseResult, cancellationToken) =>
{
    var request = new CurationRequest(
        parseResult.GetRequiredValue(upstreamOption),
        parseResult.GetRequiredValue(commitOption),
        Path.GetFullPath(parseResult.GetRequiredValue(workflowOption)),
        parseResult.GetValue(seedOption),
        parseResult.GetValue(countPerRefactoringOption),
        parseResult.GetValue(maxCandidatesOption),
        TimeSpan.FromSeconds(parseResult.GetValue(candidateTimeoutOption)),
        TimeSpan.FromSeconds(parseResult.GetValue(selectionTimeoutOption)),
        parseResult.GetValue(baselineRunsOption),
        Path.GetFullPath(parseResult.GetRequiredValue(corpusOption)),
        parseResult.GetValue(workDirectoryOption) ?? Directory.CreateTempSubdirectory("riktig-fuzz-").FullName);
    return Curate(request, Path.GetFullPath(parseResult.GetRequiredValue(riktigPyOption)), parseResult.GetRequiredValue(pythonOption), cancellationToken);
});

var entryOption = new Option<string>("--entry") { Description = "The corpus entry to run, such as corpus/python/owner__repo.json.", Required = true };
var riktigPyCommitOption = new Option<string?>("--riktig-py-commit") { Description = $"The {RunReport.RiktigPyRepository} commit that riktig-py was built from, for the report." };
var runIdOption = new Option<string>("--run-id")
{
    Description = $"Names the run's branches on the fork, {Runner.BranchPrefix}<run id>/baseline and /refactored.",
    DefaultValueFactory = _ => $"local-{DateTime.UtcNow:yyyyMMdd-HHmmss}",
};
runIdOption.Validators.Add(result =>
{
    var runId = result.GetValueOrDefault<string>();
    if (!RunRequest.IsValidRunId(runId))
    {
        result.AddError($"The run id '{runId}' may only have letters, digits, '.', '_' and '-', and must start with a letter or digit.");
    }
});
var runCommand = new Command("run", "Apply a corpus entry's batch of refactorings with riktig-py, run the fork's CI on the base commit and on the result, and give a verdict.")
{
    entryOption, riktigPyOption, riktigPyCommitOption, runIdOption, workDirectoryOption,
};
runCommand.SetAction((parseResult, cancellationToken) =>
{
    var entryPath = parseResult.GetRequiredValue(entryOption);
    var request = new RunRequest(
        CorpusLoader.Parse(File.ReadAllText(entryPath)),
        parseResult.GetRequiredValue(runIdOption),
        parseResult.GetValue(workDirectoryOption) ?? Directory.CreateTempSubdirectory("riktig-fuzz-").FullName);
    return Run(entryPath, request, Path.GetFullPath(parseResult.GetRequiredValue(riktigPyOption)), parseResult.GetValue(riktigPyCommitOption), cancellationToken);
});

var rootCommand = new RootCommand("Tests the RiktigRefactor tools on real open-source projects.") { validateCommand, curateCommand, runCommand };
return await rootCommand.Parse(args).InvokeAsync();

static int Validate(string corpusDirectory)
{
    var entries = CorpusLoader.LoadDirectory(corpusDirectory);
    Console.WriteLine($"{entries.Count} corpus entries are valid.");
    return 0;
}

static async Task<int> Curate(CurationRequest request, string riktigPyPath, string pythonPath, CancellationToken cancellationToken)
{
    var curator = new Curator(GhCli.Create(), new RiktigPyProcess(riktigPyPath), new RefactoringSiteFinder(pythonPath), Console.Error);
    var outcome = await curator.CurateAsync(request, cancellationToken);
    return outcome.Verdict switch
    {
        CurationVerdict.Passed => Report(outcome, 0),
        CurationVerdict.RefactoredWorkflowFailed => ReportBug(outcome),
        _ => Report(outcome, 1),
    };
}

static async Task<int> Run(string entryPath, RunRequest request, string riktigPyPath, string? riktigPyCommit, CancellationToken cancellationToken)
{
    var runner = new Runner(GhCli.Create(), new RiktigPyProcess(riktigPyPath), Console.Error);
    var outcome = await runner.RunAsync(request, cancellationToken);
    var report = new RunReport(entryPath, request.Entry, riktigPyCommit, outcome);
    Console.Write(report.ToText());
    if (Environment.GetEnvironmentVariable("GITHUB_STEP_SUMMARY") is { Length: > 0 } summaryPath)
    {
        await File.AppendAllTextAsync(summaryPath, report.ToMarkdown(), cancellationToken);
    }

    return report.ExitCode;
}

static int Report(CurationOutcome outcome, int exitCode)
{
    Console.WriteLine($"{outcome.Verdict}: {outcome.Message}");
    if (outcome.EntryPath is not null)
    {
        Console.WriteLine($"Wrote {outcome.EntryPath}");
    }

    return exitCode;
}

static int ReportBug(CurationOutcome outcome)
{
    Console.Error.WriteLine("BUG: a batch that riktig-py accepted breaks the project's CI. The entry is kept, because it reproduces the bug.");
    return Report(outcome, 3);
}
