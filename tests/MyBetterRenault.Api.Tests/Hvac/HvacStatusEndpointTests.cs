using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Hvac;

/// <summary>The HVAC status endpoint end to end, through the native client and the simulated Renault.</summary>
public sealed class HvacStatusEndpointTests : IAsyncDisposable
{
    private static readonly Uri StatusUri = new("/api/hvac/status", UriKind.Relative);

    private readonly ApiFactory _factory = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => _factory.DisposeAsync();

    [Theory]
    [InlineData(
        "on",
        """{"state":"on","lastUpdateTime":"2026-12-01T06:24:22Z","internalTemperature":-5,"socThreshold":15}"""
    )]
    [InlineData(
        "off",
        """{"state":"off","lastUpdateTime":"2026-11-30T14:06:31Z","internalTemperature":-4,"socThreshold":15}"""
    )]
    public async Task Status_returns_the_mapped_capture_of_the_car_state(string hvac, string expectedJson)
    {
        _factory.WriteRenaultState($$"""{ "hvac": "{{hvac}}", "latencyMs": 0 }""");
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        JsonAssert.Equal(expectedJson, await response.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Status_recovers_invisibly_when_kamereon_rejects_the_jwt()
    {
        _factory.WriteRenaultState(
            """
            {
              "latencyMs": 0,
              "failNext": [
                {
                  "service": "kamereon",
                  "status": 401,
                  "fixture": "upstream/kamereon/unauthorized.json"
                }
              ]
            }
            """
        );
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, _factory.GigyaRequests.Count);
        Assert.Equal(2, _factory.KamereonRequests.Count);
    }

    [Theory]
    [InlineData("upstream/gigya/get-jwt.403005.json")]
    [InlineData("upstream/gigya/get-jwt.403013.json")]
    public async Task Status_is_auth_required_when_gigya_rejects_the_login_token(string fixture)
    {
        _factory.WriteRenaultState(
            $$"""{ "latencyMs": 0, "failNext": [{ "service": "gigya", "status": 200, "fixture": "{{fixture}}" }] }"""
        );

        await AssertProblemAsync(_factory, HttpStatusCode.ServiceUnavailable, ApiErrorCodes.AuthRequired);

        Assert.Empty(_factory.KamereonRequests);
    }

    [Fact]
    public async Task Status_is_renault_not_configured_without_the_credential_file()
    {
        var missing = Path.Combine(Path.GetTempPath(), $"mbr-missing-{Guid.NewGuid():N}", "renault-api.json");
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Renault:CredentialFile", missing)
        );

        await AssertProblemAsync(factory, HttpStatusCode.ServiceUnavailable, ApiErrorCodes.RenaultNotConfigured);

        Assert.Empty(_factory.GigyaRequests);
    }

    [Fact]
    public async Task Status_is_rate_limited_when_kamereon_reports_its_quota()
    {
        // The status is our pick: renault-api's fixture records none, and the code decides.
        _factory.WriteRenaultState(
            """
            {
              "latencyMs": 0,
              "failNext": [
                {
                  "service": "kamereon",
                  "status": 429,
                  "fixture": "upstream/kamereon/quota-limit.json"
                }
              ]
            }
            """
        );

        await AssertProblemAsync(_factory, HttpStatusCode.TooManyRequests, ApiErrorCodes.RateLimited);
    }

    [Theory]
    [InlineData(ApiErrorCodes.Busy, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData(ApiErrorCodes.RenaultNotConfigured, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.AuthRequired, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.RateLimited, HttpStatusCode.TooManyRequests)]
    [InlineData(ApiErrorCodes.UpstreamError, HttpStatusCode.BadGateway)]
    [InlineData(ApiErrorCodes.UnexpectedResponse, HttpStatusCode.BadGateway)]
    public async Task Status_maps_renault_error_code_to_problem_details(string code, HttpStatusCode expectedStatus)
    {
        using var factory = _factory.WithRenaultClient(
            new ThrowingRenaultClient(new RenaultException(code, "secret detail VF1AAAAA000000000"))
        );

        var body = await AssertProblemAsync(factory, expectedStatus, code);

        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unexpected_exception_is_internal_without_details()
    {
        using var factory = _factory.WithRenaultClient(
            new ThrowingRenaultClient(new InvalidOperationException("secret detail"))
        );

        var body = await AssertProblemAsync(factory, HttpStatusCode.InternalServerError, ApiErrorCodes.Internal);

        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Aborted_request_cancels_the_renault_request_without_an_error()
    {
        var recorder = new FinalStatusRecorder();
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(recorder))
        );
        using var client = factory.CreateClient();
        // A first call caches the JWT, so the slow request below is Kamereon's, not the shared JWT
        // fetch (which no caller cancels).
        (await client.GetAsync(StatusUri, Ct)).Dispose();
        await recorder.FinalStatus.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        recorder.Reset();
        _factory.WriteRenaultState("""{ "latencyMs": 60000 }""");
        using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var request = client.GetAsync(StatusUri, requestCts.Token);
        await WaitUntilAsync(() => _factory.KamereonRequests.Count == 2);
        await requestCts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.Equal(
            RequestOutcome.Cancelled,
            await _factory.KamereonRequests[1].Outcome.WaitAsync(TimeSpan.FromSeconds(10), Ct)
        );
        Assert.Equal(
            StatusCodes.Status499ClientClosedRequest,
            await recorder.FinalStatus.WaitAsync(TimeSpan.FromSeconds(10), Ct)
        );
        Assert.DoesNotContain(factory.Services.GetFakeLogCollector().GetSnapshot(), record =>
            record.Level >= LogLevel.Error
        );
    }

    private static async Task<string> AssertProblemAsync(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        HttpStatusCode expectedStatus,
        string expectedCode
    )
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync(Ct);
        var problem = JsonSerializer.Deserialize<JsonElement>(body);
        Assert.Equal(expectedCode, problem.GetProperty("code").GetString());
        Assert.Equal((int)expectedStatus, problem.GetProperty("status").GetInt32());
        return body;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(20, timeout.Token);
        }
    }

    /// <summary>Outermost middleware: records the status the pipeline finally set.</summary>
    private sealed class FinalStatusRecorder : IStartupFilter
    {
        private TaskCompletionSource<int> _finalStatus = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<int> FinalStatus => _finalStatus.Task;

        public void Reset() => _finalStatus = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) =>
            app =>
            {
                app.Use(
                    async (context, nextMiddleware) =>
                    {
                        try
                        {
                            await nextMiddleware(context);
                        }
                        finally
                        {
                            _finalStatus.TrySetResult(context.Response.StatusCode);
                        }
                    }
                );
                next(app);
            };
    }
}
