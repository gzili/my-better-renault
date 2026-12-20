using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FakeRenault;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.SimulatedRenault;

/// <summary>
/// The simulated Renault is strict: it accepts exactly the requests of the Renault contract and
/// answers anything else with 400 and the reason. One rejected example per rule.
/// </summary>
public sealed class FakeRenaultContractTests : IAsyncDisposable
{
    private readonly FakeRenaultFactory _renault = new();
    private readonly HttpClient _client;

    public FakeRenaultContractTests()
    {
        _client = _renault.CreateClient();
        _renault.WriteState("""{ "latencyMs": 0, "confirmAfterSeconds": 0 }""");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _renault.DisposeAsync();
    }

    [Fact]
    public void The_fake_credential_file_points_both_services_at_the_simulator_and_holds_only_placeholders()
    {
        var credentials = _renault.Credentials;
        var listenUrl = _renault.Services.GetRequiredService<IConfiguration>()["Urls"];

        Assert.Equal(listenUrl, credentials.GigyaRootUrl);
        Assert.Equal(listenUrl, credentials.KamereonRootUrl);
        Assert.True(new Uri(credentials.KamereonRootUrl).IsLoopback);
        Assert.Equal("VF1AAAAA000000000", credentials.Vin);
        Assert.Equal("ACCOUNT_ID", credentials.AccountId);
        Assert.StartsWith("fake-", credentials.GigyaApiKey, StringComparison.Ordinal);
        Assert.StartsWith("fake-", credentials.KamereonApiKey, StringComparison.Ordinal);
        Assert.StartsWith("fake-", credentials.LoginToken, StringComparison.Ordinal);
    }

    [Fact]
    public void The_fake_credential_file_has_the_keys_of_renault_apis_credential_file()
    {
        var contentRoot = _renault.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        using var file = JsonDocument.Parse(File.ReadAllText(Path.Combine(contentRoot, "fake-credentials.json")));

        var keys = file.RootElement.EnumerateObject().Select(property => property.Name).ToHashSet();

        Assert.Superset(
            new HashSet<string>
            {
                "gigya-root-url",
                "gigya-api-key",
                "kamereon-root-url",
                "kamereon-api-key",
                "country",
                "gigya_login_token",
                "accound-id",
                "vin",
            },
            keys
        );
    }

    [Theory]
    [InlineData("""{"data":{"type":"HvacStart","attributes":{"action":"start","targetTemperature":18}}}""")]
    [InlineData("""{"data":{"type":"HvacStart","attributes":{"action":"start","targetTemperature":25}}}""")]
    [InlineData(FakeRenaultFactory.StopBody)]
    [InlineData(
        """{ "data": { "attributes": { "targetTemperature": 21, "action": "start" }, "type": "HvacStart" } }"""
    )]
    public async Task Command_bodies_of_the_contract_are_accepted_whatever_their_whitespace_and_property_order(
        string body
    )
    {
        var jwt = await FetchJwtAsync();

        using var response = await _client.SendAsync(_renault.HvacStartRequest(jwt, body), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("unknown path", "neither Gigya")]
    [InlineData("unknown endpoint", "not a Kamereon endpoint")]
    [InlineData("wrong version", "is v1, not v2")]
    [InlineData("wrong levels version", "is v1, not v2")]
    [InlineData("levels on the car adapter", "not a Kamereon endpoint")]
    [InlineData("wrong levels method", "takes GET or POST, not PUT")]
    [InlineData("wrong levels VIN", "\"vin\"")]
    [InlineData("levels read with a body", "takes no body")]
    [InlineData("wrong account", "\"accound-id\"")]
    [InlineData("wrong VIN", "\"vin\"")]
    [InlineData("wrong method", "takes GET, not POST")]
    [InlineData("no country", "country")]
    [InlineData("wrong country", "country")]
    [InlineData("extra query parameter", "exactly one query parameter")]
    [InlineData("charset in the content type", "Content-Type")]
    [InlineData("no content type", "Content-Type")]
    [InlineData("no apikey", "apikey")]
    [InlineData("wrong apikey", "apikey")]
    [InlineData("no JWT", "x-gigya-id_token")]
    [InlineData("status with a body", "takes no body")]
    public async Task Kamereon_requests_off_the_contract_are_rejected(string rule, string reason)
    {
        var jwt = await FetchJwtAsync();
        var vin = _renault.Credentials.Vin;
        var request = rule switch
        {
            "unknown path" => _renault.HvacStatusRequest(jwt).WithUri("/kamereon/hvac-status?country=FR"),
            "unknown endpoint" => _renault.KamereonRequest(HttpMethod.Get, $"v1/cars/{vin}/charge-mode", jwt),
            "wrong version" => _renault.KamereonRequest(HttpMethod.Get, $"v2/cars/{vin}/hvac-status", jwt),
            "wrong levels version" => _renault.KcmRequest(HttpMethod.Get, $"v2/vehicles/{vin}/ev/soc-levels", jwt),
            "levels on the car adapter" => _renault.KamereonRequest(
                HttpMethod.Get,
                $"v1/cars/{vin}/ev/soc-levels",
                jwt
            ),
            "wrong levels method" => _renault.KcmRequest(HttpMethod.Put, $"v1/vehicles/{vin}/ev/soc-levels", jwt),
            "wrong levels VIN" => _renault.KcmRequest(
                HttpMethod.Get,
                "v1/vehicles/VF1BBBBB000000000/ev/soc-levels",
                jwt
            ),
            "levels read with a body" => _renault.KcmRequest(
                HttpMethod.Get,
                $"v1/vehicles/{vin}/ev/soc-levels",
                jwt,
                "{}"
            ),
            "wrong account" => _renault
                .HvacStatusRequest(jwt)
                .WithUri(
                    $"/commerce/v1/accounts/OTHER_ACCOUNT/kamereon/kca/car-adapter/v1/cars/{vin}/hvac-status?country={_renault.Credentials.Country}"
                ),
            "wrong VIN" => _renault.KamereonRequest(HttpMethod.Get, "v1/cars/VF1BBBBB000000000/hvac-status", jwt),
            "wrong method" => _renault.KamereonRequest(HttpMethod.Post, $"v1/cars/{vin}/hvac-status", jwt),
            "no country" => _renault.HvacStatusRequest(jwt).WithQuery(""),
            "wrong country" => _renault.HvacStatusRequest(jwt).WithQuery("?country=XX"),
            "extra query parameter" => _renault
                .HvacStatusRequest(jwt)
                .WithQuery($"?country={_renault.Credentials.Country}&locale=fr_FR"),
            "charset in the content type" => _renault
                .HvacStatusRequest(jwt)
                .With(r =>
                    r.Content!.Headers.ContentType = MediaTypeHeaderValue.Parse(
                        FakeRenaultFactory.KamereonMediaType + "; charset=utf-8"
                    )
                ),
            "no content type" => _renault.HvacStatusRequest(jwt).With(r => r.Content = null),
            "no apikey" => _renault.HvacStatusRequest(jwt).With(r => r.Headers.Remove("apikey")),
            "wrong apikey" => _renault
                .HvacStatusRequest(jwt)
                .With(r =>
                {
                    r.Headers.Remove("apikey");
                    r.Headers.Add("apikey", "other-key");
                }),
            "no JWT" => _renault.HvacStatusRequest(jwt).With(r => r.Headers.Remove("x-gigya-id_token")),
            "status with a body" => _renault.KamereonRequest(HttpMethod.Get, $"v1/cars/{vin}/hvac-status", jwt, "{}"),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, null),
        };

        await AssertRejectedAsync(request, reason);
    }

