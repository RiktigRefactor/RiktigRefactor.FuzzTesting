using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>
/// Picks random candidate refactorings in a project: renames at random names, with fresh new names,
/// and Extract IIFE on random runs of 1 to <see cref="MaxStatementsPerExtraction"/> sibling statements.
/// The same seed and the same files give the same candidates.
/// </summary>
public class CandidateGenerator
{
    public const int MaxStatementsPerExtraction = 3;

    /// <summary>Statements that continue the compound statement before them, so an extraction can't start there.</summary>
    static readonly HashSet<string> ContinuationKeywords = ["elif", "else", "except", "finally"];

    readonly Random _random;
    readonly List<(string File, PythonIdentifier Identifier)> _renameTargets = [];
    readonly List<(string File, IReadOnlyList<PythonStatement> Statements, int Index)> _extractionStarts = [];
    readonly FreshNameGenerator _freshNames;

    public CandidateGenerator(IEnumerable<PythonSourceFile> files, int seed)
    {
        this._random = new Random(seed);
        var namesInUse = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files.OrderBy(file => file.Path, StringComparer.Ordinal))
        {
            var scanned = PythonSourceScanner.Scan(file.Text);
            namesInUse.UnionWith(scanned.Identifiers.Select(identifier => identifier.Name));
            this._renameTargets.AddRange(scanned.Identifiers.Where(IsWorthRenaming).Select(identifier => (file.Path, identifier)));
            for (var index = 0; index < scanned.Statements.Count; index++)
            {
                if (CanStartExtraction(scanned.Statements, index))
                {
                    this._extractionStarts.Add((file.Path, scanned.Statements, index));
                }
            }
        }

        this._freshNames = new FreshNameGenerator(this._random, namesInUse);
    }

    /// <summary>Distinct candidates, endlessly, until <paramref name="maxConsecutiveRepeats"/> picks in a row repeat earlier ones.</summary>
    public IEnumerable<RefactoringAction> Candidates(int maxConsecutiveRepeats = 1000)
    {
        if (this._renameTargets.Count == 0 && this._extractionStarts.Count == 0)
        {
            yield break;
        }

        var pickedLocations = new HashSet<(string Refactoring, Location Location)>();
        var consecutiveRepeats = 0;
        while (consecutiveRepeats < maxConsecutiveRepeats)
        {
            var candidate = this.PickRename() ?? this.PickExtraction();
            if (!pickedLocations.Add((candidate.Refactoring, candidate.Location)))
            {
                consecutiveRepeats++;
                continue;
            }

            consecutiveRepeats = 0;
            yield return candidate;
        }
    }

    /// <summary>Whether the name is not a special name like <c>__init__</c>, whose renames are refused.</summary>
    static bool IsWorthRenaming(PythonIdentifier identifier)
    {
        var name = identifier.Name;
        return !(name.Length > 4 && name.StartsWith("__", StringComparison.Ordinal) && name.EndsWith("__", StringComparison.Ordinal));
    }

    static bool CanStartExtraction(IReadOnlyList<PythonStatement> statements, int index)
    {
        return !IsContinuation(statements, index);
    }

    /// <summary>Whether the statement belongs to the compound statement before it: an <c>else</c> and the like, or a decorated definition.</summary>
    static bool IsContinuation(IReadOnlyList<PythonStatement> statements, int index)
    {
        var statement = statements[index];
        if (ContinuationKeywords.Contains(statement.FirstToken))
        {
            return true;
        }

        return index > 0 && statements[index - 1].FirstToken == "@" && statements[index - 1].IndentWidth == statement.IndentWidth;
    }

    static Location ExtractionRange(string file, IReadOnlyList<PythonStatement> statements, int startIndex, int siblingCount)
    {
        var baseIndent = statements[startIndex].IndentWidth;
        var siblingsTaken = 0;
        var lastIndex = startIndex;
        for (var index = startIndex; index < statements.Count; index++)
        {
            var statement = statements[index];
            if (statement.IndentWidth < baseIndent)
            {
                break;
            }

            var startsSibling = statement.IndentWidth == baseIndent && !IsContinuation(statements, index);
            if (startsSibling && siblingsTaken == siblingCount)
            {
                break;
            }

            if (startsSibling)
            {
                siblingsTaken++;
            }

            lastIndex = index;
        }

        return new Location(file, statements[startIndex].Start, statements[lastIndex].End);
    }

    /// <summary>A rename half of the time, or always when there is nothing to extract; otherwise null.</summary>
    RefactoringAction? PickRename()
    {
        var wantsRename = this._extractionStarts.Count == 0 || (this._renameTargets.Count > 0 && this._random.Next(2) == 0);
        if (!wantsRename)
        {
            return null;
        }

        var (file, identifier) = this._renameTargets[this._random.Next(this._renameTargets.Count)];
        var newName = this._freshNames.NewNameFor(identifier.Name);
        return new RefactoringAction("rename", new Location(file, identifier.Start, identifier.Start), new JsonObject { ["newName"] = newName });
    }

    RefactoringAction PickExtraction()
    {
        var (file, statements, index) = this._extractionStarts[this._random.Next(this._extractionStarts.Count)];
        var siblingCount = this._random.Next(1, MaxStatementsPerExtraction + 1);
        return new RefactoringAction("extract-iife", ExtractionRange(file, statements, index, siblingCount), []);
    }
}
