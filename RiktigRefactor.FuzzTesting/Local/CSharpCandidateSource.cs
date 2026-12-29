using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using RiktigRefactor.FuzzTesting.Corpus;
using RiktigRefactor.FuzzTesting.Curation;
using RiktigRefactor.FuzzTesting.ExternalTools;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>Finds candidates by the syntax of the tracked C# files; the tool decides which of them it accepts.</summary>
/// <param name="workspace">What riktig-cs loads; files outside it are not offered.</param>
public partial class CSharpCandidateSource(string workspace = ".") : ICandidateSource
{
    const int MaxStatementsPerExtraction = 3;

    public async Task<IReadOnlyList<RefactoringAction>> FindAsync(string checkout, int seed, CancellationToken cancellationToken)
    {
        var files = new List<(string Path, string Text)>();
        var tracked = await Git.ListTrackedFilesAsync(checkout, "*.cs", cancellationToken);
        foreach (var path in CSharpWorkspace.FilesIn(checkout, workspace, tracked))
        {
            if (!IsGenerated(path))
            {
                files.Add((path, await File.ReadAllTextAsync(Path.Combine(checkout, path), cancellationToken)));
            }
        }

        return Find(files, seed, path => CSharpWorkspace.ProjectDirectoryOf(checkout, path));
    }

    /// <param name="projectOf">Names the project of a file; by default all files are in one.</param>
    public static IReadOnlyList<RefactoringAction> Find(IReadOnlyList<(string Path, string Text)> files, int seed, Func<string, string>? projectOf = null)
    {
        projectOf ??= _ => string.Empty;
        var random = new Random(seed);
        var trees = files.Select(file => (file.Path, Tree: CSharpSyntaxTree.ParseText(file.Text))).ToList();
        var namesInUse = trees.SelectMany(file => file.Tree.GetRoot().DescendantTokens()).Where(token => token.IsKind(SyntaxKind.IdentifierToken)).Select(token => token.ValueText);
        var names = new FreshNameGenerator(random, namesInUse);
        // A member can move only to a type of its own project, and not to a generic one.
        var targets = trees.ToLookup(
            file => projectOf(file.Path),
            file => file.Tree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>()
                .Where(type => type is ClassDeclarationSyntax or StructDeclarationSyntax or RecordDeclarationSyntax && type.TypeParameterList is null)
                .Select(type => (Name: QualifiedName(type), IsStatic: type.Modifiers.Any(SyntaxKind.StaticKeyword))));
        var sites = new List<RefactoringAction>();
        foreach (var (path, tree) in trees)
        {
            var file = new SourceFile(path, tree.GetText(), sites, names, random);
            // The parts of a partial class need not all say that it is static.
            var projectTargets = targets[projectOf(path)].SelectMany(types => types).GroupBy(type => type.Name, StringComparer.Ordinal).Select(parts => (Name: parts.Key, IsStatic: parts.Any(part => part.IsStatic))).ToList();
            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                file.Add(node, projectTargets);
            }

            file.AddComments(tree.GetRoot());
        }

