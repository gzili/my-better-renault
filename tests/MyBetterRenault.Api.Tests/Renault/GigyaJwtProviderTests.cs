using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Renault;

/// <summary>
/// The Gigya JWT (ADR 0009, "JWT"): the fetch request, its lifetime on the app's clock, single-flight
/// fetching, invalidation, Gigya's error codes and the fetch log line.
/// </summary>
public sealed class GigyaJwtProviderTests : IDisposable
{
    // Gigya's clock, deliberately far from the app's: only exp − iat matters.
    private const long JwtIssuedAt = 1_700_000_000;

    private readonly TestCredentialFile _file = new();
    private readonly StubHttpHandler _gigya = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeLogger<GigyaJwtProvider> _logger = new();
    private readonly GigyaJwtProvider _provider;

    public GigyaJwtProviderTests()
    {
        _provider = new GigyaJwtProvider(
            new StubHttpClientFactory(
                new Dictionary<string, HttpMessageHandler> { [GigyaJwtProvider.HttpClientName] = _gigya }
            ),
            new CredentialFile(_file.Path),
            RenaultLimits.Default,
            _time,
            _logger
        );
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Real time: a call the fake clock fails to time out should fail the test, not hang it.
    private static TimeSpan Guard => TimeSpan.FromSeconds(10);

    public void Dispose() => _file.Dispose();

    // The request

    [Fact]
    public async Task Fetches_with_a_form_post_to_accounts_get_jwt()
    {
        RespondJwt(Jwt());

        await _provider.GetAsync(Ct);

        var request = Assert.Single(_gigya.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://gigya.example.test/accounts.getJWT", request.Uri.ToString());
        Assert.Equal("application/x-www-form-urlencoded", request.Headers["Content-Type"]);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["ApiKey"] = TestCredentialFile.GigyaApiKey,
                ["login_token"] = TestCredentialFile.LoginToken,
                ["fields"] = "data.personId,data.gigyaDataCenter",
                ["expiration"] = "900",
            },
            Form(request)
        );
    }

    [Fact]
    public async Task Returns_the_id_token()
    {
        var jwt = Jwt();
        RespondJwt(jwt);

        Assert.Equal(jwt, await _provider.GetAsync(Ct));
    }

    // Lifetime

    [Fact]
    public async Task Reuses_the_jwt_until_60_seconds_before_its_lifetime_ends()
    {
        var jwt = Jwt(lifetimeSeconds: 900);
        RespondJwt(jwt);
        await _provider.GetAsync(Ct);

        _time.Advance(TimeSpan.FromSeconds(839));

        Assert.Equal(jwt, await _provider.GetAsync(Ct));
        Assert.Single(_gigya.Requests);
    }

    [Fact]
    public async Task Fetches_again_once_the_jwt_is_stale()
    {
        RespondJwt(Jwt(lifetimeSeconds: 900, subject: "first"));
        var second = Jwt(lifetimeSeconds: 900, subject: "second");
        RespondJwt(second);
        await _provider.GetAsync(Ct);

        _time.Advance(TimeSpan.FromSeconds(840));

        Assert.Equal(second, await _provider.GetAsync(Ct));
        Assert.Equal(2, _gigya.Requests.Count);
    }

    [Fact]
    public async Task Lifetime_is_what_gigya_granted_not_what_was_requested()
    {
        RespondJwt(Jwt(lifetimeSeconds: 300, subject: "first"));
        RespondJwt(Jwt(lifetimeSeconds: 300, subject: "second"));
        await _provider.GetAsync(Ct);

        _time.Advance(TimeSpan.FromSeconds(239));
        await _provider.GetAsync(Ct);
        Assert.Single(_gigya.Requests);

        _time.Advance(TimeSpan.FromSeconds(1));
        await _provider.GetAsync(Ct);
        Assert.Equal(2, _gigya.Requests.Count);
    }

    // Single flight

    [Fact]
    public async Task Concurrent_callers_share_one_fetch()
    {
        var jwt = Jwt();
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        _gigya.RespondAfter(release.Task, started, 200, TestJwt.GigyaSuccessBody(jwt));

        var callers = Enumerable.Range(0, 5).Select(_ => _provider.GetAsync(Ct)).ToList();
        await started.Task.WaitAsync(Guard, Ct);
        release.SetResult();

        Assert.All(await Task.WhenAll(callers), result => Assert.Equal(jwt, result));
        Assert.Single(_gigya.Requests);
    }

    [Fact]
    public async Task A_cancelled_caller_does_not_abort_the_fetch_for_the_others()
    {
        var jwt = Jwt();
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        _gigya.RespondAfter(release.Task, started, 200, TestJwt.GigyaSuccessBody(jwt));
        using var leaving = new CancellationTokenSource();

        var leaver = _provider.GetAsync(leaving.Token);
        var stayer = _provider.GetAsync(Ct);
        await started.Task.WaitAsync(Guard, Ct);
        await leaving.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => leaver);
        release.SetResult();

