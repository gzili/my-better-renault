using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Renault;

/// <summary>
/// Strict reading of a successful status response's Kamereon envelope, shared by both clients:
/// what is accepted, what is <c>unexpected_response</c>, and what gets logged.
/// </summary>
public sealed class KamereonAttributesReaderTests
{
    private const string Vin = "VF1AAAAA000000000";

    private readonly FakeLogger _logger = new();

    [Fact]
    public void Hvac_status_returns_the_attributes_of_a_real_capture()
    {
        var (attributes, _) = Read<HvacStatusAttributes>(Fixtures.Response("kamereon/hvac-status.on.json").Body);

        Assert.Equal(15.0, attributes.SocThreshold);
    }

    [Fact]
    public void Status_accepts_fields_the_app_does_not_read()
    {
        var (attributes, _) = Read<HvacStatusAttributes>(
            Envelope("""{"internalTemperature": -5.0, "hvacStatus": "on", "socThreshold": 15.0, "lastUpdateTime": "2026-12-01T06:24:22Z", "newField": [1, 2]}"""));

        Assert.Equal(-5.0, attributes.InternalTemperature);
    }

    [Theory]
    [InlineData(""", "plugStatus": null, "chargingStatus": null, "chargingRemainingTime": null, "chargingRemainingTimeLastUpdateDateTime": null""")]
    [InlineData("")]
    public void Battery_status_reads_missing_or_null_charge_fields(string chargeMembers)
    {
        // The mapping turns them into an unknown charge state; the battery values must survive.
        var (attributes, _) = Read<BatteryStatusAttributes>(
            Envelope($$"""{"timestamp": "2026-11-30T14:42:22Z", "batteryLevel": 85, "batteryAutonomy": 241{{chargeMembers}}}"""));

        Assert.Equal(85, attributes.BatteryLevel);
    }

    [Fact]
    public void Levels_are_read_from_a_body_without_the_envelope()
    {
        var (levels, logged) = ReadLevels(Fixtures.Response("kamereon/soc-levels.json").Body);

        Assert.Equal(new KamereonSocLevelsResponse(new(2026, 12, 7, 20, 31, 44, TimeSpan.Zero), SocMin: 15, SocTarget: 80), levels);
        Assert.Equal("""{"lastEnergyUpdateTimestamp":"2026-12-07T20:31:44Z","socMin":15,"socTarget":80}""", logged);
        Assert.Empty(Logs());
    }

    public static TheoryData<string, string> UnexpectedOutputs => new()
    {
        // The envelope
        { "hvac-status", "" },
        { "hvac-status", "not json" },
        { "hvac-status", "null" },
        { "hvac-status", "{}" },
        { "hvac-status", """{"data": null}""" },
        { "hvac-status", """{"data": {}}""" },
        { "hvac-status", """{"data": {"attributes": null}}""" },
        { "battery-status", "not json" },
        { "battery-status", """{"data": {"attributes": null}}""" },

        // A field the app reads is missing, null or of the wrong type
        { "hvac-status", Envelope("""{"internalTemperature": -5.0, "hvacStatus": "on", "lastUpdateTime": "2026-12-01T06:24:22Z"}""") },
        { "hvac-status", Envelope("""{"internalTemperature": null, "hvacStatus": "on", "socThreshold": 15.0, "lastUpdateTime": "2026-12-01T06:24:22Z"}""") },
        { "hvac-status", Envelope("""{"internalTemperature": -5.0, "hvacStatus": "on", "socThreshold": 15.0}""") },
        { "hvac-status", Envelope("""{"internalTemperature": "cold", "hvacStatus": "on", "socThreshold": 15.0, "lastUpdateTime": "2026-12-01T06:24:22Z"}""") },
        { "battery-status", Envelope("""{"timestamp": "2026-11-30T14:42:22Z", "batteryAutonomy": 241}""") },
        { "battery-status", Envelope("""{"timestamp": "2026-11-30T14:42:22Z", "batteryLevel": 85, "batteryAutonomy": null}""") },
        { "battery-status", Envelope("""{"timestamp": 1, "batteryLevel": 85, "batteryAutonomy": 241}""") },
        { "battery-status", Envelope("""{"timestamp": "2026-11-30T14:42:22Z", "batteryLevel": "full", "batteryAutonomy": 241}""") },

        // A charge field may be missing or null, but not of another type
        { "battery-status", Envelope("""{"timestamp": "2026-11-30T14:42:22Z", "batteryLevel": 85, "batteryAutonomy": 241, "plugStatus": "plugged"}""") },
        { "battery-status", Envelope("""{"timestamp": "2026-11-30T14:42:22Z", "batteryLevel": 85, "batteryAutonomy": 241, "chargingStatus": "1.0"}""") },
        { "battery-status", Envelope("""{"timestamp": "2026-11-30T14:42:22Z", "batteryLevel": 85, "batteryAutonomy": 241, "chargingRemainingTime": "85"}""") },
        { "battery-status", Envelope("""{"timestamp": "2026-11-30T14:42:22Z", "batteryLevel": 85, "batteryAutonomy": 241, "chargingRemainingTimeLastUpdateDateTime": 5}""") },

        // The levels: a flat object, every field required
        { "soc-levels", "" },
        { "soc-levels", "not json" },
        { "soc-levels", "null" },
        { "soc-levels", "[]" },
        { "soc-levels", "15" },
        { "soc-levels", "{}" },
        { "soc-levels", Envelope("""{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socMin": 15, "socTarget": 80}""") },
        { "soc-levels", """{"socMin": 15, "socTarget": 80}""" },
        { "soc-levels", """{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socTarget": 80}""" },
        { "soc-levels", """{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socMin": 15, "socTarget": null}""" },
        { "soc-levels", """{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socMin": "15", "socTarget": 80}""" },
        { "soc-levels", """{"lastEnergyUpdateTimestamp": 1, "socMin": 15, "socTarget": 80}""" },

        // hvacStatus is "on" or "off", nothing else
        { "hvac-status", Envelope("""{"internalTemperature": -5.0, "hvacStatus": "pending", "socThreshold": 15.0, "lastUpdateTime": "2026-12-01T06:24:22Z"}""") },
        { "hvac-status", Envelope("""{"internalTemperature": -5.0, "hvacStatus": "", "socThreshold": 15.0, "lastUpdateTime": "2026-12-01T06:24:22Z"}""") },
        { "hvac-status", Envelope("""{"internalTemperature": -5.0, "hvacStatus": 1, "socThreshold": 15.0, "lastUpdateTime": "2026-12-01T06:24:22Z"}""") },
        { "hvac-status", Envelope("""{"internalTemperature": -5.0, "hvacStatus": "1", "socThreshold": 15.0, "lastUpdateTime": "2026-12-01T06:24:22Z"}""") },
    };