    [Theory]
    [InlineData("""{"data":{"type":"HvacStart","attributes":{"action":"cancel"}}}""", "hvac-start body")]
    [InlineData(
        """{ "data": { "type": "HvacStart", "attributes": { "action": "start", "targetTemperature": 17 } } }""",
        "targetTemperature"
    )]
    [InlineData(
        """{ "data": { "type": "HvacStart", "attributes": { "action": "start", "targetTemperature": 26 } } }""",
        "targetTemperature"
    )]
    [InlineData(
        """{ "data": { "type": "HvacStart", "attributes": { "action": "start", "targetTemperature": 21.0 } } }""",
        "targetTemperature"
    )]
    [InlineData(
        """{ "data": { "type": "HvacStart", "attributes": { "action": "start", "targetTemperature": 2.1e1 } } }""",
        "targetTemperature"
    )]
    [InlineData(
        """{ "data": { "type": "HvacStart", "attributes": { "action": "start", "targetTemperature": "21" } } }""",
        "targetTemperature"
    )]
    [InlineData("""{"data":{"type":"HvacStart","attributes":{"action":"start"}}}""", "hvac-start body")]
    [InlineData(
        """{"data":{"type":"HvacStart","attributes":{"action":"stop","targetTemperature":21}}}""",
        "hvac-start body"
    )]
    [InlineData(
        """
        {
          "data": {
            "type": "HvacStart",
            "attributes": {
              "action": "stop",
              "startDateTime": "2026-12-12T08:00:00Z"
            }
          }
        }
        """,
        "hvac-start body"
    )]
    [InlineData("""{"data":{"type":"ChargingStart","attributes":{"action":"stop"}}}""", "hvac-start body")]
    [InlineData("""{"data":{"attributes":{"action":"stop"}}}""", "hvac-start body")]
    [InlineData("""{"data":{"type":"HvacStart","attributes":{"action":"stop"}},"meta":{}}""", "hvac-start body")]
    [InlineData("""{"data":{"type":"HvacStart","attributes":{"action":"stop"},"id":"guid"}}""", "hvac-start body")]
    [InlineData(
        """{"data":{"type":"HvacStart","attributes":{"action":"stop"},"type":"HvacStart"}}""",
        "hvac-start body"
    )]
    [InlineData("", "not JSON")]
    public async Task Command_bodies_off_the_contract_are_rejected(string body, string reason)
    {
        var jwt = await FetchJwtAsync();

        await AssertRejectedAsync(_renault.HvacStartRequest(jwt, body), reason);
    }

