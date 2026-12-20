using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Renault;

/// <summary>
/// A failed Kamereon response → our error code (ADR 0009, "Error codes"). Rules key on
/// <c>errors[0].errorCode</c>, never on the HTTP status: no source records the statuses that come
/// with these codes, so the upstream fixtures are served with several.
/// </summary>
public sealed class RenaultErrorClassifierTests
{
    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(400)]
    public void Unauthorized_asks_for_a_retry_with_a_fresh_jwt_whatever_the_status(int status)
    {
        var error = Classify("upstream/kamereon/unauthorized.json", status);

        Assert.True(error.RetryWithFreshJwt);
        Assert.Equal("err.func.wired.unauthorized", error.RenaultErrorCode);
    }

    [Fact]
    public void Unauthorized_is_upstream_error_once_the_retry_is_spent()
    {
        var error = Classify("upstream/kamereon/unauthorized.json", 401);

        // Gigya just accepted the token, so re-login (auth_required) is not the obvious fix.
        Assert.Equal(ApiErrorCodes.UpstreamError, error.ApiErrorCode);
    }

    [Theory]
    [InlineData(429)]
    [InlineData(403)]
    [InlineData(500)]
    public void Overloaded_is_rate_limited_whatever_the_status(int status)
    {
        var error = Classify("upstream/kamereon/quota-limit.json", status);

        Assert.Equal(ApiErrorCodes.RateLimited, error.ApiErrorCode);
        Assert.False(error.RetryWithFreshJwt);
        Assert.Equal("err.func.wired.overloaded", error.RenaultErrorCode);
    }

    [Theory]
    [InlineData(502, "<html><body><h1>502 Bad Gateway</h1></body></html>")]
    [InlineData(500, "")]
    [InlineData(500, "null")]
    [InlineData(500, "{}")]
    [InlineData(500, """{"errors": []}""")]
    [InlineData(500, """{"errors": [{}]}""")]
    [InlineData(500, """{"errors": [{"errorCode": 1}]}""")]
    [InlineData(404, """{"errors": [{"errorCode": "err.func.wired.notFound"}]}""")]
    public void Any_other_failure_is_upstream_error(int status, string body)
    {
        var error = RenaultErrorClassifier.Classify(status, body);

        Assert.Equal(ApiErrorCodes.UpstreamError, error.ApiErrorCode);
        Assert.False(error.RetryWithFreshJwt);
    }

    [Fact]
    public void Only_the_first_error_counts()
    {
        var error = RenaultErrorClassifier.Classify(
            500,
            """{"errors": [{"errorCode": "err.tech.500"}, {"errorCode": "err.func.wired.overloaded"}]}"""
        );

        Assert.Equal(ApiErrorCodes.UpstreamError, error.ApiErrorCode);
        Assert.Equal("err.tech.500", error.RenaultErrorCode);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(204)]
    public void A_success_status_is_not_classified(int status) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => RenaultErrorClassifier.Classify(status, "{}"));

    private static KamereonError Classify(string fixture, int status)
    {
        var response = Fixtures.Response(fixture, status);
        return RenaultErrorClassifier.Classify(response.Status, response.Body);
    }
}
