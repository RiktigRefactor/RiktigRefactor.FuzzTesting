using System.Text;
using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>Turns a protocol request into the command-line arguments of a tool that has no batch command, such as <c>riktig-cs</c>.</summary>
public static class ToolArguments
{
    /// <param name="optionFlags">The flags that the tool's help lists for the refactoring.</param>
    public static IReadOnlyList<string> For(string workspace, RefactoringAction action, IReadOnlySet<string> optionFlags)
    {
        var (file, start, end) = action.Location;
        List<string> arguments = [action.Refactoring, "--workspace", workspace, "--file", file];
        if (optionFlags.Contains("--from"))
        {
            arguments.AddRange(["--from", Text(start), "--to", Text(end)]);
        }
        else if (optionFlags.Contains("--range"))
        {
            arguments.AddRange(["--range", $"{Text(start)}-{Text(end)}"]);
        }
        else
        {
            arguments.AddRange(["--at", Text(start)]);
        }

        foreach (var (name, value) in action.Options)
        {
            var flag = FlagFor(name);

            // Extract Constant and Extract Variable are renaming their name option to newName; a tool has one or the other.
            if (flag == "--name" && !optionFlags.Contains(flag))
            {
                flag = "--new-name";
            }

            arguments.AddRange([flag, ValueText(value!)]);
        }

        if (optionFlags.Contains("--experimental"))
        {
            arguments.Add("--experimental");
        }

        arguments.AddRange(["--apply", "--json"]);
        return arguments;
    }

    static string Text(Position position) => $"{position.Line}:{position.Column}";

    static string ValueText(JsonNode value) => value is JsonArray list ? string.Join(',', list.Select(item => (string)item!)) : (string)value!;

    static string FlagFor(string optionName)
    {
        var flag = new StringBuilder("--");
        foreach (var character in optionName)
        {
            if (char.IsUpper(character))
            {
                flag.Append('-');
            }

            flag.Append(char.ToLowerInvariant(character));
        }

        return flag.ToString();
    }
}
