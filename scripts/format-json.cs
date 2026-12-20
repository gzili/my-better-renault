#:package Microsoft.CodeAnalysis.CSharp
#:property PublishAot=false

// Lays out the JSON in C# raw string literals, which no formatter does because it changes the
// string's value. JSON goes on one line if it fits within the limit, after a line break before the
// literal if needed; otherwise every property and array item gets its own line. Left alone: raw
// strings that aren't valid JSON, the spacing of JSON already on one line, and existing line breaks
// before a literal.
//
// Where a test needs the exact text of JSON that is too long, put this comment on the line above the
// literal's first line:  // json-format: off
//
// Usage: dotnet run scripts/format-json.cs -- [--verify] [files]
// Without files: every .cs file git doesn't ignore. --verify changes nothing and exits with 1 if a
// file isn't formatted.

using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

var verify = args.Contains("--verify");
var files = args.Where(arg => arg != "--verify").ToArray();
if (files.Length == 0)
{
    files = ListRepositoryFiles();
}

var unformatted = 0;
foreach (var file in files)
{
    var source = File.ReadAllText(file);
    var formatted = JsonLiteralFormatter.Format(source);
    if (formatted == source)
    {
        continue;
    }

    unformatted++;
    if (verify)
    {
        Console.WriteLine($"{file}: JSON in raw strings isn't formatted. Run ./scripts/check.ps1 to format it.");
    }
    else
    {
        File.WriteAllText(file, formatted);
    }
}

return verify && unformatted > 0 ? 1 : 0;

static string[] ListRepositoryFiles()
{
    var start = new ProcessStartInfo("git", "ls-files -z --cached --others --exclude-standard -- *.cs")
    {
        RedirectStandardOutput = true,
        StandardOutputEncoding = Encoding.UTF8,
    };
    using var git = Process.Start(start)!;
    var output = git.StandardOutput.ReadToEnd();
    git.WaitForExit();
    return git.ExitCode == 0
        ? [.. output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Where(File.Exists)]
        : throw new InvalidOperationException("git ls-files failed.");
}

internal static class JsonLiteralFormatter
{
    // Same as max_line_length in .editorconfig, or this and CSharpier undo each other's layout.
    private const int MaxLineLength = 120;
    private const string OffComment = "// json-format: off";

    public static string Format(string source)
    {
        // Ends because only a new line break causes another pass, and none is ever removed.
        while (true)
        {
            var (formatted, hasMoved) = FormatOnce(source);
            if (!hasMoved)
            {
                return formatted;
            }

            source = formatted;
        }
    }

    private static (string Formatted, bool HasMoved) FormatOnce(string source)
    {
        // Layout is decided on the source with all JSON on one line, so the result doesn't depend on
        // how the JSON was laid out before.
        var literals = new List<JsonLiteral>();
        var collapsed = new StringBuilder();
        var position = 0;
        foreach (var node in FindRawStrings(source))
        {
            if (
                node.SpanStart < position
                || IsSwitchedOff(source, node.SpanStart)
                || JsonLiteral.TryParse(node) is not { } literal
            )
            {
                continue;
            }

            collapsed.Append(source, position, node.SpanStart - position);
            literal.Start = collapsed.Length;
            collapsed.Append(literal.OneLine);
            literals.Add(literal);
            position = node.Span.End;
        }

        collapsed.Append(source, position, source.Length - position);
        var text = collapsed.ToString();

        foreach (var line in literals.GroupBy(literal => LineStart(text, literal.Start)))
        {
            FitLine(text, line.Key, [.. line]);
        }

        var newLine = source.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var result = new StringBuilder();
        position = 0;
        foreach (var literal in literals)
        {
            var before = text.AsSpan(position, literal.Start - position);
            if (literal.IsMoved)
            {
                result.Append(before.TrimEnd(' ')).Append(newLine).Append(' ', literal.Indent);
            }
            else
            {
                result.Append(before);
            }

            result.Append(literal.IsExpanded ? literal.Expand(newLine) : literal.OneLine);
            position = literal.End;
        }

        result.Append(text, position, text.Length - position);
        return (result.ToString(), literals.Exists(literal => literal.IsMoved));
    }