        Assert.Equal(jwt, await stayer);
        Assert.Single(_gigya.Requests);
    }

    [Fact]
    public async Task A_fetch_that_outlasts_the_operation_timeout_is_upstream_timeout()
    {
        var started = new TaskCompletionSource();
        _gigya.Hang(started);

        var call = _provider.GetAsync(CancellationToken.None);
        await started.Task.WaitAsync(Guard, Ct);
        _time.Advance(RenaultLimits.Default.OperationTimeout);

        var exception = await Assert.ThrowsAsync<RenaultException>(() => call.WaitAsync(Guard, Ct));
        Assert.Equal(ApiErrorCodes.UpstreamTimeout, exception.Code);
    }

    // Invalidation

    [Fact]
    public async Task Invalidating_the_current_jwt_fetches_a_new_one()
    {
        var first = Jwt(subject: "first");
        var second = Jwt(subject: "second");
        RespondJwt(first);
        RespondJwt(second);
        await _provider.GetAsync(Ct);

        _provider.Invalidate(first);

        Assert.Equal(second, await _provider.GetAsync(Ct));
        Assert.Equal(2, _gigya.Requests.Count);
    }

    [Fact]
    public async Task Invalidating_an_old_jwt_keeps_the_current_one()
    {
        var first = Jwt(subject: "first");
        var second = Jwt(subject: "second");
        RespondJwt(first);
        RespondJwt(second);
        await _provider.GetAsync(Ct);
        _provider.Invalidate(first);
        await _provider.GetAsync(Ct);

        // A second request rejected with the first JWT, arriving late.
        _provider.Invalidate(first);

        Assert.Equal(second, await _provider.GetAsync(Ct));
        Assert.Equal(2, _gigya.Requests.Count);
    }

    [Fact]
    public async Task A_new_login_token_in_the_file_fetches_with_it()
    {
        RespondJwt(Jwt(subject: "first"));
        var second = Jwt(subject: "second");
        RespondJwt(second);
        await _provider.GetAsync(Ct);
        var content = TestCredentialFile.Valid();
        content["gigya_login_token"] = "fake-login-token-after-relogin";
        _file.Write(content);

        Assert.Equal(second, await _provider.GetAsync(Ct));
        Assert.Equal("fake-login-token-after-relogin", Form(_gigya.Requests[1])["login_token"]);
    }

    [Fact]
    public async Task A_credential_problem_fails_without_calling_gigya()
    {
        File.Delete(_file.Path);

        var exception = await Assert.ThrowsAsync<RenaultException>(() => _provider.GetAsync(Ct));

        Assert.Equal(ApiErrorCodes.RenaultNotConfigured, exception.Code);
        Assert.Empty(_gigya.Requests);
    }

    // Errors

    [Theory]
    [InlineData("upstream/gigya/get-jwt.403005.json", 200)]
    [InlineData("upstream/gigya/get-jwt.403013.json", 200)]
    [InlineData("upstream/gigya/get-jwt.403005.json", 403)]
    [InlineData("upstream/gigya/get-jwt.403013.json", 403)]
    public async Task A_rejected_login_token_is_auth_required_whatever_the_status(string fixture, int status)
    {
        _gigya.RespondFixture(fixture, status);

        var exception = await Assert.ThrowsAsync<RenaultException>(() => _provider.GetAsync(Ct));

        Assert.Equal(ApiErrorCodes.AuthRequired, exception.Code);
    }

    [Fact]
    public async Task Another_gigya_error_code_is_upstream_error()
    {
        // The 403005 fixture with a code no rule covers.
        var body = JsonNode.Parse(Fixtures.Response("upstream/gigya/get-jwt.403005.json", 200).Body)!;
        body["errorCode"] = 500001;
        _gigya.Respond(200, body.ToJsonString());

        var exception = await Assert.ThrowsAsync<RenaultException>(() => _provider.GetAsync(Ct));

        Assert.Equal(ApiErrorCodes.UpstreamError, exception.Code);
    }

    [Theory]
    [InlineData(502, "<html><body>Bad Gateway</body></html>")]
    [InlineData(200, "")]
    [InlineData(200, "null")]
    [InlineData(200, "[]")]
    [InlineData(200, """{"id_token": "x"}""")]
    public async Task A_response_without_a_gigya_error_code_is_upstream_error(int status, string body)
    {
        _gigya.Respond(status, body);

        var exception = await Assert.ThrowsAsync<RenaultException>(() => _provider.GetAsync(Ct));

        Assert.Equal(ApiErrorCodes.UpstreamError, exception.Code);
    }

    [Fact]
    public async Task Error_code_zero_on_a_failed_status_is_upstream_error()
    {
        _gigya.Respond(500, TestJwt.GigyaSuccessBody(Jwt()));

        var exception = await Assert.ThrowsAsync<RenaultException>(() => _provider.GetAsync(Ct));

        Assert.Equal(ApiErrorCodes.UpstreamError, exception.Code);
    }

    [Fact]
    public async Task A_network_failure_is_upstream_error()
    {
        _gigya.Throw(
            new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused (gigya.example.test:443)")
        );

        var exception = await Assert.ThrowsAsync<RenaultException>(() => _provider.GetAsync(Ct));

        Assert.Equal(ApiErrorCodes.UpstreamError, exception.Code);
    }

    public static TheoryData<string> TokensWithoutLifetime =>
        new()
        {
            "sample-jwt-token", // the upstream fixture's own placeholder
            TestJwt.WithPayload("""{"exp":1700000900}"""),
            TestJwt.WithPayload("""{"iat":1700000000}"""),
            TestJwt.WithPayload("""{"iat":"1700000000","exp":1700000900}"""),
            TestJwt.WithPayload("not json"),
            "eyJhbGciOiJSUzI1NiJ9.!!!.fake-signature",
        };

    [Theory]
    [MemberData(nameof(TokensWithoutLifetime))]
    public async Task A_token_without_iat_and_exp_is_upstream_error(string idToken)
    {
        _gigya.Respond(200, TestJwt.GigyaSuccessBody(idToken));

        var exception = await Assert.ThrowsAsync<RenaultException>(() => _provider.GetAsync(Ct));

        Assert.Equal(ApiErrorCodes.UpstreamError, exception.Code);
    }

    [Fact]
    public async Task A_failed_fetch_is_not_cached()
    {
        _gigya.RespondFixture("upstream/gigya/get-jwt.403005.json", 200);
        var jwt = Jwt();
        RespondJwt(jwt);
        await Assert.ThrowsAsync<RenaultException>(() => _provider.GetAsync(Ct));

        Assert.Equal(jwt, await _provider.GetAsync(Ct));
    }

    // Logging

    [Fact]
    public async Task Logs_one_line_per_fetch_with_duration_outcome_and_lifetime()
    {
        RespondJwt(Jwt(lifetimeSeconds: 900));

        await _provider.GetAsync(Ct);
        await _provider.GetAsync(Ct);

        var entry = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Equal("succeeded", entry.GetStructuredStateValue("Outcome"));
        Assert.Equal("900", entry.GetStructuredStateValue("LifetimeSeconds"));
        Assert.NotNull(entry.GetStructuredStateValue("DurationMs"));
        Assert.Null(entry.GetStructuredStateValue("ErrorCode"));
    }

    [Fact]
    public async Task A_failed_fetch_logs_gigya_error_code_and_details_but_never_the_body()
    {
        _gigya.RespondFixture("upstream/gigya/get-jwt.403005.json", 200);

        await Assert.ThrowsAsync<RenaultException>(() => _provider.GetAsync(Ct));

        var entry = Assert.Single(_logger.Collector.GetSnapshot());
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Equal("failed", entry.GetStructuredStateValue("Outcome"));
        Assert.Equal("403005", entry.GetStructuredStateValue("GigyaErrorCode"));
        Assert.Equal("Unauthorized user", entry.GetStructuredStateValue("GigyaErrorDetails"));
        Assert.Equal(ApiErrorCodes.AuthRequired, entry.GetStructuredStateValue("ErrorCode"));
        Assert.DoesNotContain("782cef59173646f1840134cdaec798f0", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Never_logs_the_jwt_the_token_the_api_key_or_the_url()
    {
        var jwt = Jwt();
        RespondJwt(jwt);
        _gigya.Respond(500, "{}");

        await _provider.GetAsync(Ct);
        _provider.Invalidate(jwt);
        await Assert.ThrowsAsync<RenaultException>(() => _provider.GetAsync(Ct));

        LogAssert.ContainsNoSecrets(_logger.Collector.GetSnapshot(), jwt);
    }

    private static string Jwt(int lifetimeSeconds = 900, string subject = "jwt-1") =>
        TestJwt.Create(JwtIssuedAt, JwtIssuedAt + lifetimeSeconds, subject);

    private void RespondJwt(string jwt) => _gigya.Respond(200, TestJwt.GigyaSuccessBody(jwt));

    private static Dictionary<string, string> Form(RecordedRequest request) =>
        request
            .Body!.Split('&')
            .Select(pair => pair.Split('='))
            .ToDictionary(
                pair => Uri.UnescapeDataString(pair[0]),
                pair => Uri.UnescapeDataString(pair[1].Replace('+', ' '))
            );
}
