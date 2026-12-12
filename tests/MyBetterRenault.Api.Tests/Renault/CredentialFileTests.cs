using System.Text.Json.Nodes;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Renault;

/// <summary>
/// The CLI's credential file, read-only (ADR 0009): which keys count, which failure gets which code,
/// and when the file is read again.
/// </summary>
public sealed class CredentialFileTests : IDisposable
{
    private readonly TestCredentialFile _file = new();
    private readonly CredentialFile _credentials;

    public CredentialFileTests()
    {
        _credentials = new CredentialFile(_file.Path);
    }

    public void Dispose() => _file.Dispose();

    [Fact]
    public void Reads_the_eight_keys_the_app_uses()
    {
        var credentials = _credentials.Read();

        Assert.Equal(TestCredentialFile.GigyaRootUrl, credentials.GigyaRootUrl);
        Assert.Equal(TestCredentialFile.GigyaApiKey, credentials.GigyaApiKey);
        Assert.Equal(TestCredentialFile.KamereonRootUrl, credentials.KamereonRootUrl);
        Assert.Equal(TestCredentialFile.KamereonApiKey, credentials.KamereonApiKey);
        Assert.Equal(TestCredentialFile.Country, credentials.Country);
        Assert.Equal(TestCredentialFile.LoginToken, credentials.LoginToken);
        Assert.Equal(TestCredentialFile.AccountId, credentials.AccountId);
        Assert.Equal(TestCredentialFile.Vin, credentials.Vin);
    }

    [Fact]
    public void Ignores_the_other_keys()
    {
        var content = new JsonObject
        {
            ["gigya-root-url"] = TestCredentialFile.GigyaRootUrl,
            ["gigya-api-key"] = TestCredentialFile.GigyaApiKey,
            ["kamereon-root-url"] = TestCredentialFile.KamereonRootUrl,
            ["kamereon-api-key"] = TestCredentialFile.KamereonApiKey,
            ["country"] = TestCredentialFile.Country,
            ["gigya_login_token"] = TestCredentialFile.LoginToken,
            ["accound-id"] = TestCredentialFile.AccountId,
            ["vin"] = TestCredentialFile.Vin,
            ["gigya_jwt"] = 42,
            ["something-new"] = new JsonObject { ["nested"] = true },
        };
        _file.Write(content);

        var credentials = _credentials.Read();

        Assert.Equal(TestCredentialFile.Vin, credentials.Vin);
    }