        return sites;
    }

    static bool IsGenerated(string path) => path.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".Designer.cs", StringComparison.OrdinalIgnoreCase)
        || path.Split('/').Any(part => part is "obj" or "bin");

    /// <summary>The commonest comments that a tool or the compiler reads; each is a comment of its own. riktig-cs knows more.</summary>
    [GeneratedRegex("NOSONAR|ReSharper|noinspection|csharpier-|clang-format|begin-snippet|end-snippet|auto-?generated", RegexOptions.IgnoreCase)]
    private static partial Regex CommentReadByAToolPattern();

    static string QualifiedName(TypeDeclarationSyntax type) => string.Join('.', type.AncestorsAndSelf()
        .Select(node => node switch
        {
            BaseNamespaceDeclarationSyntax space => space.Name.ToString(),
            TypeDeclarationSyntax outer => outer.Identifier.Text,
            _ => null,
        })
        .OfType<string>()
        .Reverse());

    class SourceFile(string path, SourceText text, List<RefactoringAction> sites, FreshNameGenerator names, Random random)
    {
        public void Add(SyntaxNode node, IReadOnlyList<(string Name, bool IsStatic)> targets)
        {
            switch (node)
            {
                case MethodDeclarationSyntax method:
                    AddMethod(method, targets);
                    break;
                case BlockSyntax block:
                    AddStatementRuns(block);
                    break;
                case StatementSyntax or UsingDirectiveSyntax:
                    AddStatement(node);
                    break;
                case VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax field } variable when IsStatic(field.Modifiers):
                    MoveStaticMember(variable.Identifier, field, targets);
                    break;
                case PropertyDeclarationSyntax property when IsStatic(property.Modifiers):
                    MoveStaticMember(property.Identifier, property, targets);
                    break;
                case VariableDeclaratorSyntax { Parent.Parent: LocalDeclarationStatementSyntax } local:
                    AddLocal(local);
                    break;
                case ExpressionSyntax expression:
                    AddExpression(expression);
                    break;
                case ParameterSyntax parameter:
                    AtCursor("replace-parameter-with-value", parameter.Identifier);
                    Rename(parameter.Identifier);
                    break;
                case BaseTypeDeclarationSyntax type:
                    Rename(type.Identifier);
                    break;
                default:
                    break;
            }
        }

        /// <summary>
        /// Each whole comment: a block comment, or all <c>//</c> comments, or all <c>///</c> comments, on consecutive lines that start in the same column,
        /// where only the first may have code before it.
        /// </summary>
        public void AddComments(SyntaxNode root)
        {
            var comments = new List<(TextSpan Span, SyntaxKind Kind)>();
            foreach (var trivia in root.DescendantTrivia())
            {
                if (!IsComment(trivia))
                {
                    continue;
                }

                // The span of a documentation comment leaves out its first ///, and its full span ends with a line break.
                var span = new TextSpan(trivia.FullSpan.Start, trivia.ToFullString().TrimEnd().Length);
                if (comments.Count > 0 && ContinuesRun(comments[^1], span, trivia.Kind()))
                {
                    comments[^1] = (TextSpan.FromBounds(comments[^1].Span.Start, span.End), trivia.Kind());
                }
                else
                {
                    comments.Add((span, trivia.Kind()));
                }
            }

            foreach (var (span, kind) in comments)
            {
                Over("change-comment", span, new JsonObject { ["newText"] = NewComment(kind) });
                Over("remove-comment", span);
            }
        }

        static bool IsComment(SyntaxTrivia trivia) => trivia.Kind() is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.MultiLineCommentTrivia
            or SyntaxKind.SingleLineDocumentationCommentTrivia or SyntaxKind.MultiLineDocumentationCommentTrivia;

        bool ContinuesRun((TextSpan Span, SyntaxKind Kind) run, TextSpan next, SyntaxKind kind)
        {
            var last = text.Lines.GetLinePosition(run.Span.End);
            var start = text.Lines.GetLinePosition(next.Start);
            return kind == run.Kind && kind is SyntaxKind.SingleLineCommentTrivia or SyntaxKind.SingleLineDocumentationCommentTrivia
                && start.Line == last.Line + 1
                && start.Character == text.Lines.GetLinePosition(run.Span.Start).Character
                && string.IsNullOrWhiteSpace(text.ToString(TextSpan.FromBounds(text.Lines[start.Line].Start, next.Start)))
                && !IsReadByATool(run.Span) && !IsReadByATool(next);
        }

        bool IsReadByATool(TextSpan comment) => CommentReadByAToolPattern().IsMatch(text.ToString(comment));

        string NewComment(SyntaxKind kind) => kind switch
        {
            SyntaxKind.SingleLineDocumentationCommentTrivia => $"/// <summary>{names.NewNameFor("Value")}</summary>",
            SyntaxKind.MultiLineCommentTrivia => $"/* {names.NewNameFor("Value")} */",
            SyntaxKind.MultiLineDocumentationCommentTrivia => $"/** <summary>{names.NewNameFor("Value")}</summary> */",
            _ => names.NewComment("//"),
        };

        static bool IsStatic(SyntaxTokenList modifiers) => modifiers.Any(SyntaxKind.StaticKeyword) || modifiers.Any(SyntaxKind.ConstKeyword);

        // Half of the moves go to a new class, because few existing classes can take a given member.
        void MoveStaticMember(SyntaxToken identifier, SyntaxNode member, IReadOnlyList<(string Name, bool IsStatic)> targets)
        {
            var options = new JsonObject { ["widenAccessibility"] = true };
            var declaring = member.Ancestors().OfType<TypeDeclarationSyntax>().Select(QualifiedName).FirstOrDefault();
            // An extension method can live in a static class only.
            var isExtension = member is MethodDeclarationSyntax { ParameterList.Parameters: [var first, ..] } && first.Modifiers.Any(SyntaxKind.ThisKeyword);
            var others = targets.Where(target => target.Name != declaring && (target.IsStatic || !isExtension)).Select(target => target.Name).ToList();
            if (others.Count == 0 || random.Next(2) == 0)
            {
                var spaces = member.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Reverse().Select(space => space.Name.ToString());
                options["target"] = string.Join('.', spaces.Append(names.NewNameFor("Value")));
                options["createTarget"] = true;
            }
            else
            {
                options["target"] = others[random.Next(others.Count)];
            }

            AtCursor("move-static-member", identifier, options);
        }

        void AddMethod(MethodDeclarationSyntax method, IReadOnlyList<(string Name, bool IsStatic)> targets)
        {
            Rename(method.Identifier);
            var parameters = method.ParameterList.Parameters.Select(parameter => parameter.Identifier.Text).ToList();
            if (method.Modifiers.Any(SyntaxKind.StaticKeyword))
            {
                foreach (var parameter in parameters)
                {
                    AtCursor("convert-to-instance-method", method.Identifier, new JsonObject { ["receiver"] = parameter });
                }

                MoveStaticMember(method.Identifier, method, targets);
            }
            else
            {
                AtCursor("make-method-static", method.Identifier);
            }

            if (parameters.Count >= 2)
            {
                var reordered = new JsonArray([.. parameters.AsEnumerable().Reverse().Select(name => JsonValue.Create(name))]);
                AtCursor("reorder-parameters", method.Identifier, new JsonObject { ["parameters"] = reordered });
                var grouped = new JsonArray([.. parameters.Take(2).Select(name => JsonValue.Create(name))]);
                AtCursor("extract-object-from-arguments", method.Identifier, new JsonObject { ["parameters"] = grouped, ["typeName"] = names.NewNameFor("Value") });
            }
        }

        void AddStatementRuns(BlockSyntax block)
        {
            for (var first = 0; first < block.Statements.Count; first++)
            {
                var last = Math.Min(block.Statements.Count - 1, first + random.Next(MaxStatementsPerExtraction));
                var span = TextSpan.FromBounds(block.Statements[first].SpanStart, block.Statements[last].Span.End);
                Over("extract-method", span, new JsonObject { ["newName"] = names.NewNameFor("Value") });
                Over("extract-iife", span);
            }
        }

        void AddStatement(SyntaxNode node)
        {
            switch (node)
            {
                case IfStatementSyntax ifStatement:
                    AtCursor("introduce-guard-clause", ifStatement.IfKeyword);
                    AtCursor("split-and-condition", ifStatement.IfKeyword);
                    AtCursor("join-nested-ifs", ifStatement.IfKeyword);
                    AtCursor("chain-exclusive-ifs", ifStatement.IfKeyword);
                    AtCursor("consolidate-duplicate-conditional-fragments", ifStatement.IfKeyword);
                    AtCursor("return-from-each-branch", ifStatement.IfKeyword);
                    break;
                case ForStatementSyntax or ForEachStatementSyntax:
                    AtCursor("unroll-loop", node.GetFirstToken());
                    break;
                case UsingDirectiveSyntax:
                    AtCursor("remove-unused-using", node.GetFirstToken());
                    break;
                default:
                    break;
            }

            if (node.Parent is BlockSyntax block && node is StatementSyntax statement && block.Statements.IndexOf(statement) is var index and > 0 && block.Statements[index - 1] is IfStatementSyntax)
            {
                AtCursor("move-statement-into-branches", node.GetFirstToken());
            }
        }

        void AddLocal(VariableDeclaratorSyntax local)
        {
            AtCursor("inline-variable", local.Identifier);
            AtCursor("remove-dead-assignment", local.Identifier);
            Rename(local.Identifier);
        }

        void AddExpression(ExpressionSyntax expression)
        {
            switch (expression)
            {
                case LiteralExpressionSyntax:
                    Over("extract-constant", expression.Span, new JsonObject { ["newName"] = names.NewNameFor("Value") });
                    break;
                case InvocationExpressionSyntax invocation:
                    var called = invocation.Expression is MemberAccessExpressionSyntax member ? member.Name : invocation.Expression;
                    AtCursor("inline-function", called.GetFirstToken());
                    OverExpression(expression);
                    break;
                case BinaryExpressionSyntax or MemberAccessExpressionSyntax or ElementAccessExpressionSyntax or ObjectCreationExpressionSyntax or ConditionalExpressionSyntax:
                    OverExpression(expression);
                    break;
                default:
                    break;
            }
        }

        void OverExpression(ExpressionSyntax expression)
        {
            Over("extract-variable", expression.Span, new JsonObject { ["newName"] = CamelCase(names.NewNameFor("Value")) });
            Over("extract-iife", expression.Span);
        }

        void Rename(SyntaxToken identifier)
        {
            var name = names.NewNameFor("Value");

            // Keep the case of the old name's first letter, so that a project's naming analyzers still pass.
            AtCursor("rename", identifier, new JsonObject { ["newName"] = char.IsUpper(identifier.ValueText.TrimStart('_').FirstOrDefault()) ? name : CamelCase(name) });
        }

        static string CamelCase(string name) => char.ToLowerInvariant(name[0]) + name[1..];

        void AtCursor(string refactoring, SyntaxToken token, JsonObject? options = null)
        {
            var position = ProtocolPosition(token.SpanStart);
            sites.Add(new RefactoringAction(refactoring, new Corpus.Location(path, position, position), options ?? []));
        }

        void Over(string refactoring, TextSpan span, JsonObject? options = null) => sites.Add(new RefactoringAction(refactoring, new Corpus.Location(path, ProtocolPosition(span.Start), ProtocolPosition(span.End)), options ?? []));

        /// <summary>A protocol position counts Unicode scalar values, not UTF-16 code units.</summary>
        Position ProtocolPosition(int offset)
        {
            var line = text.Lines.GetLineFromPosition(offset);
            var before = text.ToString(TextSpan.FromBounds(line.Start, offset));
            return new Position(line.LineNumber + 1, before.EnumerateRunes().Count() + 1);
        }
    }
}
