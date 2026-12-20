using System.Text.Json;
using MyBetterRenault.Api.Infrastructure.Errors;

namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>
/// The renault-api CLI's credential file, read-only (ADR 0009). The CLI owns it: login writes the
/// token, every run rewrites the locale's URLs and API keys, settings save the account and VIN.
/// Spec: CredentialFileTests.
/// </summary>
/// <remarks>
/// Checked on every use: the file's write time and length decide whether the snapshot is still
/// current, so a re-login or settings fix applies on the next call. Failures are never cached.
/// Never writes the file: the CLI rewrites it non-atomically, and a second writer would race it.
/// </remarks>
internal sealed class CredentialFile(string path)
{
    private const string LoginTokenKey = "gigya_login_token";

    // The CLI's own key names, "accound-id" misspelling included.
    private static readonly string[] SettingsKeys =
    [
        "gigya-root-url",
        "gigya-api-key",
        "kamereon-root-url",
        "kamereon-api-key",
        "country",
        "accound-id",
        "vin",
    ];

    private static readonly string[] UrlKeys = ["gigya-root-url", "kamereon-root-url"];

    private volatile Snapshot? _snapshot;

    /// <exception cref="RenaultException">
    /// <c>renault_not_configured</c> for a missing or unreadable file, non-JSON, or a missing or
    /// unusable setting; <c>auth_required</c> when only the login token is missing.
    /// </exception>
    public RenaultCredentials Read()
    {
        var info = new FileInfo(path);
        if (!info.Exists)
        {
            _snapshot = null;
            throw NotConfigured($"The Renault credential file '{path}' does not exist.");
        }

        var current = _snapshot;
        if (current is not null && current.LastWriteTimeUtc == info.LastWriteTimeUtc && current.Length == info.Length)
        {
            return current.Credentials;
        }

        _snapshot = null;
        var credentials = Parse(ReadText());
        _snapshot = new Snapshot(info.LastWriteTimeUtc, info.Length, credentials);
        return credentials;
    }

    private string ReadText()
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw NotConfigured($"The Renault credential file '{path}' could not be read ({ex.GetType().Name}).");
        }
    }

    // Messages name keys only, never values, and no inner JsonException: its message quotes the content.
    private RenaultCredentials Parse(string text)
    {
        Dictionary<string, string> values;
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw NotConfigured($"The Renault credential file '{path}' is not a JSON object.");
            }

            values = document
                .RootElement.EnumerateObject()
                .Where(property => property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() != "")
                .GroupBy(property => property.Name, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Last().Value.GetString()!, StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            throw NotConfigured($"The Renault credential file '{path}' is not valid JSON.");
        }

        var missing = SettingsKeys.Where(key => !values.ContainsKey(key)).ToList();
        if (missing.Count > 0)
        {
            throw NotConfigured(
                $"The Renault credential file '{path}' lacks {string.Join(", ", missing)} (or has an empty or non-string value)."
            );
        }

        var badUrls = UrlKeys
            .Where(key =>
                !Uri.TryCreate(values[key], UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")
            )
            .ToList();
        if (badUrls.Count > 0)
        {
            throw NotConfigured(
                $"The Renault credential file '{path}' has no absolute HTTP URL in {string.Join(", ", badUrls)}."
            );
        }

        if (!values.TryGetValue(LoginTokenKey, out var loginToken))
        {
            throw new RenaultException(
                ApiErrorCodes.AuthRequired,
                $"The Renault credential file '{path}' has no {LoginTokenKey}: run renault-api login."
            );
        }

        return new RenaultCredentials(
            values["gigya-root-url"],
            values["gigya-api-key"],
            values["kamereon-root-url"],
            values["kamereon-api-key"],
            values["country"],
            loginToken,
            values["accound-id"],
            values["vin"]
        );
    }

    private static RenaultException NotConfigured(string message) => new(ApiErrorCodes.RenaultNotConfigured, message);

    private sealed record Snapshot(DateTime LastWriteTimeUtc, long Length, RenaultCredentials Credentials);
}

/// <summary>The credential file's values the app uses. Secrets: never log them.</summary>
internal sealed record RenaultCredentials(
    string GigyaRootUrl,
    string GigyaApiKey,
    string KamereonRootUrl,
    string KamereonApiKey,
    string Country,
    string LoginToken,
    string AccountId,
    string Vin
)
{
    // A record's generated ToString prints every value; this one may end up in a log by accident.
    public override string ToString() => nameof(RenaultCredentials);
}
