using System.Text.RegularExpressions;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// Masks private data in Renault responses and errors before they are logged; logs are likely to be pasted into agent
/// chats. What is (and deliberately is not) masked is specified by LogRedactorTests.
/// </summary>
internal static partial class LogRedactor
{
    private const string Redacted = "[REDACTED]";

    public static string Redact(string text)
    {
        text = QuotedSensitiveValue().Replace(text, $"${{prefix}}${{quote}}{Redacted}${{quote}}");
        text = SensitiveKeyValue().Replace(text, $"${{key}}={Redacted}");
        text = JwtLike().Replace(text, "[JWT]");
        text = GigyaToken().Replace(text, "[TOKEN]");
        text = Email().Replace(text, "[EMAIL]");
        text = AccountOrCarPathSegment().Replace(text, Redacted);
        return VinLike().Replace(text, "[VIN]");
    }

    /// <summary>Redacts first, so a cut can never leave a partial secret that no pattern recognizes.</summary>
    public static string RedactAndTruncate(string text, int maxLength)
    {
        var redacted = Redact(text);
        return redacted.Length <= maxLength ? redacted : string.Concat(redacted.AsSpan(0, maxLength), "…");
    }

    // "key": "value" (JSON) and 'key': 'value' (Python reprs in tracebacks).
    [GeneratedRegex(
        """(?<prefix>(?<kq>["'])(?:accountId|login_token|id_token|cookie|password)\k<kq>\s*:\s*)(?<quote>["'])(?:\\.|[^\\])*?\k<quote>""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuotedSensitiveValue();

    [GeneratedRegex(
        """\b(?<key>accountId|login_token|id_token|cookie|password)=[^\s&;,'"]+""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SensitiveKeyValue();

    [GeneratedRegex(@"\beyJ[A-Za-z0-9_\-]*(?:\.[A-Za-z0-9_\-]+)*")]
    private static partial Regex JwtLike();

    [GeneratedRegex(@"\bst2\.[A-Za-z0-9._\-]+")]
    private static partial Regex GigyaToken();

    [GeneratedRegex(@"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)*\.[A-Za-z]{2,}")]
    private static partial Regex Email();

    [GeneratedRegex("""(?<=/(?:accounts|cars)/)[^/\s?#&"']+""")]
    private static partial Regex AccountOrCarPathSegment();

    // VINs never contain I, O or Q. Whole words only, so longer IDs are not half-masked.
    [GeneratedRegex(@"\b[A-HJ-NPR-Z0-9]{17}\b")]
    private static partial Regex VinLike();
}
