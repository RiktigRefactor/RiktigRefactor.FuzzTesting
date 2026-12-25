using System.CommandLine;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;
using RiktigRefactor.FuzzTesting.ExternalTools;
using RiktigRefactor.FuzzTesting.Local;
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
var pythonOption = new Option<string>("--python") { Description = "The Python that finds places to try refactorings; it must understand the project's syntax.", DefaultValueFactory = _ => OperatingSystem.IsWindows() ? "python" : "python3" };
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

var languageOption = new Option<string>("--language") { Description = "The language of the checkout: csharp, python, typescript or java.", Required = true };
languageOption.AcceptOnlyFromAmong("csharp", "python", "typescript", "java");
var checkoutOption = new Option<string>("--checkout") { Description = "The git repository to test; its HEAD is cloned, so it is not changed.", Required = true };
var toolOption = new Option<string>("--tool") { Description = "The riktig-cs or riktig-py executable, riktig-ts's cli.js, or riktig-java's jar.", Required = true };
var toolCommitOption = new Option<string?>("--tool-commit") { Description = "The commit that the tool was built from, for the report." };
var workspaceOption = new Option<string>("--workspace") { Description = "What the tool loads, relative to the checkout: the .sln, .slnx or .csproj for C#, the tsconfig.json for TypeScript, or the source directory for Java.", DefaultValueFactory = _ => "." };
var nodeOption = new Option<string>("--node") { Description = "The Node.js that runs riktig-ts and finds places to try refactorings.", DefaultValueFactory = _ => "node" };
var javaOption = new Option<string>("--java") { Description = "The java that runs riktig-java and finds places to try refactorings; it must be Java 25.", DefaultValueFactory = _ => "java" };
var testOption = new Option<string>("--test") { Description = "The command line that builds and tests the project, run in the clone.", Required = true };
var setupOption = new Option<string?>("--setup") { Description = "A command line run once in the clone before the tests." };
var testTimeoutOption = new Option<int>("--test-timeout") { Description = "How many seconds one run of the setup or the tests may take.", DefaultValueFactory = _ => 900 };
var localSeedOption = new Option<int>("--seed") { Description = "The seed for picking refactorings; the same seed, checkout and tool repeat a run. The default is random.", DefaultValueFactory = _ => Random.Shared.Next() };
var countOption = new Option<int>("--count") { Description = "How many refactorings to apply.", DefaultValueFactory = _ => 20 };
var maxTriesOption = new Option<int>("--max-tries") { Description = "How many candidates to try at most, refused ones included.", DefaultValueFactory = _ => 200 };
var refactoringOption = new Option<string[]>("--refactoring") { Description = "A refactoring to try; repeat for several. The default is all of them." };
var roundTripOption = new Option<bool>("--round-trip") { Description = "C# only: apply Make Method Static, each followed by Convert Static Method to Instance Method." };
var minutesOption = new Option<int?>("--minutes") { Description = "How long the run may take: it stops applying in time to test the result. The default is no limit." };
var skipVisibleOutsideOption = new Option<bool>("--skip-visible-outside-workspace") { Description = "Leave out changes that warn visible-outside-workspace, when tests use the code from outside the workspace. Not for Python." };
var skipFrameworkOption = new Option<bool>("--skip-framework-may-use") { Description = "C# only: leave out changes that warn framework-may-use, which riktig-cs may make and break tests that a framework finds." };
var outputOption = new Option<string?>("--output") { Description = "The directory for the clone and report.json. The default is a new temporary directory." };
var localCommand = new Command("local", "Apply random refactorings to a clone of a checkout, and run the project's tests before and after. Needs no fork or token.")
{
    languageOption, checkoutOption, toolOption, toolCommitOption, workspaceOption, testOption, setupOption, testTimeoutOption, localSeedOption, countOption, maxTriesOption, refactoringOption, roundTripOption, pythonOption, nodeOption, javaOption, skipVisibleOutsideOption, minutesOption, skipFrameworkOption, outputOption,
};
localCommand.Validators.Add(result =>
{
    if (result.GetValue(roundTripOption) && result.GetValue(languageOption) != "csharp")
    {
        result.AddError("--round-trip is for C# only: Convert Static Method to Instance Method does not accept the @staticmethod that Make Method Static gives in Python.");
    }
});
localCommand.Validators.Add(result =>
{
    if (result.GetValue(skipVisibleOutsideOption) && result.GetValue(languageOption) == "python")
    {
        result.AddError("--skip-visible-outside-workspace is not for Python, where the workspace is the whole checkout.");
    }
});
localCommand.SetAction((parseResult, cancellationToken) =>
{
    var request = new LocalRequest(
        parseResult.GetRequiredValue(checkoutOption),
        Path.GetFullPath(parseResult.GetValue(outputOption) ?? Directory.CreateTempSubdirectory("riktig-fuzz-").FullName),
        parseResult.GetValue(setupOption),
        parseResult.GetRequiredValue(testOption),
        TimeSpan.FromSeconds(parseResult.GetValue(testTimeoutOption)),
        parseResult.GetValue(localSeedOption),
        parseResult.GetValue(countOption),
        parseResult.GetValue(maxTriesOption),
        parseResult.GetValue(refactoringOption) ?? [],
        parseResult.GetValue(roundTripOption),
        parseResult.GetValue(minutesOption) is { } minutes ? TimeSpan.FromMinutes(minutes) : null);
    var language = parseResult.GetRequiredValue(languageOption);
    var toolPath = Path.GetFullPath(parseResult.GetRequiredValue(toolOption));
    var timeLimit = TimeSpan.FromMinutes(3);
    var workspace = parseResult.GetRequiredValue(workspaceOption);
    List<string> skippedWarnings = [];
    if (parseResult.GetValue(skipVisibleOutsideOption))
    {
        skippedWarnings.Add("visible-outside-workspace");
    }

    if (parseResult.GetValue(skipFrameworkOption))
    {
        skippedWarnings.Add("framework-may-use");
    }

    var (tool, candidates) = language switch
    {
        "csharp" => (new CommandLineTool("riktig-cs", toolPath, [], workspace, timeLimit, skippedWarnings), new CSharpCandidateSource(workspace)),
        "typescript" => TypeScript(toolPath, parseResult.GetRequiredValue(nodeOption), workspace, timeLimit, skippedWarnings),
        "java" => Java(toolPath, parseResult.GetRequiredValue(javaOption), workspace, timeLimit, skippedWarnings),
        _ => (new RiktigPyTool(toolPath, timeLimit), new PythonCandidateSource(new RefactoringSiteFinder(parseResult.GetRequiredValue(pythonOption)))),
    };
    return Local(language, request, tool, candidates, parseResult.GetValue(toolCommitOption), cancellationToken);
});

