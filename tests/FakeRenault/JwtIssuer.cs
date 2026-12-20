using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Text.Json;

namespace FakeRenault;

/// <summary>
/// Issues the JWTs that Gigya's fetch returns: <c>header.payload.signature</c> in base64url, with real
/// <c>iat</c> and <c>exp</c> claims. The backend only decodes the payload, so the signature is a fixed
/// placeholder; a JWT is valid here when this process issued it and it hasn't expired, so a
/// simulator restart invalidates every JWT, as a key rotation would.
/// </summary>
public sealed class JwtIssuer(TimeProvider time)
{
    private static readonly string Header = Encode("""{"alg":"RS256","typ":"JWT"}"""u8);
    private static readonly string Signature = Encode("fake-signature"u8);

    private readonly ConcurrentDictionary<string, long> _expiries = new(StringComparer.Ordinal);

    public string Issue(int lifetimeSeconds)
    {
        var issuedAt = time.GetUtcNow().ToUnixTimeSeconds();
        var expiresAt = issuedAt + lifetimeSeconds;
        // jti keeps two JWTs issued in the same second apart.
        var payload = JsonSerializer.SerializeToUtf8Bytes(
            new
            {
                iat = issuedAt,
                exp = expiresAt,
                jti = Guid.NewGuid().ToString("N"),
            }
        );
        var jwt = $"{Header}.{Encode(payload)}.{Signature}";
        _expiries[jwt] = expiresAt;
        return jwt;
    }

    public JwtCheck Check(string jwt) =>
        !_expiries.TryGetValue(jwt, out var expiresAt) ? JwtCheck.Unknown
        : time.GetUtcNow().ToUnixTimeSeconds() >= expiresAt ? JwtCheck.Expired
        : JwtCheck.Valid;

    private static string Encode(ReadOnlySpan<byte> bytes) => Base64Url.EncodeToString(bytes);
}

public enum JwtCheck
{
    Valid,
    Unknown,
    Expired,
}
