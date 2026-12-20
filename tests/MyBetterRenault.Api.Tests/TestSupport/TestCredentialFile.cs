using System.Text.Json;
using System.Text.Json.Nodes;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>
/// A temporary credential file shaped like the CLI's (<c>~/.credentials/renault-api.json</c>), with
/// obviously fake values. Deleted on dispose.
/// </summary>
internal sealed class TestCredentialFile : IDisposable
{
    public const string GigyaRootUrl = "https://gigya.example.test";
    public const string GigyaApiKey = "fake-gigya-api-key";
    public const string KamereonRootUrl = "https://kamereon.example.test";
    public const string KamereonApiKey = "fake-kamereon-api-key";
    public const string Country = "FR";
    public const string LoginToken = "fake-login-token";
    public const string AccountId = "ACCOUNT_ID";
    public const string Vin = "VF1AAAAA000000000";

    private readonly string _directory = System.IO.Path.Combine(
        System.IO.Path.GetTempPath(),
        "mbr-credentials-" + Guid.NewGuid().ToString("N")
    );

    public TestCredentialFile()
    {
        Directory.CreateDirectory(_directory);
        Path = System.IO.Path.Combine(_directory, "renault-api.json");
        Write(Valid());
    }

    public string Path { get; }

    /// <summary>Every key the CLI writes that the app reads, plus some it must ignore.</summary>
    public static JsonObject Valid() =>
        new()
        {
            ["locale"] = "fr_FR",
            ["gigya-root-url"] = GigyaRootUrl,
            ["gigya-api-key"] = GigyaApiKey,
            ["kamereon-root-url"] = KamereonRootUrl,
            ["kamereon-api-key"] = KamereonApiKey,
            ["country"] = Country,
            ["gigya_login_token"] = LoginToken,
            ["gigya_jwt"] = "ignored-cli-jwt",
            ["gigya_person_id"] = "ignored-person-id",
            ["accound-id"] = AccountId,
            ["vin"] = Vin,
        };

    public void Write(JsonObject content) =>
        WriteRaw(content.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

    public void WriteRaw(string content) => File.WriteAllText(Path, content);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // Best effort: a temp folder.
        }
    }
}
