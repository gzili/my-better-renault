using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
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

namespace MyBetterRenault.Api.Tests.Hvac;

public sealed class HvacStatusEndpointTests : IClassFixture<ApiFactory>
{
    private static readonly Uri StatusUri = new("/api/hvac/status", UriKind.Relative);

    private readonly ApiFactory _factory;

    public HvacStatusEndpointTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.Reset();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("kamereon/hvac-status.on.json", """{"state":"on","lastUpdateTime":"2026-12-01T06:24:22Z","outsideTemperature":-5,"socThreshold":15}""")]
    [InlineData("kamereon/hvac-status.off.json", """{"state":"off","lastUpdateTime":"2026-11-30T14:06:31Z","outsideTemperature":-4,"socThreshold":15}""")]
    public async Task Status_returns_mapped_fixture(string fixture, string expectedJson)
    {
        _factory.Runner.ReturnsFixture(fixture);
        using var client = _factory.CreateClient();

        using var response = await client.GetAsync(StatusUri, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(expectedJson, await response.Content.ReadAsStringAsync(Ct));
    }

    [Theory]
    [InlineData(ApiErrorCodes.Busy, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.UpstreamTimeout, HttpStatusCode.GatewayTimeout)]
    [InlineData(ApiErrorCodes.CliUnavailable, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.AuthRequired, HttpStatusCode.ServiceUnavailable)]
    [InlineData(ApiErrorCodes.RateLimited, HttpStatusCode.TooManyRequests)]
    [InlineData(ApiErrorCodes.UpstreamError, HttpStatusCode.BadGateway)]
    [InlineData(ApiErrorCodes.UnexpectedResponse, HttpStatusCode.BadGateway)]
    public async Task Status_maps_renault_error_code_to_problem_details(string code, HttpStatusCode expectedStatus)
    {
        _factory.Runner.Throws(new RenaultException(code, "secret detail VF1AAAAA000000000"));

        var body = await AssertProblemAsync(expectedStatus, code);

        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unexpected_exception_is_internal_without_details()
    {
        _factory.Runner.Throws(new InvalidOperationException("secret detail"));

        var body = await AssertProblemAsync(HttpStatusCode.InternalServerError, ApiErrorCodes.Internal);

        Assert.DoesNotContain("secret detail", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Aborted_request_cancels_the_cli_call_without_an_error()
    {
        var runnerCancelled = new TaskCompletionSource();
        _factory.Runner.Runs(async cancellationToken =>
        {
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            finally
            {
                runnerCancelled.TrySetResult();
            }

            throw new UnreachableException();
        });
        var recorder = new FinalStatusRecorder();
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(recorder)));
        using var client = factory.CreateClient();
        using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var request = client.GetAsync(StatusUri, requestCts.Token);
        await WaitUntilAsync(() => _factory.Runner.Calls.Count == 1);
        await requestCts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        await runnerCancelled.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(StatusCodes.Status499ClientClosedRequest, await recorder.FinalStatus.WaitAsync(TimeSpan.FromSeconds(10), Ct));
        Assert.DoesNotContain(factory.Services.GetFakeLogCollector().GetSnapshot(), record => record.Level >= LogLevel.Error);
    }

    private async Task<string> AssertProblemAsync(HttpStatusCode expectedStatus, string expectedCode)
    {
        using var client = _factory.CreateClient();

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
        private readonly TaskCompletionSource<int> _finalStatus = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<int> FinalStatus => _finalStatus.Task;

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, nextMiddleware) =>
            {
                try
                {
                    await nextMiddleware(context);
                }
                finally
                {
                    _finalStatus.TrySetResult(context.Response.StatusCode);
                }
            });
            next(app);
        };
    }
}