var rootCommand = new RootCommand("Tests the RiktigRefactor tools on real open-source projects.") { validateCommand, curateCommand, runCommand, localCommand };
return await rootCommand.Parse(args).InvokeAsync();

static (IRefactoringTool Tool, ICandidateSource Candidates) TypeScript(string toolPath, string node, string workspace, TimeSpan timeLimit, IReadOnlyList<string> skippedWarnings)
{
    var tsconfig = workspace.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? workspace : Path.Combine(workspace, "tsconfig.json");
    var directory = Path.GetDirectoryName(tsconfig) is { Length: > 0 } parent ? parent : ".";
    return (
        new CommandLineTool("riktig-ts", node, [toolPath], tsconfig, timeLimit, skippedWarnings),
        new ScriptCandidateSource(node, "find_typescript_sites.js", directory, ["*.ts", "*.tsx", "*.mts", "*.cts"], [Path.GetFileName(tsconfig), toolPath]));
}

static (IRefactoringTool Tool, ICandidateSource Candidates) Java(string toolPath, string java, string workspace, TimeSpan timeLimit, IReadOnlyList<string> skippedWarnings) => (
    new CommandLineTool("riktig-java", java, ["-jar", toolPath], workspace, timeLimit, skippedWarnings),
    new ScriptCandidateSource(java, "FindJavaSites.java", workspace, ["*.java"], []));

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

static async Task<int> Local(string language, LocalRequest request, IRefactoringTool tool, ICandidateSource candidates, string? toolCommit, CancellationToken cancellationToken)
{
    var reportPath = Path.Combine(request.WorkDirectory, "report.json");
    Directory.CreateDirectory(request.WorkDirectory);
    LocalReport ReportOf(LocalOutcome outcome) => new(language, request.Seed, toolCommit, outcome);
    var runner = new LocalRunner(tool, candidates, new ShellCommand(), Console.Error, outcome => ReportOf(outcome).WriteAsync(reportPath, cancellationToken));
    var report = ReportOf(await runner.RunAsync(request, cancellationToken));
    await report.WriteAsync(reportPath, cancellationToken);
    Console.Write(report.ToText());
    Console.WriteLine($"Wrote {reportPath}");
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