    private static IEnumerable<ExpressionSyntax> FindRawStrings(string source) =>
        CSharpSyntaxTree
            .ParseText(source)
            .GetRoot()
            .DescendantNodes()
            .OfType<ExpressionSyntax>()
            .Where(node =>
                node switch
                {
                    LiteralExpressionSyntax literal => literal.Token.Kind()
                        is SyntaxKind.SingleLineRawStringLiteralToken
                            or SyntaxKind.MultiLineRawStringLiteralToken
                            or SyntaxKind.Utf8SingleLineRawStringLiteralToken
                            or SyntaxKind.Utf8MultiLineRawStringLiteralToken,
                    InterpolatedStringExpressionSyntax interpolated => interpolated.StringStartToken.Kind()
                        is SyntaxKind.InterpolatedSingleLineRawStringStartToken
                            or SyntaxKind.InterpolatedMultiLineRawStringStartToken,
                    _ => false,
                }
            );

    private static bool IsSwitchedOff(string source, int position)
    {
        var lineStart = LineStart(source, position);
        return lineStart > 0
            && source
                .AsSpan(LineStart(source, lineStart - 1), lineStart - LineStart(source, lineStart - 1))
                .Trim()
                .SequenceEqual(OffComment);
    }

    /// <summary>
    /// Makes a line that is too long fit: breaks it before a literal if that is enough, and otherwise
    /// expands the longest literal. Stops after a break: the next pass sees the lines it leaves.
    /// </summary>
    private static void FitLine(string text, int lineStart, JsonLiteral[] literals)
    {
        var lineEnd = text.IndexOfAny(['\r', '\n'], literals[^1].End);
        lineEnd = lineEnd < 0 ? text.Length : lineEnd;
        var indent = text.AsSpan(lineStart).IndexOfAnyExcept(' ');
        var firstStartsLine = lineStart + indent == literals[0].Start;
        foreach (var literal in literals)
        {
            // Content goes one level deeper, unless the literal already starts its own line.
            literal.Indent = firstStartsLine ? indent : indent + 4;
        }

        while (FindTooLongPart() is var (before, end, candidates))
        {
            var longest = candidates.MaxBy(literal => literal.ContentLength)!;
            var toMove = candidates.Find(literal =>
                before + literal.Start <= MaxLineLength && FitsOnNextLine(literal, end)
            ) ?? (FitsOnNextLine(longest, end) ? longest : null);
            if (toMove is not null)
            {
                toMove.IsMoved = true;
                return;
            }

            longest.IsExpanded = true;
        }

        bool FitsOnNextLine(JsonLiteral literal, int end) =>
            !(firstStartsLine && literal == literals[0]) && literal.Indent + end - literal.Start <= MaxLineLength;

        // The parts are what the expanded literals leave of the line. A position plus Before is its
        // column; End includes the opening quotes of the expanded literal that ends the part.
        (int Before, int End, List<JsonLiteral> Candidates)? FindTooLongPart()
        {
            var before = -lineStart;
            var candidates = new List<JsonLiteral>();
            foreach (var literal in literals)
            {
                if (!literal.IsExpanded)
                {
                    if (literal.CanExpand)
                    {
                        candidates.Add(literal);
                    }

                    continue;
                }

                var end = literal.Start + literal.Opening.Length;
                if (before + end > MaxLineLength && candidates.Count > 0)
                {
                    return (before, end, candidates);
                }

                before = literal.Indent + literal.Closing.Length - literal.End;
                candidates.Clear();
            }

            return before + lineEnd > MaxLineLength && candidates.Count > 0 ? (before, lineEnd, candidates) : null;
        }
    }

    private static int LineStart(string text, int position) =>
        position == 0 ? 0 : text.LastIndexOf('\n', position - 1) + 1;
}

/// <summary>A raw string literal that holds a JSON object or array.</summary>
internal sealed class JsonLiteral
{
    // Stands for an interpolation, followed by a character that holds its index.
    private const char Interpolation = '\uE000';

    private readonly List<string> _tokens;

    private JsonLiteral(string opening, string closing, string? singleLineSource, List<string> tokens)
    {
        Opening = opening;
        Closing = closing;
        _tokens = tokens;
        var content = OneLineContent();
        ContentLength = content.Length;
        OneLine = singleLineSource ?? opening + content + closing;
    }

    public string Opening { get; }

    public string Closing { get; }

    public string OneLine { get; }

    /// <summary>Of our own one-line layout, so that the choice of what to expand doesn't depend on the source's spacing.</summary>
    public int ContentLength { get; }

    public bool CanExpand => _tokens.Count > 2;

    public int Start { get; set; }

    public int End => Start + OneLine.Length;

    public int Indent { get; set; }

    public bool IsExpanded { get; set; }

    /// <summary>Gets a line break before it.</summary>
    public bool IsMoved { get; set; }