    [Theory]
    [InlineData("""{"socMin":15,"socTarget":55}""")]
    [InlineData("""{ "socTarget": 100, "socMin": 45 }""")]
    public async Task Level_bodies_of_the_contract_are_accepted_whatever_their_whitespace_and_property_order(
        string body
    )
    {
        var jwt = await FetchJwtAsync();

        using var response = await _client.SendAsync(_renault.SetLevelsRequest(jwt, body), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("""{"socMin":10,"socTarget":80}""", "socMin must be")]
    [InlineData("""{"socMin":50,"socTarget":80}""", "socMin must be")]
    [InlineData("""{"socMin":17,"socTarget":80}""", "socMin must be")]
    [InlineData("""{"socMin":20.0,"socTarget":80}""", "socMin must be")]
    [InlineData("""{"socMin":"20","socTarget":80}""", "socMin must be")]
    [InlineData("""{"socMin":20,"socTarget":50}""", "socTarget must be")]
    [InlineData("""{"socMin":20,"socTarget":105}""", "socTarget must be")]
    [InlineData("""{"socMin":20,"socTarget":72}""", "socTarget must be")]
    [InlineData("""{"socMin":20}""", "soc-levels body")]
    [InlineData("""{"socMin":20,"socTarget":80,"type":"SOC_SYNCH"}""", "soc-levels body")]
    [InlineData("""{"data":{"attributes":{"socMin":20,"socTarget":80}}}""", "soc-levels body")]
    [InlineData("", "not JSON")]
    public async Task Level_bodies_off_the_contract_are_rejected(string body, string reason)
    {
        var jwt = await FetchJwtAsync();

        await AssertRejectedAsync(_renault.SetLevelsRequest(jwt, body), reason);
    }

    [Theory]
    [InlineData("GET", "takes POST")]
    [InlineData("query", "query must be empty")]
    [InlineData("JSON body", "form body")]
    [InlineData("wrong ApiKey", "\"gigya-api-key\"")]
    [InlineData("wrong login_token", "\"gigya_login_token\"")]
    [InlineData("no fields", "\"fields\" exactly once")]
    [InlineData("wrong fields", "\"data.personId,data.gigyaDataCenter\"")]
    [InlineData("wrong expiration", "\"expiration\" must be 900")]
    [InlineData("repeated field", "\"expiration\" exactly once")]
    [InlineData("extra field", "unexpected form field \"targetEnv\"")]
    public async Task Gigya_jwt_fetches_off_the_contract_are_rejected(string rule, string reason)
    {
        var form = _renault.JwtForm().ToList();
        var request = rule switch
        {
            "GET" => _renault.FetchJwtRequest().With(r => r.Method = HttpMethod.Get),
            "query" => _renault
                .FetchJwtRequest()
                .WithUri("/accounts.getJWT?ApiKey=" + _renault.Credentials.GigyaApiKey),
            "JSON body" => _renault
                .FetchJwtRequest()
                .With(r => r.Content = new StringContent("{}", Encoding.UTF8, "application/json")),
            "wrong ApiKey" => _renault.FetchJwtRequest(Replace(form, "ApiKey", "other-key")),
            "wrong login_token" => _renault.FetchJwtRequest(Replace(form, "login_token", "other-token")),
            "no fields" => _renault.FetchJwtRequest(form.Where(field => field.Key != "fields")),
            "wrong fields" => _renault.FetchJwtRequest(Replace(form, "fields", "data.personId")),
            "wrong expiration" => _renault.FetchJwtRequest(Replace(form, "expiration", "3600")),
            "repeated field" => _renault.FetchJwtRequest([.. form, new("expiration", "900")]),
            "extra field" => _renault.FetchJwtRequest([.. form, new("targetEnv", "jssdk")]),
            _ => throw new ArgumentOutOfRangeException(nameof(rule), rule, null),
        };

        await AssertRejectedAsync(request, reason);
    }

    private static IEnumerable<KeyValuePair<string, string>> Replace(
        IEnumerable<KeyValuePair<string, string>> form,
        string name,
        string value
    ) => form.Select(field => field.Key == name ? new KeyValuePair<string, string>(name, value) : field);

    private async Task AssertRejectedAsync(HttpRequestMessage request, string reason)
    {
        using (request)
        {
            using var response = await _client.SendAsync(request, Ct);

            var body = await response.Content.ReadAsStringAsync(Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.StartsWith("FakeRenault: ", body, StringComparison.Ordinal);
            Assert.Contains(reason, body, StringComparison.Ordinal);
        }
    }

    private Task<string> FetchJwtAsync() => _renault.FetchJwtAsync(_client, Ct);
}

internal static class RequestMutations
{
    public static HttpRequestMessage With(this HttpRequestMessage request, Action<HttpRequestMessage> change)
    {
        change(request);
        return request;
    }

    public static HttpRequestMessage WithUri(this HttpRequestMessage request, string uri) =>
        request.With(r => r.RequestUri = new Uri(uri, UriKind.Relative));

    public static HttpRequestMessage WithQuery(this HttpRequestMessage request, string query) =>
        request.WithUri(request.RequestUri!.OriginalString.Split('?')[0] + query);
}
