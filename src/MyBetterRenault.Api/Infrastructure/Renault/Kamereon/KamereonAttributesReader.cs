using System.Text.Json;
using System.Text.Json.Nodes;
using MyBetterRenault.Api.Infrastructure.Errors;

namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>
/// Reads a successful status response: a body that breaks the contract is <c>unexpected_response</c>,
/// whether it is not JSON, has no <c>data.attributes</c> (where the endpoint uses that envelope), or has
/// attributes that fail strict reading (<see cref="KamereonJson"/>). Spec: KamereonAttributesReaderTests.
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
        where TAttributes : class =>
        Read<TAttributes>(
            body, operation, logger,
            () => JsonSerializer.Deserialize<KamereonResponse<JsonObject>>(body, KamereonJson.Options)?.Data.Attributes);

    /// <summary>For the KCM endpoints, whose body is the attributes themselves.</summary>
    public static (TAttributes Value, string LoggedAttributes) ReadWithoutEnvelope<TAttributes>(
        string body, string operation, ILogger logger)
        where TAttributes : class =>
        Read<TAttributes>(body, operation, logger, () => JsonSerializer.Deserialize<JsonObject>(body, KamereonJson.Options));

    private static (TAttributes Value, string LoggedAttributes) Read<TAttributes>(
        string body, string operation, ILogger logger, Func<JsonObject?> findAttributes)
        where TAttributes : class
    {
        JsonObject raw;
        try
        {
            raw = findAttributes() ?? throw new JsonException("The body is JSON null.");
        }
        catch (JsonException)
        {
            // Never log the body itself (it may hold the VIN); this excerpt is redacted and short.
            LogNoAttributes(logger, operation, body.Length, LogRedactor.RedactAndTruncate(body, MaxLoggedBodyLength));
            throw new RenaultException(ApiErrorCodes.UnexpectedResponse, $"Renault {operation} returned no attributes.");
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
        Message = "Renault {Operation} returned no attributes ({BodyLength} characters). Redacted start: {BodyStart}")]
    private static partial void LogNoAttributes(ILogger logger, string operation, int bodyLength, string bodyStart);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Renault {Operation} returned attributes that break the contract ({Reason}). Attributes: {Attributes}")]
    private static partial void LogUnexpectedAttributes(ILogger logger, string operation, string reason, string attributes);
}
