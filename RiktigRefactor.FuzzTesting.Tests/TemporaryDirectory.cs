namespace RiktigRefactor.FuzzTesting.Tests;

public class TemporaryDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("riktig-fuzz-test-").FullName.Replace('\\', '/');

    public void Dispose()
    {
        foreach (var file in Directory.EnumerateFiles(this.Path, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(this.Path, recursive: true);
        GC.SuppressFinalize(this);
    }
}
