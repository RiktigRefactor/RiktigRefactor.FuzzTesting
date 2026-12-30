using System.Globalization;
using RiktigRefactor.FuzzTesting.Corpus;

namespace RiktigRefactor.FuzzTesting.Curation;

/// <summary>
/// A tokenizer that is good enough to pick random refactoring targets: it finds names outside comments and strings,
/// and the logical lines of code with their indentation.
/// It treats the expressions inside f-strings as part of the string.
/// </summary>
public class PythonSourceScanner
{
    static readonly HashSet<string> Keywords =
    [
        "False", "None", "True", "and", "as", "assert", "async", "await", "break", "class", "continue", "def", "del",
        "elif", "else", "except", "finally", "for", "from", "global", "if", "import", "in", "is", "lambda", "nonlocal",
        "not", "or", "pass", "raise", "return", "try", "while", "with", "yield",
    ];

    /// <summary>Soft keywords, which are keywords only at the start of a statement.</summary>
    static readonly HashSet<string> StatementSoftKeywords = ["match", "case", "type"];

    static readonly HashSet<string> StringPrefixes =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "r", "u", "b", "f", "t", "br", "rb", "fr", "rf", "tr", "rt",
    ];

    readonly string _source;
    readonly List<PythonIdentifier> _identifiers = [];
    readonly List<PythonStatement> _statements = [];
    int _index;
    int _line = 1;
    int _column = 1;
    int _bracketDepth;
    bool _continuesOnNextLine;
    bool _atLineStart = true;
    PendingStatement? _statement;
    Position _lastTokenEnd = new(1, 1);

    PythonSourceScanner(string source)
    {
        this._source = source;
    }

    bool AtEnd => this._index >= this._source.Length;

    char Current => this._source[this._index];

    public static ScannedPythonSource Scan(string source)
    {
        var scanner = new PythonSourceScanner(source);
        scanner.ScanAll();
        return new ScannedPythonSource(scanner._identifiers, scanner._statements);
    }

    static bool IsIdentifierStart(char c) => c == '_' || char.IsLetter(c);

    static bool IsIdentifierPart(char c)
    {
        var isMarkOrConnector = char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.ConnectorPunctuation;
        return IsIdentifierStart(c) || char.IsDigit(c) || isMarkOrConnector;
    }

    static bool IsQuote(char c) => c is '\'' or '"';

    void ScanAll()
    {
        while (!AtEnd)
        {
            if (this._atLineStart)
            {
                ScanLineStart();
                continue;
            }

            ScanNext();
        }

        EndStatement();
    }

    void ScanLineStart()
    {
        this._atLineStart = false;
        if (this._bracketDepth > 0 || this._continuesOnNextLine)
        {
            this._continuesOnNextLine = false;
            return;
        }

        var indentWidth = 0;
        while (!AtEnd && Current is ' ' or '\t' or '\f')
        {
            indentWidth = Current == '\t' ? (indentWidth / 8 * 8) + 8 : indentWidth + 1;
            Advance();
        }

        if (AtEnd || Current is '#' or '\r' or '\n')
        {
            return;
        }

        this._statement = new PendingStatement(indentWidth, CurrentPosition());
    }

    void ScanNext()
    {
        var c = Current;
        if (c is ' ' or '\t' or '\f')
        {
            Advance();
        }
        else if (c is '\r' or '\n')
        {
            ScanNewline();
        }
        else if (c == '#')
        {
            SkipComment();
        }
        else if (c == '\\')
        {
            ScanBackslash();
        }
        else if (IsQuote(c))
        {
            ScanToken(c.ToString(), () => SkipString(isFormatString: false));
        }
        else if (IsIdentifierStart(c))
        {
            ScanName();
        }
        else if (char.IsDigit(c))
        {
            ScanToken(c.ToString(), SkipNumber);
        }
        else
        {
            ScanPunctuation(c);
        }
    }

    void ScanToken(string firstCharacter, Action skip)
    {
        SetFirstTokenIfNone(firstCharacter);
        skip();
        this._lastTokenEnd = CurrentPosition();
    }

    void ScanPunctuation(char c)
    {
        if (c is '(' or '[' or '{')
        {
            this._bracketDepth++;
        }
        else if (c is ')' or ']' or '}' && this._bracketDepth > 0)
        {
            this._bracketDepth--;
        }

        ScanToken(c.ToString(), Advance);
    }

    void ScanName()
    {
        var start = CurrentPosition();
        var startIndex = this._index;
        while (!AtEnd && IsIdentifierPart(Current))
        {
            Advance();
        }

        var name = this._source[startIndex..this._index];
        if (!AtEnd && IsQuote(Current) && StringPrefixes.Contains(name))
        {
            var isFormatString = name.Contains('f', StringComparison.OrdinalIgnoreCase) || name.Contains('t', StringComparison.OrdinalIgnoreCase);
            ScanToken(name, () => SkipString(isFormatString));
            return;
        }

        var isFirstToken = this._statement is { FirstToken: null };
        SetFirstTokenIfNone(name);
        this._lastTokenEnd = CurrentPosition();
        if (Keywords.Contains(name) || (isFirstToken && StatementSoftKeywords.Contains(name)))
        {
            return;
        }

        this._identifiers.Add(new PythonIdentifier(name, start));
    }

    void ScanNewline()
    {
        Advance();
        this._atLineStart = true;
        if (this._bracketDepth == 0 && !this._continuesOnNextLine)
        {
            EndStatement();
        }
    }

    void ScanBackslash()
    {
        Advance();
        if (!AtEnd && Current is '\r' or '\n')
        {
            this._continuesOnNextLine = true;
            Advance();
            this._atLineStart = true;
        }
    }

    void SkipComment()
    {
        while (!AtEnd && Current is not ('\r' or '\n'))
        {
            Advance();
        }
    }

    void SkipNumber()
    {
        while (!AtEnd && (char.IsLetterOrDigit(Current) || Current is '_' or '.'))
        {
            Advance();
        }
    }

    /// <summary>Skips a string literal, starting at its opening quote.</summary>
    void SkipString(bool isFormatString)
    {
        var quote = Current;
        var isTripleQuoted = this._source.AsSpan(this._index).StartsWith(new string(quote, 3), StringComparison.Ordinal);
        var delimiter = new string(quote, isTripleQuoted ? 3 : 1);
        Advance(delimiter.Length);
        var replacementFieldDepth = 0;
        while (!AtEnd)
        {
            var c = Current;
            if (c == '\\')
            {
                Advance(Math.Min(2, this._source.Length - this._index));
            }
            else if (replacementFieldDepth == 0 && this._source.AsSpan(this._index).StartsWith(delimiter, StringComparison.Ordinal))
            {
                Advance(delimiter.Length);
                return;
            }
            else if (!isTripleQuoted && replacementFieldDepth == 0 && c is '\r' or '\n')
            {
                return;
            }
            else if (isFormatString && replacementFieldDepth > 0 && IsQuote(c))
            {
                SkipString(isFormatString: false);
            }
            else
            {
                replacementFieldDepth = NextReplacementFieldDepth(isFormatString, replacementFieldDepth, c);
                Advance();
            }
        }
    }

    int NextReplacementFieldDepth(bool isFormatString, int depth, char c)
    {
        if (!isFormatString)
        {
            return depth;
        }

        var isDoubledBrace = depth == 0 && this._index + 1 < this._source.Length && this._source[this._index + 1] == c;
        if (c == '{' && isDoubledBrace)
        {
            Advance();
            return depth;
        }

        return c switch
        {
            '{' => depth + 1,
            '}' when depth > 0 => depth - 1,
            _ => depth,
        };
    }

    void SetFirstTokenIfNone(string token)
    {
        if (this._statement is { FirstToken: null } statement)
        {
            this._statement = statement with { FirstToken = token };
        }
    }

    void EndStatement()
    {
        if (this._statement is { } statement)
        {
            this._statements.Add(new PythonStatement(statement.IndentWidth, statement.Start, this._lastTokenEnd, statement.FirstToken ?? string.Empty));
        }

        this._statement = null;
    }

    Position CurrentPosition() => new(this._line, this._column);

    void Advance(int count)
    {
        for (var i = 0; i < count; i++)
        {
            Advance();
        }
    }

    void Advance()
    {
        var c = Current;
        this._index++;
        var isCarriageReturnBeforeLineFeed = c == '\r' && !AtEnd && Current == '\n';
        if (c == '\n' || (c == '\r' && !isCarriageReturnBeforeLineFeed))
        {
            this._line++;
            this._column = 1;
        }
        else if (!char.IsLowSurrogate(c) && !isCarriageReturnBeforeLineFeed)
        {
            this._column++;
        }
    }

    record PendingStatement(int IndentWidth, Position Start, string? FirstToken = null);
}
