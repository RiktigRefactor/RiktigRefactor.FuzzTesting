using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Local;

/// <summary>Finds the Convert Static Method to Instance Method request that undoes a Make Method Static in C#.</summary>
public static class RoundTripInverse
{
    /// <param name="before">The text of the file that Make Method Static was asked about, before it ran.</param>
    /// <param name="after">The same file's text afterwards.</param>
    /// <returns>The request, or null for a form that Convert Static Method to Instance Method does not accept, such as a <c>ref</c> or <c>in</c> receiver.</returns>
    public static RefactoringAction? Of(RefactoringAction makeStatic, string before, string after)
    {
        var (beforeText, original) = Methods(before);
        var offset = Offset(beforeText, makeStatic.Location.Start);
        var index = original.FindIndex(method => method.Identifier.SpanStart == offset);
        if (index < 0)
        {
            return null;
        }

        var name = original[index].Identifier.ValueText;
        var ordinal = original.Take(index).Count(method => Key(method) == Key(original[index]));
        var (afterText, changed) = Methods(after);
        var converted = changed.Where(method => Key(method) == Key(original[index])).ElementAtOrDefault(ordinal);
        if (converted is null || !converted.Modifiers.Any(SyntaxKind.StaticKeyword) || converted.ParameterList.Parameters.FirstOrDefault() is not { } receiver)
        {
            throw new InvalidOperationException($"Make Method Static left no static method {name} with a receiver parameter.");
        }

        if (receiver.Modifiers.Any(SyntaxKind.RefKeyword) || receiver.Modifiers.Any(SyntaxKind.InKeyword))
        {
            return null;
        }

        var position = ProtocolPosition(afterText, converted.Identifier.SpanStart);
        return new RefactoringAction("convert-to-instance-method", new Corpus.Location(makeStatic.Location.File, position, position), new JsonObject { ["receiver"] = receiver.Identifier.ValueText });
    }

    /// <summary>Names the method at <paramref name="position"/> in a way that edits elsewhere don't change, or returns null when there is none.</summary>
    public static string? MethodAt(Position position, string source)
    {
        var (text, methods) = Methods(source);
        var offset = Offset(text, position);
        var index = methods.FindIndex(method => method.Identifier.SpanStart == offset);
        if (index < 0)
        {
            return null;
        }

        var (type, name) = Key(methods[index]);
        var ordinal = methods.Take(index).Count(method => Key(method) == (type, name));
        return $"{type}.{name}#{ordinal}";
    }

    static (string Type, string Name) Key(MethodDeclarationSyntax method) => ((method.Parent as TypeDeclarationSyntax)?.Identifier.ValueText ?? string.Empty, method.Identifier.ValueText);

    static (SourceText Text, List<MethodDeclarationSyntax> Methods) Methods(string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source);
        return (tree.GetText(), [.. tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()]);
    }

    static int Offset(SourceText text, Position position)
    {
        var line = text.Lines[position.Line - 1];
        var offset = line.Start;
        foreach (var rune in line.ToString().EnumerateRunes().Take(position.Column - 1))
        {
            offset += rune.Utf16SequenceLength;
        }

        return offset;
    }

    static Position ProtocolPosition(SourceText text, int offset)
    {
        var line = text.Lines.GetLineFromPosition(offset);
        return new Position(line.LineNumber + 1, text.ToString(TextSpan.FromBounds(line.Start, offset)).EnumerateRunes().Count() + 1);
    }
}
