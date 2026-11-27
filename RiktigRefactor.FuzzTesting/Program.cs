using RiktigRefactor.FuzzTesting.Corpus;

if (args is ["validate", var corpusDirectory])
{
    var entries = CorpusLoader.LoadDirectory(corpusDirectory);
    Console.WriteLine($"{entries.Count} corpus entries are valid.");
    return 0;
}

Console.Error.WriteLine("usage: riktig-fuzz validate <corpus-directory>");
return 2;
