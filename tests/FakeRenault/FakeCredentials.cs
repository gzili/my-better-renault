using System.Text.Json;

namespace FakeRenault;

/// <summary>
/// What the simulator expects requests to carry, read from the committed fake credential file. That
/// file has the keys of renault-api's credential file, so the API reads it exactly like the real one.
/// </summary>
public sealed record FakeCredentials(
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
    public static FakeCredentials Load(string path)
    {
        Dictionary<string, string> values;
        try
        {
            values = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
                ?? throw new JsonException("The file holds null.");
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            throw new InvalidOperationException(
                $"FakeRenault: cannot read the credential file {path}: {ex.Message}",
                ex
            );
        }

        string Get(string key) =>
            values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
                ? value
                : throw new InvalidOperationException($"FakeRenault: the credential file {path} has no \"{key}\".");

        return new FakeCredentials(
            GigyaRootUrl: Get("gigya-root-url"),
            GigyaApiKey: Get("gigya-api-key"),
            KamereonRootUrl: Get("kamereon-root-url"),
            KamereonApiKey: Get("kamereon-api-key"),
            Country: Get("country"),
            LoginToken: Get("gigya_login_token"),
            AccountId: Get("accound-id"), // sic: renault-api's key
            Vin: Get("vin")
        );
    }
}
