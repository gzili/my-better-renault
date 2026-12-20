using System.Buffers.Text;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.SimulatedRenault;

/// <summary>
/// The simulated Gigya issues its own JWTs with real <c>iat</c> and <c>exp</c>, and the simulated
/// Kamereon accepts only those it issued and that haven't expired.
/// </summary>
public sealed class FakeRenaultJwtTests : IAsyncDisposable
{
    private readonly FakeRenaultFactory _renault = new();
    private readonly HttpClient _client;

    public FakeRenaultJwtTests()
    {
        _client = _renault.CreateClient();
        _renault.WriteState("""{ "latencyMs": 0 }""");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _renault.DisposeAsync();
    }

    [Fact]
    public async Task The_fetch_answers_gigyas_success_body_with_a_jwt_of_its_own()
    {
        using var response = await _client.SendAsync(_renault.FetchJwtRequest(), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync(Ct);
        var body = JsonNode.Parse(text)!.AsObject();
        var jwt = body["id_token"]!.GetValue<string>();
        Assert.Equal(3, jwt.Split('.').Length);
        Assert.NotEqual("sample-jwt-token", jwt);
        Assert.Equal(0, body["errorCode"]!.GetValue<int>());

        // Only id_token differs from renault-api's success fixture.
        var expected = JsonNode.Parse(Fixtures.Read("upstream/gigya/get-jwt.json"))!.AsObject();
        expected["id_token"] = jwt;
        JsonAssert.Equal(expected.ToJsonString(), text);
    }

    [Fact]
    public async Task The_jwt_is_issued_now_and_lives_900_seconds_by_default()
    {
        var jwt = await FetchJwtAsync();

        var (issuedAt, expiresAt) = Claims(jwt);
        Assert.Equal(_renault.Time.GetUtcNow().ToUnixTimeSeconds(), issuedAt);
        Assert.Equal(900, expiresAt - issuedAt);
    }

    [Fact]
    public async Task The_jwt_lifetime_follows_the_knob()
    {
        _renault.WriteState("""{ "latencyMs": 0, "jwtLifetimeSeconds": 120 }""");

        var jwt = await FetchJwtAsync();

        var (issuedAt, expiresAt) = Claims(jwt);
        Assert.Equal(120, expiresAt - issuedAt);
    }

    [Fact]
    public async Task Each_fetch_issues_a_different_jwt()
    {
        var first = await FetchJwtAsync();
        var second = await FetchJwtAsync();

        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task A_jwt_is_accepted_until_it_expires_then_kamereon_answers_401_unauthorized()
    {
        _renault.WriteState("""{ "latencyMs": 0, "jwtLifetimeSeconds": 120 }""");
        var jwt = await FetchJwtAsync();

        _renault.Time.Advance(TimeSpan.FromSeconds(119));
        using var beforeExpiry = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);
        _renault.Time.Advance(TimeSpan.FromSeconds(1));
        using var atExpiry = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);
        var renewed = await FetchJwtAsync();
        using var afterRenewal = await _client.SendAsync(_renault.HvacStatusRequest(renewed), Ct);

        Assert.Equal(HttpStatusCode.OK, beforeExpiry.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, atExpiry.StatusCode);
        Assert.Equal(
            Fixtures.Read("upstream/kamereon/unauthorized.json"),
            await atExpiry.Content.ReadAsStringAsync(Ct)
        );
        Assert.Equal(HttpStatusCode.OK, afterRenewal.StatusCode);
    }

    [Fact]
    public async Task A_jwt_this_simulator_did_not_issue_gets_401_unauthorized()
    {
        // Well-formed and unexpired, but from another simulator run (or made up).
        string jwt;
        await using (var other = new FakeRenaultFactory())
        {
            using var otherClient = other.CreateClient();
            jwt = await other.FetchJwtAsync(otherClient, Ct);
        }

        using var status = await _client.SendAsync(_renault.HvacStatusRequest(jwt), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, status.StatusCode);
        Assert.Equal(Fixtures.Read("upstream/kamereon/unauthorized.json"), await status.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task An_expired_jwt_does_not_reach_the_car()
    {
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 0, "jwtLifetimeSeconds": 60 }""");
        var jwt = await FetchJwtAsync();
        _renault.Time.Advance(TimeSpan.FromSeconds(60));

        using var start = await _client.SendAsync(_renault.HvacStartRequest(jwt), Ct);
        using var status = await _client.SendAsync(_renault.HvacStatusRequest(await FetchJwtAsync()), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, start.StatusCode);
        Assert.Equal(Fixtures.Read("kamereon/hvac-status.off.json"), await status.Content.ReadAsStringAsync(Ct));
    }

    private static (long IssuedAt, long ExpiresAt) Claims(string jwt)
    {
        using var payload = JsonDocument.Parse(Base64Url.DecodeFromChars(jwt.Split('.')[1]));
        return (payload.RootElement.GetProperty("iat").GetInt64(), payload.RootElement.GetProperty("exp").GetInt64());
    }

    private Task<string> FetchJwtAsync() => _renault.FetchJwtAsync(_client, Ct);
}
