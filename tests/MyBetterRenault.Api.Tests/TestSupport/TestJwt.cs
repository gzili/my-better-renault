using System.Text;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>
/// Unsigned test JWTs (<c>header.payload.signature</c>, base64url). The app only decodes the
/// payload's <c>iat</c> and <c>exp</c>, so the signature is a fixed fake.
/// </summary>
internal static class TestJwt
{
    public static string Create(long issuedAt, long expiresAt, string subject = "jwt-1") =>
        WithPayload($$"""{"sub":"{{subject}}","iat":{{issuedAt}},"exp":{{expiresAt}}}""");

    public static string WithPayload(string payloadJson) =>
        $"{Encode("""{"alg":"RS256","typ":"JWT"}""")}.{Encode(payloadJson)}.fake-signature";

    /// <summary>Gigya's <c>accounts.getJWT</c> success body (the upstream fixture) carrying <paramref name="jwt"/>.</summary>
    public static string GigyaSuccessBody(string jwt) =>
        Fixtures
            .Response("upstream/gigya/get-jwt.json", 200)
            .Body.Replace("sample-jwt-token", jwt, StringComparison.Ordinal);

    private static string Encode(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
