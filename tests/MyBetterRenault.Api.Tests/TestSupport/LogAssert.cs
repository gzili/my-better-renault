using Microsoft.Extensions.Logging.Testing;

namespace MyBetterRenault.Api.Tests.TestSupport;

internal static class LogAssert
{
    /// <summary>
    /// No record (message, structured values or exception) holds a value from
    /// <see cref="TestCredentialFile"/>, one of <paramref name="extraSecrets"/>, or a URL.
    /// </summary>
    public static void ContainsNoSecrets(IEnumerable<FakeLogRecord> records, params string[] extraSecrets)
    {
        string[] secrets =
        [
            TestCredentialFile.Vin,
            TestCredentialFile.AccountId,
            TestCredentialFile.GigyaApiKey,
            TestCredentialFile.KamereonApiKey,
            TestCredentialFile.LoginToken,
            TestCredentialFile.GigyaRootUrl,
            TestCredentialFile.KamereonRootUrl,
            "example.test",
            "://",
            .. extraSecrets,
        ];

        foreach (var record in records)
        {
            var texts = new List<string?> { record.Message, record.Exception?.ToString() };
            texts.AddRange((record.StructuredState ?? []).Select(pair => pair.Value));
            foreach (var text in texts.OfType<string>())
            {
                foreach (var secret in secrets)
                {
                    Assert.False(
                        text.Contains(secret, StringComparison.Ordinal),
                        $"[{record.Category}] logged '{secret}': {text}"
                    );
                }
            }
        }
    }
}
