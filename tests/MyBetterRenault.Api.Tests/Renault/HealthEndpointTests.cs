using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Renault;

/// <summary><c>/health</c> end to end: the credential file, the Gigya JWT, the target, never Kamereon.</summary>
public sealed class HealthEndpointTests : IAsyncDisposable
{
    private static readonly Uri HealthUri = new("/health", UriKind.Relative);

    private readonly ApiFactory _factory = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Fact]
    public async Task Health_is_healthy_and_simulated_against_the_simulated_renault_without_calling_kamereon()
    {
        var (status, body) = await GetHealthAsync(_factory);

        Assert.Equal(HttpStatusCode.OK, status);
        JsonAssert.Equal("""{"status":"Healthy","target":"simulated","code":null,"reason":null}""", body);
        Assert.Single(_factory.GigyaRequests);
        Assert.Empty(_factory.KamereonRequests);
    }

    [Fact]
    public async Task Health_reuses_the_cached_jwt()
    {
        await GetHealthAsync(_factory);
        await GetHealthAsync(_factory);

        Assert.Single(_factory.GigyaRequests);
    }

    [Fact]
    public async Task Health_is_json_not_the_spa_fallback()
    {
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(HealthUri, Ct);

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Health_is_unhealthy_renault_not_configured_without_the_credential_file()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"mbr-missing-{Guid.NewGuid():N}", "renault-api.json");
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Renault:CredentialFile", missing)
        );

        var (status, body) = await GetHealthAsync(factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        var health = Parse(body);
        Assert.Equal("Unhealthy", health.Status);
        Assert.Null(health.Target);
        Assert.Equal(ApiErrorCodes.RenaultNotConfigured, health.Code);
        Assert.Contains("does not exist", health.Reason, StringComparison.Ordinal);
        // Unescaped, so deploy.ps1 prints the path as written.
        Assert.Contains(
            $"'{missing}' does not exist",
            body.Replace(@"\\", @"\", StringComparison.Ordinal),
            StringComparison.Ordinal
        );
        Assert.Empty(_factory.GigyaRequests);
    }

    [Fact]
    public async Task Health_names_the_missing_keys_but_no_values()
    {
        using var file = new TestCredentialFile();
        var content = TestCredentialFile.Valid();
        content.Remove("vin");
        file.Write(content);
        using var factory = WithCredentialFile(file);

        var (status, body) = await GetHealthAsync(factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        var health = Parse(body);
        Assert.Equal(ApiErrorCodes.RenaultNotConfigured, health.Code);
        Assert.Contains("vin", health.Reason, StringComparison.Ordinal);
        AssertNoCredentialValues(body);
    }

    [Fact]
    public async Task Health_is_unhealthy_auth_required_without_a_login_token()
    {
        using var file = new TestCredentialFile();
        var content = TestCredentialFile.Valid();
        content.Remove("gigya_login_token");
        file.Write(content);
        using var factory = WithCredentialFile(file);

        var (status, body) = await GetHealthAsync(factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        var health = Parse(body);
        Assert.Equal("Unhealthy", health.Status);
        Assert.Equal(ApiErrorCodes.AuthRequired, health.Code);
        AssertNoCredentialValues(body);
    }

    [Theory]
    [InlineData("upstream/gigya/get-jwt.403005.json")]
    [InlineData("upstream/gigya/get-jwt.403013.json")]
    public async Task Health_is_unhealthy_auth_required_when_gigya_rejects_the_login_token(string fixture)
    {
        _factory.WriteRenaultState(
            $$"""{ "latencyMs": 0, "failNext": [{ "service": "gigya", "status": 200, "fixture": "{{fixture}}" }] }"""
        );

        var (status, body) = await GetHealthAsync(_factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        var health = Parse(body);
        Assert.Equal("Unhealthy", health.Status);
        Assert.Equal("simulated", health.Target);
        Assert.Equal(ApiErrorCodes.AuthRequired, health.Code);
        Assert.Contains("renault-api login", health.Reason, StringComparison.Ordinal);
        Assert.Empty(_factory.KamereonRequests);
    }

    [Theory]
    [InlineData(ApiErrorCodes.UpstreamError)]
    [InlineData(ApiErrorCodes.UpstreamTimeout)]
    public async Task Health_is_degraded_with_200_when_gigya_is_down(string code)
    {
        using var factory = WithJwtSource(
            new FakeJwtSource
            {
                OnGet = (_, _) =>
                    throw new RenaultException(code, "The Gigya JWT fetch failed to connect (ConnectionError)."),
            }
        );

        var (status, body) = await GetHealthAsync(factory);

        Assert.Equal(HttpStatusCode.OK, status);
        var health = Parse(body);
        Assert.Equal("Degraded", health.Status);
        Assert.Equal("simulated", health.Target);
        Assert.Equal(code, health.Code);
        Assert.Equal("The Gigya JWT fetch failed to connect (ConnectionError).", health.Reason);
    }

    [Fact]
    public async Task Health_is_degraded_when_the_simulated_gigya_fails()
    {
        // Error code 0 with a failed HTTP status: Gigya's other errors, as the simulator can give them.
        _factory.WriteRenaultState(
            """
            {
              "latencyMs": 0,
              "failNext": [
                {
                  "service": "gigya",
                  "status": 500,
                  "fixture": "upstream/gigya/get-jwt.json"
                }
              ]
            }
            """
        );

        var (status, body) = await GetHealthAsync(_factory);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Degraded", Parse(body).Status);
        Assert.Equal(ApiErrorCodes.UpstreamError, Parse(body).Code);
    }

    [Fact]
    public async Task Health_reports_a_real_target_without_naming_its_urls()
    {
        using var file = new TestCredentialFile();
        using var factory = WithCredentialFile(file, new FakeJwtSource());

        var (status, body) = await GetHealthAsync(factory);

        Assert.Equal(HttpStatusCode.OK, status);
        JsonAssert.Equal("""{"status":"Healthy","target":"real","code":null,"reason":null}""", body);
        AssertNoCredentialValues(body);
    }

    [Fact]
    public async Task Health_is_unhealthy_internal_without_details_on_an_unexpected_exception()
    {
        using var factory = WithJwtSource(
            new FakeJwtSource { OnGet = (_, _) => throw new InvalidOperationException("secret detail") }
        );

        var (status, body) = await GetHealthAsync(factory);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        var health = Parse(body);
        Assert.Equal("Unhealthy", health.Status);
        Assert.Equal(ApiErrorCodes.Internal, health.Code);
        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
        Assert.Contains(factory.Services.GetFakeLogCollector().GetSnapshot(), record =>
            record.Level == LogLevel.Error && record.Exception is InvalidOperationException
        );
    }

    [Theory]
    [InlineData(ApiErrorCodes.UpstreamError, LogLevel.Warning)]
    [InlineData(ApiErrorCodes.AuthRequired, LogLevel.Error)]
    public async Task Health_logs_each_degraded_or_unhealthy_run_with_its_reason(string code, LogLevel expectedLevel)
    {
        using var factory = WithJwtSource(
            new FakeJwtSource { OnGet = (_, _) => throw new RenaultException(code, "Reason for the journal.") }
        );

        await GetHealthAsync(factory);
        await GetHealthAsync(factory);

        var records = factory
            .Services.GetFakeLogCollector()
            .GetSnapshot()
            .Where(record => record.Message.Contains("Reason for the journal.", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(2, records.Count);
        Assert.All(records, record => Assert.Equal(expectedLevel, record.Level));
    }

    private static async Task<(HttpStatusCode Status, string Body)> GetHealthAsync(
        WebApplicationFactory<Program> factory
    )
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(HealthUri, Ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    private static HealthBody Parse(string body) =>
        JsonSerializer.Deserialize<HealthBody>(body, JsonSerializerOptions.Web)!;

    private static void AssertNoCredentialValues(string body)
    {
        string[] values =
        [
            TestCredentialFile.Vin,
            TestCredentialFile.AccountId,
            TestCredentialFile.GigyaApiKey,
            TestCredentialFile.KamereonApiKey,
            TestCredentialFile.LoginToken,
            TestCredentialFile.GigyaRootUrl,
            TestCredentialFile.KamereonRootUrl,
            "example.test",
        ];
        foreach (var value in values)
        {
            Assert.DoesNotContain(value, body, StringComparison.Ordinal);
        }
    }

    private WebApplicationFactory<Program> WithJwtSource(IGigyaJwtSource source) =>
        _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => ReplaceJwtSource(services, source))
        );

    private WebApplicationFactory<Program> WithCredentialFile(
        TestCredentialFile file,
        IGigyaJwtSource? source = null
    ) =>
        _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Renault:CredentialFile", file.Path);
            if (source is not null)
            {
                builder.ConfigureTestServices(services => ReplaceJwtSource(services, source));
            }
        });

    private static void ReplaceJwtSource(IServiceCollection services, IGigyaJwtSource source)
    {
        services.RemoveAll<IGigyaJwtSource>();
        services.AddSingleton(source);
    }

    private sealed record HealthBody(string Status, string? Target, string? Code, string? Reason);
}