    [Theory]
    [MemberData(nameof(UnexpectedOutputs))]
    public void Status_output_that_breaks_the_contract_is_unexpected_response(string operation, string body)
    {
        var exception = Assert.Throws<RenaultException>(() => ReadStatus(operation, body));

        Assert.Equal(ApiErrorCodes.UnexpectedResponse, exception.Code);
    }

    // Logging

    [Fact]
    public void Hvac_status_returns_renault_attributes_as_received_for_logging_but_not_the_envelope()
    {
        var (_, logged) = Read<HvacStatusAttributes>(Fixtures.Response("kamereon/hvac-status.on.json").Body);

        Assert.Equal(
            """{"internalTemperature":-5.0,"hvacStatus":"on","socThreshold":15.0,"lastUpdateTime":"2026-12-01T06:24:22Z"}""",
            logged);
        Assert.Empty(Logs());
    }

    [Fact]
    public void Battery_status_returns_all_attributes_for_logging_but_not_the_envelope()
    {
        var (_, logged) = Read<BatteryStatusAttributes>(Fixtures.Response("kamereon/battery-status.unplugged.json").Body);

        Assert.Equal(
            """{"timestamp":"2026-11-30T14:42:22Z","batteryLevel":85,"batteryAutonomy":241,"V2L_SystemStatusDisplay":0,"plugStatus":0,"chargingStatus":0.0,"chargingRemainingTime":2,"chargingRemainingTimeLastUpdateDateTime":"2026-11-30T09:03:14Z"}""",
            logged);
    }

    [Fact]
    public void Status_returns_attributes_the_app_does_not_read_for_logging()
    {
        var (_, logged) = Read<HvacStatusAttributes>(
            Envelope("""{"internalTemperature": -5.0, "hvacStatus": "on", "socThreshold": 15.0, "lastUpdateTime": "2026-12-01T06:24:22Z", "newField": [1, 2]}"""));

        Assert.Equal(
            """{"internalTemperature":-5.0,"hvacStatus":"on","socThreshold":15.0,"lastUpdateTime":"2026-12-01T06:24:22Z","newField":[1,2]}""",
            logged);
    }

    [Fact]
    public void Status_redacts_the_attributes_for_logging()
    {
        var (_, logged) = Read<HvacStatusAttributes>(
            Envelope($$"""{"internalTemperature": -5.0, "hvacStatus": "on", "socThreshold": 15.0, "lastUpdateTime": "2026-12-01T06:24:22Z", "vin": "{{Vin}}"}"""));

        Assert.DoesNotContain(Vin, logged, StringComparison.Ordinal);
    }

