using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FakeRenault;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>
/// Hosts the simulated Renault (tests/FakeRenault) in-process, with its own temporary state file and
/// a <see cref="FakeTimeProvider"/> for JWT expiry and confirmation delays. Its content root is
/// tests/FakeRenault, so it reads the committed fake credential file and tests/fixtures.
/// </summary>
public sealed class FakeRenaultFactory : WebApplicationFactory<FakeRenault.Program>
{
    public const string KamereonMediaType = "application/vnd.api+json";

    private readonly string _directory = Directory.CreateTempSubdirectory("fake-renault-").FullName;

    // After the captures' own timestamps, as the real clock is: a state change is reported as later.
    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero));

    public string StateFile => Path.Combine(_directory, "state.json");

    public FakeCredentials Credentials => Services.GetRequiredService<FakeCredentials>();

    public string KamereonBase =>
        $"/commerce/v1/accounts/{Credentials.AccountId}/kamereon/kca/car-adapter";

    public void WriteState(string json) => File.WriteAllText(StateFile, json);

    public string ReadState() => File.ReadAllText(StateFile);

    /// <summary>Gigya's JWT fetch exactly as the contract has it; <paramref name="form"/> replaces the fields.</summary>
    public HttpRequestMessage FetchJwtRequest(IEnumerable<KeyValuePair<string, string>>? form = null) =>
        new(HttpMethod.Post, "/accounts.getJWT")
        {
            Content = new FormUrlEncodedContent(form ?? JwtForm()),
        };

    public IEnumerable<KeyValuePair<string, string>> JwtForm() =>
    [
        new("ApiKey", Credentials.GigyaApiKey),
        new("login_token", Credentials.LoginToken),
        new("fields", "data.personId,data.gigyaDataCenter"),
        new("expiration", "900"),
    ];

    /// <summary>Fetches a JWT the simulator accepts.</summary>
    public async Task<string> FetchJwtAsync(HttpClient client, CancellationToken cancellationToken)
    {
        using var response = await client.SendAsync(FetchJwtRequest(), cancellationToken);
        response.EnsureSuccessStatusCode();
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return body.RootElement.GetProperty("id_token").GetString()!;
    }

    /// <summary>A Kamereon request exactly as the contract has it, for a car-adapter endpoint such as <c>v1/cars/{vin}/hvac-status</c>.</summary>
    public HttpRequestMessage KamereonRequest(HttpMethod method, string endpoint, string jwt, string body = "") =>
        KamereonRequestTo(method, $"{KamereonBase}/{endpoint}", jwt, body);

    /// <summary>The same for a KCM endpoint such as <c>v1/vehicles/{vin}/ev/soc-levels</c>.</summary>
    public HttpRequestMessage KcmRequest(HttpMethod method, string endpoint, string jwt, string body = "") =>
        KamereonRequestTo(method, $"/commerce/v1/accounts/{Credentials.AccountId}/kamereon/kcm/{endpoint}", jwt, body);

    private HttpRequestMessage KamereonRequestTo(HttpMethod method, string path, string jwt, string body)
    {
        var request = new HttpRequestMessage(method, $"{path}?country={Credentials.Country}")
        {
            Content = new StringContent(body, Encoding.UTF8),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(KamereonMediaType);
        request.Headers.Add("apikey", Credentials.KamereonApiKey);
        request.Headers.Add("x-gigya-id_token", jwt);
        return request;
    }

    public HttpRequestMessage HvacStatusRequest(string jwt) =>
        KamereonRequest(HttpMethod.Get, $"v1/cars/{Credentials.Vin}/hvac-status", jwt);

    public HttpRequestMessage BatteryStatusRequest(string jwt) =>
        KamereonRequest(HttpMethod.Get, $"v2/cars/{Credentials.Vin}/battery-status", jwt);

    public HttpRequestMessage HvacStartRequest(string jwt, string body = StartBody) =>
        KamereonRequest(HttpMethod.Post, $"v1/cars/{Credentials.Vin}/actions/hvac-start", jwt, body);

    public HttpRequestMessage HvacStopRequest(string jwt) => HvacStartRequest(jwt, StopBody);

    public HttpRequestMessage LevelsRequest(string jwt) =>
        KcmRequest(HttpMethod.Get, $"v1/vehicles/{Credentials.Vin}/ev/soc-levels", jwt);

    public HttpRequestMessage SetLevelsRequest(string jwt, string body) =>
        KcmRequest(HttpMethod.Post, $"v1/vehicles/{Credentials.Vin}/ev/soc-levels", jwt, body);

    public const string StartBody =
        """{"data":{"type":"HvacStart","attributes":{"action":"start","targetTemperature":21}}}""";

    public const string StopBody = """{"data":{"type":"HvacStart","attributes":{"action":"stop"}}}""";

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Directory.Delete(_directory, recursive: true);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Never the developer's .fake-car/state.json: the simulator deletes its state file on startup.
        builder.UseSetting("FakeRenault:StateFile", StateFile);
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Time);
        });
    }
}