    [Fact]
    public void Never_shows_its_values_when_formatted()
    {
        var text = _credentials.Read().ToString();

        Assert.DoesNotContain(TestCredentialFile.LoginToken, text, StringComparison.Ordinal);
        Assert.DoesNotContain(TestCredentialFile.Vin, text, StringComparison.Ordinal);
        Assert.DoesNotContain(TestCredentialFile.GigyaApiKey, text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("gigya-root-url")]
    [InlineData("gigya-api-key")]
    [InlineData("kamereon-root-url")]
    [InlineData("kamereon-api-key")]
    [InlineData("country")]
    [InlineData("accound-id")]
    [InlineData("vin")]
    public void A_missing_key_other_than_the_token_is_renault_not_configured(string key)
    {
        var content = TestCredentialFile.Valid();
        content.Remove(key);
        _file.Write(content);

        var exception = Assert.Throws<RenaultException>(() => _credentials.Read());

        Assert.Equal(ApiErrorCodes.RenaultNotConfigured, exception.Code);
        Assert.Contains(key, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("vin", "\"\"")]
    [InlineData("vin", "null")]
    [InlineData("country", "33")]
    [InlineData("kamereon-root-url", "\"not a url\"")]
    [InlineData("gigya-root-url", "\"/relative\"")]
    [InlineData("gigya-root-url", "\"ftp://gigya.example.test\"")]
    public void An_unusable_value_is_renault_not_configured(string key, string jsonValue)
    {
        var content = TestCredentialFile.Valid();
        content[key] = JsonNode.Parse(jsonValue);
        _file.Write(content);

        var exception = Assert.Throws<RenaultException>(() => _credentials.Read());

        Assert.Equal(ApiErrorCodes.RenaultNotConfigured, exception.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_missing_login_token_is_auth_required(string? token)
    {
        var content = TestCredentialFile.Valid();
        if (token is null)
        {
            content.Remove("gigya_login_token");
        }
        else
        {
            content["gigya_login_token"] = token;
        }

        _file.Write(content);

        var exception = Assert.Throws<RenaultException>(() => _credentials.Read());

        Assert.Equal(ApiErrorCodes.AuthRequired, exception.Code);
    }

    [Fact]
    public void A_settings_problem_wins_over_a_missing_token()
    {
        var content = TestCredentialFile.Valid();
        content.Remove("gigya_login_token");
        content.Remove("vin");
        _file.Write(content);

        var exception = Assert.Throws<RenaultException>(() => _credentials.Read());

        Assert.Equal(ApiErrorCodes.RenaultNotConfigured, exception.Code);
    }

    [Fact]
    public void A_missing_file_is_renault_not_configured()
    {
        File.Delete(_file.Path);

        var exception = Assert.Throws<RenaultException>(() => _credentials.Read());

        Assert.Equal(ApiErrorCodes.RenaultNotConfigured, exception.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"vin": """)]
    public void A_file_that_is_not_a_json_object_is_renault_not_configured(string content)
    {
        _file.WriteRaw(content);

        var exception = Assert.Throws<RenaultException>(() => _credentials.Read());

        Assert.Equal(ApiErrorCodes.RenaultNotConfigured, exception.Code);
    }

    [Fact]
    public void A_failure_message_never_contains_the_file_content()
    {
        _file.WriteRaw($"{TestCredentialFile.LoginToken} {TestCredentialFile.Vin}");

        var exception = Assert.Throws<RenaultException>(() => _credentials.Read());

        Assert.DoesNotContain(TestCredentialFile.LoginToken, exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(TestCredentialFile.Vin, exception.ToString(), StringComparison.Ordinal);
    }

    // Change detection

    [Fact]
    public void An_unchanged_file_is_not_read_again()
    {
        _credentials.Read();
        var stamp = File.GetLastWriteTimeUtc(_file.Path);
        WriteWithSameLength("vin", "VF1BBBBB000000000");
        File.SetLastWriteTimeUtc(_file.Path, stamp);

        var credentials = _credentials.Read();

        Assert.Equal(TestCredentialFile.Vin, credentials.Vin);
    }

    [Fact]
    public void A_new_write_time_reads_the_file_again()
    {
        _credentials.Read();
        var stamp = File.GetLastWriteTimeUtc(_file.Path);
        WriteWithSameLength("vin", "VF1BBBBB000000000");
        File.SetLastWriteTimeUtc(_file.Path, stamp.AddSeconds(1));

        var credentials = _credentials.Read();

        Assert.Equal("VF1BBBBB000000000", credentials.Vin);
    }

    [Fact]
    public void A_new_length_reads_the_file_again()
    {
        _credentials.Read();
        var stamp = File.GetLastWriteTimeUtc(_file.Path);
        var content = TestCredentialFile.Valid();
        content["gigya_login_token"] = "a-longer-fake-login-token";
        _file.Write(content);
        File.SetLastWriteTimeUtc(_file.Path, stamp);

        var credentials = _credentials.Read();

        Assert.Equal("a-longer-fake-login-token", credentials.LoginToken);
    }

    [Fact]
    public void A_failed_read_is_not_cached()
    {
        var valid = TestCredentialFile.Valid().ToJsonString();
        _file.WriteRaw(new string('x', valid.Length));
        Assert.Throws<RenaultException>(() => _credentials.Read());
        var stamp = File.GetLastWriteTimeUtc(_file.Path);
        _file.WriteRaw(valid);
        File.SetLastWriteTimeUtc(_file.Path, stamp);

        var credentials = _credentials.Read();

        Assert.Equal(TestCredentialFile.Vin, credentials.Vin);
    }

    [Fact]
    public void A_file_broken_after_a_good_read_fails_instead_of_serving_the_old_snapshot()
    {
        _credentials.Read();
        _file.WriteRaw("not json");

        Assert.Throws<RenaultException>(() => _credentials.Read());
    }

    [Fact]
    public void A_missing_file_is_picked_up_once_it_appears()
    {
        File.Delete(_file.Path);
        Assert.Throws<RenaultException>(() => _credentials.Read());
        _file.Write(TestCredentialFile.Valid());

        var credentials = _credentials.Read();

        Assert.Equal(TestCredentialFile.Vin, credentials.Vin);
    }

    [Fact]
    public void Never_writes_the_file()
    {
        var stamp = DateTime.UtcNow.AddDays(-1);
        File.SetLastWriteTimeUtc(_file.Path, stamp);
        var bytes = File.ReadAllBytes(_file.Path);

        _credentials.Read();
        _credentials.Read();

        Assert.Equal(bytes, File.ReadAllBytes(_file.Path));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(_file.Path));
    }

    private void WriteWithSameLength(string key, string value)
    {
        var content = TestCredentialFile.Valid();
        Assert.Equal(content[key]!.GetValue<string>().Length, value.Length);
        content[key] = value;
        _file.Write(content);
    }
}
