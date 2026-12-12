using System.Text.Json;
using System.Text.Json.Nodes;
using MyBetterRenault.Api.Infrastructure.Errors;

namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>
/// Reads a successful status response: a body that breaks the contract is <c>unexpected_response</c>,
/// whether it is not JSON, has no <c>data.attributes</c>, or has attributes that fail strict reading
/// (<see cref="KamereonJson"/>). Spec: KamereonAttributesReaderTests.
/// </summary>
/// <remarks>
/// Also returns the attributes as Renault sent them, redacted and with the fields the DTO doesn't
/// map, for the caller's operation log line: the logs show what the car reported on every poll, and
/// what broke when reading fails. Only the attributes: the envelope holds the VIN.
/// </remarks>
internal static partial class KamereonAttributesReader
{
    private const int MaxLoggedBodyLength = 200;

    public static (TAttributes Value, string LoggedAttributes) Read<TAttributes>(
        string body, string operation, ILogger logger)
        where TAttributes : class
    {
        JsonObject raw;
        try
        {
            raw = JsonSerializer.Deserialize<KamereonResponse<JsonObject>>(body, KamereonJson.Options)?.Data.Attributes
                ?? throw new JsonException("The body is JSON null.");
        }
        catch (JsonException)
        {
            // Never log the body itself (the envelope holds the VIN); this excerpt is redacted and short.
            LogNoEnvelope(logger, operation, body.Length, LogRedactor.RedactAndTruncate(body, MaxLoggedBodyLength));
            throw new RenaultException(ApiErrorCodes.UnexpectedResponse, $"Renault {operation} returned no Kamereon envelope.");
        }

        var loggedAttributes = LogRedactor.Redact(raw.ToJsonString());
        try
        {
            return (raw.Deserialize<TAttributes>(KamereonJson.Options)!, loggedAttributes);
        }
        catch (JsonException ex)
        {
            LogUnexpectedAttributes(logger, operation, LogRedactor.Redact(ex.Message), loggedAttributes);
            throw new RenaultException(
                ApiErrorCodes.UnexpectedResponse, $"Renault {operation} returned attributes that break the contract.", ex);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Renault {Operation} returned no Kamereon envelope ({BodyLength} characters). Redacted start: {BodyStart}")]
    private static partial void LogNoEnvelope(ILogger logger, string operation, int bodyLength, string bodyStart);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Renault {Operation} returned attributes that break the contract ({Reason}). Attributes: {Attributes}")]
    private static partial void LogUnexpectedAttributes(ILogger logger, string operation, string reason, string attributes);
}
