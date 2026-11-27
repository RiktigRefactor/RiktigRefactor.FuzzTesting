namespace RiktigRefactor.FuzzTesting.Tests;

public class TemporaryDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("riktig-fuzz-test-").FullName.Replace('\\', '/');

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Path, recursive: true);
        GC.SuppressFinalize(this);
    }
}
