using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Renault;

/// <summary>
/// The logging ban (ADR 0009, "Logging") across every log category, with the real credential file,
/// JWT provider and client: no VIN, account ID, API key, login token, JWT or URL ever reaches a log.
/// </summary>
public sealed class RenaultLoggingTests : IDisposable
{
    private const long JwtIssuedAt = 1_700_000_000;

    private readonly TestCredentialFile _file = new();
    private readonly StubHttpHandler _gigya = new();
    private readonly StubHttpHandler _kamereon = new();
    private readonly FakeLogCollector _logs = new();
    private readonly ILoggerFactory _loggerFactory;
    private readonly HttpRenaultClient _client;

    public RenaultLoggingTests()
    {
        _loggerFactory = LoggerFactory.Create(builder =>
            builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new FakeLoggerProvider(_logs))
        );
        var time = new FakeTimeProvider();
        var credentialFile = new CredentialFile(_file.Path);
        var httpClientFactory = new StubHttpClientFactory(
            new Dictionary<string, HttpMessageHandler>
            {
                [GigyaJwtProvider.HttpClientName] = _gigya,
                [HttpRenaultClient.HttpClientName] = _kamereon,
            }
        );
        var jwtProvider = new GigyaJwtProvider(
            httpClientFactory,
            credentialFile,
            RenaultLimits.Default,
            time,
            _loggerFactory.CreateLogger<GigyaJwtProvider>()
        );
        _client = new HttpRenaultClient(
            httpClientFactory,
            credentialFile,
            jwtProvider,
            RenaultLimits.Default,
            time,
            _loggerFactory.CreateLogger<HttpRenaultClient>()
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _client.Dispose();
        _loggerFactory.Dispose();
        _file.Dispose();
    }

    [Fact]
    public async Task A_jwt_fetch_a_rejected_jwt_and_a_retry_log_no_secret_and_no_url()
    {
        var first = TestJwt.Create(JwtIssuedAt, JwtIssuedAt + 900, "first");
        var second = TestJwt.Create(JwtIssuedAt, JwtIssuedAt + 900, "second");
        _gigya.Respond(200, TestJwt.GigyaSuccessBody(first));
        _gigya.Respond(200, TestJwt.GigyaSuccessBody(second));
        _kamereon.RespondFixture("upstream/kamereon/unauthorized.json", 401);
        _kamereon.Respond(
            200,
            """{"data":{"type":"HvacStart","id":"VF1AAAAA000000000","attributes":{"action":"start"}}}"""
        );
        _kamereon.RespondFixture("kamereon/hvac-status.on.json");
        _kamereon.RespondFixture("kamereon/soc-levels.json");
        _kamereon.Respond(200, "not json VF1AAAAA000000000");

        await _client.StartHvacAsync(21);
        await _client.GetHvacStatusAsync(Ct);
        await _client.GetBatteryLevelsAsync(Ct);
        await _client.SetBatteryLevelsAsync(20, 80);

        Assert.Equal(2, _gigya.Requests.Count);
        Assert.Equal(5, _kamereon.Requests.Count);
        var records = _logs.GetSnapshot();
        Assert.Contains(records, record => record.Category == typeof(GigyaJwtProvider).FullName);
        Assert.Contains(records, record => record.Category == typeof(HttpRenaultClient).FullName);
        LogAssert.ContainsNoSecrets(records, first, second);
    }

    [Fact]
    public async Task Failures_on_both_services_log_no_secret_and_no_url()
    {
        var jwt = TestJwt.Create(JwtIssuedAt, JwtIssuedAt + 900);
        _gigya.Respond(200, TestJwt.GigyaSuccessBody(jwt));
        _kamereon.Respond(
            500,
            """
            {
              "errors": [
                {
                  "errorCode": "err.tech.500",
                  "errorMessage": "/accounts/ACCOUNT_ID/cars/VF1AAAAA000000000"
                }
              ]
            }
            """
        );
        _kamereon.Throw(
            new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused (kamereon.example.test:443)")
        );
        _kamereon.Respond(200, "not json VF1AAAAA000000000");

        await Assert.ThrowsAsync<RenaultException>(() => _client.GetHvacStatusAsync(Ct));
        await Assert.ThrowsAsync<RenaultException>(() => _client.StopHvacAsync());
        await Assert.ThrowsAsync<RenaultException>(() => _client.GetBatteryStatusAsync(Ct));

        // Gigya rejects the login token on the next fetch.
        var content = TestCredentialFile.Valid();
        content["gigya_login_token"] = "fake-login-token-2";
        _file.Write(content);
        _gigya.RespondFixture("upstream/gigya/get-jwt.403005.json", 200);
        await Assert.ThrowsAsync<RenaultException>(() => _client.GetHvacStatusAsync(Ct));

        Assert.NotEmpty(_logs.GetSnapshot());
        LogAssert.ContainsNoSecrets(_logs.GetSnapshot(), jwt, "fake-login-token-2");
    }
}
