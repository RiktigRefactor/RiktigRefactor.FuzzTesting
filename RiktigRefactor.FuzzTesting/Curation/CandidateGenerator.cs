using System.Text.Json.Nodes;
using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>
/// Picks random candidate refactorings in a project: renames at random names, with fresh new names,
/// Extract Non-capturing Lambda / IIFE and Extract Method, with fresh new names, on random runs of 1 to <see cref="MaxStatementsPerExtraction"/> sibling statements,
/// and the other refactorings at random places among those given. The refactorings take turns.
/// The same seed, files and places give the same candidates.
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

    readonly SortedDictionary<string, List<RefactoringAction>> _sitesByRefactoring = [with(StringComparer.Ordinal)];

    public CandidateGenerator(IEnumerable<PythonSourceFile> files, int seed, IEnumerable<RefactoringAction>? sites = null)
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
        foreach (var group in (sites ?? []).GroupBy(site => site.Refactoring))
        {
            this._sitesByRefactoring[group.Key] = [.. group];
        }
    }

    /// <summary>The refactorings that there is at least one place to try.</summary>
    public IReadOnlyList<string> RefactoringsWithCandidates
    {
        get
        {
            var refactorings = new List<string>();
            if (this._renameTargets.Count > 0)
            {
                refactorings.Add("rename");
            }

            if (this._extractionStarts.Count > 0)
            {
                refactorings.Add("extract-iife");
                refactorings.Add("extract-method");
            }

            refactorings.AddRange(this._sitesByRefactoring.Keys);
            return refactorings;
        }
    }

    /// <summary>
    /// Distinct candidates, one refactoring after another.
    /// A refactoring drops out when its places are used up, or when <paramref name="maxConsecutiveRepeats"/> picks of it in a row repeat earlier ones.
    /// </summary>
    public IEnumerable<RefactoringAction> Candidates(int maxConsecutiveRepeats = 1000)
    {
        var pickedLocations = new HashSet<(string Refactoring, Location Location)>();
        var unpickedSites = this._sitesByRefactoring.ToDictionary(pair => pair.Key, pair => pair.Value.ToList());
        var remaining = RefactoringsWithCandidates.ToList();
        while (remaining.Count > 0)
        {
            foreach (var refactoring in remaining.ToList())
            {
                var candidate = PickUnpicked(refactoring, unpickedSites, pickedLocations, maxConsecutiveRepeats);
                if (candidate is null)
                {
                    remaining.Remove(refactoring);
                    continue;
                }

                yield return candidate;
            }
        }
    }

    RefactoringAction? PickUnpicked(string refactoring, Dictionary<string, List<RefactoringAction>> unpickedSites, HashSet<(string Refactoring, Location Location)> pickedLocations, int maxConsecutiveRepeats)
    {
        for (var repeats = 0; repeats < maxConsecutiveRepeats; repeats++)
        {
            if (unpickedSites.TryGetValue(refactoring, out var sites))
            {
                return TakeSite(sites);
            }

            var candidate = refactoring == "rename" ? PickRename() : PickExtraction(refactoring);
            if (pickedLocations.Add((candidate.Refactoring, candidate.Location)))
            {
                return candidate;
            }
        }

        return null;
    }

    RefactoringAction? TakeSite(List<RefactoringAction> sites)
    {
        if (sites.Count == 0)
        {
            return null;
        }

        var index = this._random.Next(sites.Count);
        var site = sites[index];
        sites.RemoveAt(index);
        return WithFreshNames(site);
    }

    /// <summary>The site with each name or comment option that it leaves null filled in.</summary>
    RefactoringAction WithFreshNames(RefactoringAction site)
    {
        var options = site.Options.DeepClone().AsObject();
        if (options.ContainsKey("newName"))
        {
            // A constant is named in capitals.
            options["newName"] = this._freshNames.NewNameFor(site.Refactoring == "extract-constant" ? "VALUE" : "value");
        }

        if (options.ContainsKey("typeName"))
        {
            options["typeName"] = this._freshNames.NewNameFor("Value");
        }

        if (options.ContainsKey("newText"))
        {
            options["newText"] = this._freshNames.NewComment("#");
        }

        return site with { Options = options };
    }

    /// <summary>Whether the name is not a special name like <c>__init__</c>, whose renames are refused.</summary>
    static bool IsWorthRenaming(PythonIdentifier identifier)
    {
        var name = identifier.Name;
        return !(name.Length > 4 && name.StartsWith("__", StringComparison.Ordinal) && name.EndsWith("__", StringComparison.Ordinal));
    }

    static bool CanStartExtraction(IReadOnlyList<PythonStatement> statements, int index) => !IsContinuation(statements, index);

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

    RefactoringAction PickRename()
    {
        var (file, identifier) = this._renameTargets[this._random.Next(this._renameTargets.Count)];
        var newName = this._freshNames.NewNameFor(identifier.Name);
        return new RefactoringAction("rename", new Location(file, identifier.Start, identifier.Start), new JsonObject { ["newName"] = newName });
    }

    RefactoringAction PickExtraction(string refactoring)
    {
        var (file, statements, index) = this._extractionStarts[this._random.Next(this._extractionStarts.Count)];
        var siblingCount = this._random.Next(1, MaxStatementsPerExtraction + 1);
        var range = ExtractionRange(file, statements, index, siblingCount);
        var options = new JsonObject();
        if (refactoring == "extract-method")
        {
            options["newName"] = this._freshNames.NewNameFor("value");
        }

        return new RefactoringAction(refactoring, range, options);
    }
}
