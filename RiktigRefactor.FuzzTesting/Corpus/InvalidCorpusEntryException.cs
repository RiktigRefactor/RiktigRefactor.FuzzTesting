namespace RiktigRefactor.FuzzTesting.Corpus;

public class InvalidCorpusEntryException(string message, Exception? innerException = null)
    : Exception(message, innerException);
