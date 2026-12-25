using RiktigRefactor.FuzzTesting.Local;

namespace RiktigRefactor.FuzzTesting.Tests;

public class CSharpWorkspaceTests : IDisposable
{
    static readonly string[] Sources = ["App/Program.cs", "Lib/Deep/Helper.cs", "Other/Window.cs"];

    readonly string _checkout = Directory.CreateTempSubdirectory("riktig-fuzz-test-").FullName;

    public CSharpWorkspaceTests()
    {
        Write("App/App.csproj", """<Project><ItemGroup><ProjectReference Include="..\\Lib\\Lib.csproj" /></ItemGroup></Project>""");
        Write("Lib/Lib.csproj", "<Project />");
        Write("Other/Other.csproj", "<Project />");
    }

    [Fact]
    public void HoldsTheFilesOfAProjectAndOfTheProjectsItReferences() => Assert.Equal(["App/Program.cs", "Lib/Deep/Helper.cs"], CSharpWorkspace.FilesIn(this._checkout, "App/App.csproj", Sources));

    [Fact]
    public void HoldsTheFilesOfTheProjectsThatASolutionXmlLists()
    {
        Write("All.slnx", """<Solution><Folder Name="/x/"><Project Path="Other/Other.csproj" /></Folder></Solution>""");

        Assert.Equal(["Other/Window.cs"], CSharpWorkspace.FilesIn(this._checkout, "All.slnx", Sources));
    }

    [Fact]
    public void HoldsTheFilesOfTheProjectsThatASolutionLists()
    {
        Write("All.sln", """Project("{FAE04EC0}") = "Other", "Other\\Other.csproj", "{1}" """);

        Assert.Equal(["Other/Window.cs"], CSharpWorkspace.FilesIn(this._checkout, "All.sln", Sources));
    }

    public void Dispose()
    {
        Directory.Delete(this._checkout, recursive: true);
        GC.SuppressFinalize(this);
    }

    void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName($"{this._checkout}/{path}")!);
        File.WriteAllText($"{this._checkout}/{path}", text);
    }
}
