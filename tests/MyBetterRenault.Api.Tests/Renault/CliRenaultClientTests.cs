using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Renault;

/// <summary>
/// What the client decides for every call: CLI arguments, how output and exit codes are classified,
/// and the log lines. Routes, HTTP statuses and cancellation are covered by the endpoint tests.
/// </summary>
public sealed class CliRenaultClientTests
{
    private const string Vin = "VF1AAAAA000000000";

    private readonly ScriptedCliRunner _runner = new();
    private readonly FakeLogger<CliRenaultClient> _logger = new();
    private readonly CliRenaultClient _client;

    public CliRenaultClientTests()
    {
        _client = new CliRenaultClient(_runner, _logger);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Arguments

    [Fact]
    public async Task Hvac_status_runs_http_get_on_the_v1_hvac_status_path_and_never_passes_log()
    {
        _runner.ReturnsFixture("kamereon/hvac-status.on.json");

        await _client.GetHvacStatusAsync(Ct);

        var args = Assert.Single(_runner.Calls);
        Assert.Equal(["--json", "http", "get", CliRenaultClient.HvacStatusPath], args);
        Assert.Equal(
            "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v1/cars/{vin}/hvac-status",
            CliRenaultClient.HvacStatusPath);
    }

    [Fact]
    public async Task Battery_status_runs_http_get_on_the_v2_battery_status_path_and_never_passes_log()
    {
        _runner.ReturnsFixture("kamereon/battery-status.unplugged.json");

        await _client.GetBatteryStatusAsync(Ct);

        var args = Assert.Single(_runner.Calls);
        Assert.Equal(["--json", "http", "get", CliRenaultClient.BatteryStatusPath], args);
        Assert.Equal(
            "/commerce/v1/accounts/{account_id}/kamereon/kca/car-adapter/v2/cars/{vin}/battery-status",
            CliRenaultClient.BatteryStatusPath);
    }

    [Theory]
    [InlineData(18)]
    [InlineData(21)]
    [InlineData(25)]
    public async Task Start_runs_hvac_start_with_the_temperature(int temperature)
    {
        _runner.Returns(0, "{}");

        await _client.StartHvacAsync(temperature);

        var args = Assert.Single(_runner.Calls);
        Assert.Equal(["--json", "hvac", "start", "--temperature", temperature.ToString(CultureInfo.InvariantCulture)], args);
    }

    [Fact]
    public async Task Stop_runs_hvac_cancel()
    {
        _runner.Returns(0, "{}");

        await _client.StopHvacAsync();

        var args = Assert.Single(_runner.Calls);
        Assert.Equal(["--json", "hvac", "cancel"], args);
    }

    // Output and exit codes

    // What breaks the contract is specified by KamereonAttributesReaderTests.
    [Theory]
    [InlineData("hvac-status")]
    [InlineData("battery-status")]
    public async Task Status_output_that_breaks_the_contract_is_unexpected_response(string operation)
    {
        _runner.Returns(0, "not json");

        var exception = await Assert.ThrowsAsync<RenaultException>(() => GetStatusAsync(operation));

        Assert.Equal(ApiErrorCodes.UnexpectedResponse, exception.Code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"unexpected": true}""")]
    public async Task Commands_ignore_stdout_when_the_cli_exits_zero(string stdout)
    {
        _runner.Returns(0, stdout);
        _runner.Returns(0, stdout);

        await _client.StartHvacAsync(21);
        await _client.StopHvacAsync();

        Assert.DoesNotContain(_logger.Collector.GetSnapshot(), record => record.Level >= LogLevel.Warning);
    }

    [Theory]
    [InlineData("hvac-status")]
    [InlineData("battery-status")]
    [InlineData("hvac-start")]
    [InlineData("hvac-stop")]
    public async Task Non_zero_exit_is_upstream_error(string operation)
    {
        _runner.Returns(1, stderr: $"Error: car {Vin} not reachable");

        var exception = await Assert.ThrowsAsync<RenaultException>(() => RunAsync(operation));

        Assert.Equal(ApiErrorCodes.UpstreamError, exception.Code);
    }

    // Logging

    [Fact]
    public async Task Status_logs_one_information_entry_per_cli_call()
    {
        _runner.ReturnsFixture("kamereon/hvac-status.on.json");

        await _client.GetHvacStatusAsync(Ct);

        var entry = Assert.Single(Logs(), record => record.Level == LogLevel.Information);
        Assert.Equal("hvac-status", entry.GetStructuredStateValue("Operation"));
        Assert.Equal("0", entry.GetStructuredStateValue("ExitCode"));
        Assert.Null(entry.GetStructuredStateValue("ErrorCode"));
        Assert.Null(entry.GetStructuredStateValue("Temperature"));
        Assert.NotNull(entry.GetStructuredStateValue("ElapsedMs"));
        Assert.NotNull(entry.GetStructuredStateValue("CliDurationMs"));
        Assert.DoesNotContain(Logs(), record => record.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Hvac_status_logs_renault_attributes_as_received_but_not_the_envelope()
    {
        _runner.ReturnsFixture("kamereon/hvac-status.on.json");

        await _client.GetHvacStatusAsync(Ct);

        var entry = Assert.Single(Logs(), record => record.Level == LogLevel.Information);
        Assert.Equal(
            """{"internalTemperature":-5.0,"hvacStatus":"on","socThreshold":15.0,"lastUpdateTime":"2026-12-01T06:24:22Z"}""",
            entry.GetStructuredStateValue("Attributes"));
        AssertVinNeverLogged();
    }

    [Fact]
    public async Task Failed_call_logs_exit_code_and_redacted_stderr()
    {
        _runner.Returns(1, stderr: $"Error: car {Vin} not reachable");

        await Assert.ThrowsAsync<RenaultException>(() => _client.GetHvacStatusAsync(Ct));

        var info = Assert.Single(Logs(), record => record.Level == LogLevel.Information);
        Assert.Equal("1", info.GetStructuredStateValue("ExitCode"));
        Assert.Equal(ApiErrorCodes.UpstreamError, info.GetStructuredStateValue("ErrorCode"));
        Assert.Null(info.GetStructuredStateValue("Attributes"));
        var warning = Assert.Single(Logs(), record => record.Level == LogLevel.Warning);
        Assert.Equal("Error: car [VIN] not reachable", warning.GetStructuredStateValue("Stderr"));
        AssertVinNeverLogged();
    }

    [Fact]
    public async Task Runner_error_is_logged_with_its_code_and_no_exit_code()
    {
        _runner.Throws(new RenaultException(ApiErrorCodes.UpstreamTimeout, "timed out"));

        await Assert.ThrowsAsync<RenaultException>(() => _client.GetHvacStatusAsync(Ct));

        var info = Assert.Single(Logs(), record => record.Level == LogLevel.Information);
        Assert.Null(info.GetStructuredStateValue("ExitCode"));
        Assert.Equal(ApiErrorCodes.UpstreamTimeout, info.GetStructuredStateValue("ErrorCode"));
    }

    [Fact]
    public async Task Start_logs_one_information_entry_with_the_temperature()
    {
        _runner.Returns(0, "{}");

        await _client.StartHvacAsync(21);

        var entry = Assert.Single(Logs(), record => record.Level == LogLevel.Information);
        Assert.Equal("hvac-start", entry.GetStructuredStateValue("Operation"));
        Assert.Equal("21", entry.GetStructuredStateValue("Temperature"));
        Assert.Equal("0", entry.GetStructuredStateValue("ExitCode"));
        Assert.Null(entry.GetStructuredStateValue("ErrorCode"));
        Assert.Null(entry.GetStructuredStateValue("Attributes"));
    }

    [Fact]
    public async Task Stop_logs_one_information_entry_without_a_temperature()
    {
        _runner.Returns(0, "{}");

        await _client.StopHvacAsync();

        var entry = Assert.Single(Logs(), record => record.Level == LogLevel.Information);
        Assert.Equal("hvac-stop", entry.GetStructuredStateValue("Operation"));
        Assert.Null(entry.GetStructuredStateValue("Temperature"));
        Assert.Equal("0", entry.GetStructuredStateValue("ExitCode"));
    }

    private Task GetStatusAsync(string operation) => operation switch
    {
        "hvac-status" => _client.GetHvacStatusAsync(Ct),
        "battery-status" => _client.GetBatteryStatusAsync(Ct),
        _ => throw new ArgumentOutOfRangeException(nameof(operation)),
    };

    private Task RunAsync(string operation) => operation switch
    {
        "hvac-start" => _client.StartHvacAsync(21),
        "hvac-stop" => _client.StopHvacAsync(),
        _ => GetStatusAsync(operation),
    };

    private IReadOnlyList<FakeLogRecord> Logs() => _logger.Collector.GetSnapshot();

    private void AssertVinNeverLogged() =>
        Assert.DoesNotContain(Logs(), record =>
            record.Message.Contains(Vin, StringComparison.Ordinal)
            || (record.StructuredState ?? []).Any(pair => pair.Value?.Contains(Vin, StringComparison.Ordinal) == true));
}
