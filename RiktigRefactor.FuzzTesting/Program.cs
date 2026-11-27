using System.CommandLine;
using RiktigRefactor.FuzzTesting.Corpus;

var corpusDirectoryArgument = new Argument<string>("corpus-directory") { Description = "The directory that holds the corpus entries." };
var validateCommand = new Command("validate", "Check that every corpus entry is valid.") { corpusDirectoryArgument };
validateCommand.SetAction(parseResult => Validate(parseResult.GetRequiredValue(corpusDirectoryArgument)));

var rootCommand = new RootCommand("Tests the RiktigRefactor tools on real open-source projects.") { validateCommand };
return rootCommand.Parse(args).Invoke();

static int Validate(string corpusDirectory)
{
    var entries = CorpusLoader.LoadDirectory(corpusDirectory);
    Console.WriteLine($"{entries.Count} corpus entries are valid.");
    return 0;
}