    [Fact]
    public void Output_without_the_envelope_logs_only_length_and_redacted_start()
    {
        Assert.Throws<RenaultException>(() => Read<HvacStatusAttributes>($"{Vin} " + new string('x', 500)));

        var warning = Assert.Single(Logs(), record => record.Level == LogLevel.Warning);
        Assert.Equal("hvac-status", warning.GetStructuredStateValue("Operation"));
        Assert.Equal("518", warning.GetStructuredStateValue("BodyLength"));
        Assert.Equal(201, warning.GetStructuredStateValue("BodyStart")!.Length); // 200 + "…"
        Assert.StartsWith("[VIN] xxx", warning.GetStructuredStateValue("BodyStart"), StringComparison.Ordinal);
        AssertVinNeverLogged();
    }

    [Fact]
    public void Attributes_that_break_the_contract_are_logged_redacted_with_the_reason()
    {
        Assert.Throws<RenaultException>(() => Read<HvacStatusAttributes>(
            Envelope($$"""{"internalTemperature": -5.0, "hvacStatus": "on", "lastUpdateTime": "2026-12-01T06:24:22Z", "vin": "{{Vin}}"}""")));

        var warning = Assert.Single(Logs(), record => record.Level == LogLevel.Warning);
        Assert.Equal(
            """{"internalTemperature":-5.0,"hvacStatus":"on","lastUpdateTime":"2026-12-01T06:24:22Z","vin":"[VIN]"}""",
            warning.GetStructuredStateValue("Attributes"));
        Assert.Contains("socThreshold", warning.GetStructuredStateValue("Reason"), StringComparison.Ordinal);
        AssertVinNeverLogged();
    }

    [Fact]
    public void Levels_that_break_the_contract_are_logged_redacted_with_the_reason()
    {
        Assert.Throws<RenaultException>(() => ReadLevels(
            $$"""{"lastEnergyUpdateTimestamp": "2026-12-07T20:31:44Z", "socTarget": 80, "vin": "{{Vin}}"}"""));

        var warning = Assert.Single(Logs(), record => record.Level == LogLevel.Warning);
        Assert.Equal("soc-levels", warning.GetStructuredStateValue("Operation"));
        Assert.Equal(
            """{"lastEnergyUpdateTimestamp":"2026-12-07T20:31:44Z","socTarget":80,"vin":"[VIN]"}""",
            warning.GetStructuredStateValue("Attributes"));
        Assert.Contains("socMin", warning.GetStructuredStateValue("Reason"), StringComparison.Ordinal);
        AssertVinNeverLogged();
    }

    [Fact]
    public void Levels_that_are_not_an_object_log_only_length_and_redacted_start()
    {
        Assert.Throws<RenaultException>(() => ReadLevels($"{Vin} " + new string('x', 500)));

        var warning = Assert.Single(Logs(), record => record.Level == LogLevel.Warning);
        Assert.Equal("518", warning.GetStructuredStateValue("BodyLength"));
        Assert.StartsWith("[VIN] xxx", warning.GetStructuredStateValue("BodyStart"), StringComparison.Ordinal);
        AssertVinNeverLogged();
    }

    /// <summary>The Kamereon envelope around the given attributes, shaped like the real captures.</summary>
    private static string Envelope(string attributes) =>
        $$"""{"data": {"id": "{{Vin}}", "attributes": """ + attributes + "}}";

    private (T Value, string LoggedAttributes) Read<T>(string body)
        where T : class =>
        KamereonAttributesReader.Read<T>(body, "hvac-status", _logger);

    private (KamereonSocLevelsResponse Value, string Logged) ReadLevels(string body) =>
        KamereonAttributesReader.ReadWithoutEnvelope<KamereonSocLevelsResponse>(body, "soc-levels", _logger);

    private void ReadStatus(string operation, string body)
    {
        switch (operation)
        {
            case "hvac-status":
                KamereonAttributesReader.Read<HvacStatusAttributes>(body, operation, _logger);
                break;
            case "battery-status":
                KamereonAttributesReader.Read<BatteryStatusAttributes>(body, operation, _logger);
                break;
            case "soc-levels":
                ReadLevels(body);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }
    }

    private IReadOnlyList<FakeLogRecord> Logs() => _logger.Collector.GetSnapshot();

    private void AssertVinNeverLogged() =>
        Assert.DoesNotContain(Logs(), record =>
            record.Message.Contains(Vin, StringComparison.Ordinal)
            || (record.StructuredState ?? []).Any(pair => pair.Value?.Contains(Vin, StringComparison.Ordinal) == true));
}