    public static JsonLiteral? TryParse(ExpressionSyntax node)
    {
        var text = node.ToString();
        var quotes = text.IndexOf('"', StringComparison.Ordinal);
        var openingLength = quotes + text.AsSpan(quotes).IndexOfAnyExcept('"');
        var closingStart = text.LastIndexOf(text[quotes..openingLength], StringComparison.Ordinal);
        var content = text[openingLength..closingStart];
        if (content.Contains(Interpolation, StringComparison.Ordinal))
        {
            return null;
        }

        var interpolations = new List<string>();
        if (node is InterpolatedStringExpressionSyntax interpolated)
        {
            var withPlaceholders = new StringBuilder();
            var position = openingLength;
            foreach (var part in interpolated.Contents.OfType<InterpolationSyntax>())
            {
                var start = part.SpanStart - node.SpanStart;
                withPlaceholders
                    .Append(text, position, start - position)
                    .Append(Interpolation)
                    .Append((char)(Interpolation + 1 + interpolations.Count));
                interpolations.Add(part.ToString());
                position = part.Span.End - node.SpanStart;
            }

            content = withPlaceholders.Append(text, position, closingStart - position).ToString();
        }

        if (
            interpolations.Exists(code => code.Contains('\n', StringComparison.Ordinal))
            || Tokenize(content) is not { } tokens
        )
        {
            return null;
        }

        for (var index = 0; index < interpolations.Count; index++)
        {
            var placeholder = $"{Interpolation}{(char)(Interpolation + 1 + index)}";
            tokens = tokens.ConvertAll(token =>
                token.Replace(placeholder, interpolations[index], StringComparison.Ordinal)
            );
        }

        return new(
            text[..openingLength],
            text[closingStart..],
            text.Contains('\n', StringComparison.Ordinal) ? null : text,
            tokens
        );
    }

    public string Expand(string newLine)
    {
        var result = new StringBuilder(Opening);
        var depth = 0;
        StartLine();
        for (var index = 0; index < _tokens.Count; index++)
        {
            var token = _tokens[index];
            if (token is "}" or "]" && _tokens[index - 1] is not ("{" or "["))
            {
                depth--;
                StartLine();
            }

            result.Append(token);
            if (token is "{" or "[" && _tokens[index + 1] is not ("}" or "]"))
            {
                depth++;
                StartLine();
            }
            else if (token == ",")
            {
                StartLine();
            }
            else if (token == ":")
            {
                result.Append(' ');
            }
        }

        StartLine();
        return result.Append(Closing).ToString();

        void StartLine() => result.Append(newLine).Append(' ', Indent + (2 * depth));
    }

    private string OneLineContent()
    {
        var result = new StringBuilder();
        for (var index = 0; index < _tokens.Count; index++)
        {
            var token = _tokens[index];
            if (token == "}" && _tokens[index - 1] != "{")
            {
                result.Append(' ');
            }

            result.Append(token);
            if (token is "," or ":" || (token == "{" && _tokens[index + 1] != "}"))
            {
                result.Append(' ');
            }
        }

        return result.ToString();
    }

    /// <summary>
    /// Our own tokenizer, because System.Text.Json's doesn't accept interpolations; it still decides
    /// whether the text is valid JSON. Null if it isn't, or if it's neither an object nor an array.
    /// </summary>
    private static List<string>? Tokenize(string content)
    {
        var tokens = new List<string>();
        var sample = new StringBuilder();
        for (var position = 0; position < content.Length; )
        {
            var start = position;
            var current = content[position++];
            if (char.IsWhiteSpace(current))
            {
                sample.Append(current);
                continue;
            }

            if (current == '"')
            {
                while (position < content.Length && content[position] != '"')
                {
                    position += content[position] == '\\' ? 2 : 1;
                }

                position = Math.Min(position + 1, content.Length);
            }
            else if (!IsPunctuation(current))
            {
                while (
                    position < content.Length
                    && !IsPunctuation(content[position])
                    && content[position] != '"'
                    && !char.IsWhiteSpace(content[position])
                )
                {
                    position++;
                }
            }

            tokens.Add(content[start..position]);
            // A digit is valid both as a value and inside a string.
            for (var index = start; index < position; index++)
            {
                sample.Append(content[index] == Interpolation ? '1' : content[index]);
                index += content[index] == Interpolation ? 1 : 0;
            }
        }

        if (tokens is not ["{" or "[", ..])
        {
            return null;
        }

        try
        {
            using var _ = JsonDocument.Parse(sample.ToString());
            return tokens;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsPunctuation(char character) => character is '{' or '}' or '[' or ']' or ',' or ':';
}
