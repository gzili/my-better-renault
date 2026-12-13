using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests.Renault;

// Inputs are obviously fake. When real Renault error bodies are captured, add sanitized cases here.
public sealed class LogRedactorTests
{
    [Theory]
    [InlineData("vin VF1AAAAA000000000 not found", "vin [VIN] not found")]
    [InlineData("VF1AAAAA000000000", "[VIN]")]
    [InlineData("(VF1AAAAA000000000)", "([VIN])")]
    [InlineData("WVWZZZ1KZ6W000000 and VF1AAAAA000000000", "[VIN] and [VIN]")]
    public void Redacts_vin_like_strings(string input, string expected) =>
        Assert.Equal(expected, LogRedactor.Redact(input));

    [Theory]
    [InlineData("VF1AAAAA0000000001")] // 18 characters: not a whole VIN-like word
    [InlineData("XVF1AAAAA000000000")]
    [InlineData("vf1aaaaa000000000")] // VINs are upper case
    [InlineData("VF1AAAAAI00000000")] // I, O and Q never appear in VINs
    public void Keeps_strings_that_only_contain_a_vin_like_part(string input) =>
        Assert.Equal(input, LogRedactor.Redact(input));

    [Fact]
    public void Redacts_account_and_car_path_segments()
    {
        const string input =
            "GET https://example.invalid/commerce/v1/accounts/abc-123/kamereon/kca/car-adapter/v1/cars/car_42/hvac-status failed";

        Assert.Equal(
            "GET https://example.invalid/commerce/v1/accounts/[REDACTED]/kamereon/kca/car-adapter/v1/cars/[REDACTED]/hvac-status failed",
            LogRedactor.Redact(input));
    }

    [Fact]
    public void Redacts_path_segment_at_end_of_url_and_before_query()
    {
        Assert.Equal("/accounts/[REDACTED]", LogRedactor.Redact("/accounts/abc"));
        Assert.Equal("/cars/[REDACTED]?country=XX", LogRedactor.Redact("/cars/abc?country=XX"));
    }

    [Fact]
    public void Redacts_jwt_like_tokens()
    {
        const string input = "Authorization: Bearer eyJhbGciOiJub25lIn0.eyJzdWIiOiJmYWtlIn0.c2lnbmF0dXJl end";

        Assert.Equal("Authorization: Bearer [JWT] end", LogRedactor.Redact(input));
    }

    [Fact]
    public void Redacts_gigya_session_tokens()
    {
        Assert.Equal("token [TOKEN] used", LogRedactor.Redact("token st2.fake-Session_Token.value123 used"));
    }

    [Theory]
    [InlineData("login failed for someone@example.com.", "login failed for [EMAIL].")]
    [InlineData("<first.last+tag@sub.example.org>", "<[EMAIL]>")]
    public void Redacts_email_addresses(string input, string expected) =>
        Assert.Equal(expected, LogRedactor.Redact(input));

    [Theory]
    [InlineData("accountId=abc123&x=1", "accountId=[REDACTED]&x=1")]
    [InlineData("login_token=abc.def ok", "login_token=[REDACTED] ok")]
    [InlineData("id_token=abc;", "id_token=[REDACTED];")]
    [InlineData("cookie=gmid=abc", "cookie=[REDACTED]")]
    [InlineData("password=hunter2", "password=[REDACTED]")]
    [InlineData("Password=hunter2", "Password=[REDACTED]")]
    public void Redacts_sensitive_key_equals_value_pairs(string input, string expected) =>
        Assert.Equal(expected, LogRedactor.Redact(input));

    [Theory]
    [InlineData("""{"accountId": "abc123", "x": 1}""", """{"accountId": "[REDACTED]", "x": 1}""")]
    [InlineData("""{"login_token":"abc"}""", """{"login_token":"[REDACTED]"}""")]
    [InlineData("""{"password": "with \"quotes\" inside"}""", """{"password": "[REDACTED]"}""")]
    [InlineData("{'id_token': 'abc', 'cookie': 'xyz'}", "{'id_token': '[REDACTED]', 'cookie': '[REDACTED]'}")]
    public void Redacts_sensitive_quoted_json_and_python_values(string input, string expected) =>
        Assert.Equal(expected, LogRedactor.Redact(input));

    [Theory]
    [InlineData("request 3f2b8c1e-9a4d-4c5b-8e7f-0a1b2c3d4e5f failed")] // request IDs are useful
    [InlineData("apikey=3_fakePublicApiKey")] // Gigya apikey is public (in the library source)
    [InlineData("Traceback (most recent call last):\n  File \"cli.py\", line 12\nKeyError: 'data'")]
    [InlineData("")]
    public void Keeps_non_sensitive_text(string input) =>
        Assert.Equal(input, LogRedactor.Redact(input));

    [Fact]
    public void Truncates_after_redacting()
    {
        var result = LogRedactor.RedactAndTruncate("VF1AAAAA000000000 " + new string('x', 100), 10);

        Assert.Equal("[VIN] xxxx…", result);
    }

    [Fact]
    public void Does_not_truncate_short_text()
    {
        Assert.Equal("short", LogRedactor.RedactAndTruncate("short", 10));
    }
}
