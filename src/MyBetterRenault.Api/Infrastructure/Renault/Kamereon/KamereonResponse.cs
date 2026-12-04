using System.Text.Json.Serialization;

namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>Renault's <c>{"data": {"attributes": …}}</c> envelope, as printed by <c>renault-api --json http get</c>.</summary>
internal sealed record KamereonResponse<TAttributes>(
    [property: JsonPropertyName("data")] KamereonData<TAttributes>? Data)
    where TAttributes : class;

/// <remarks>
/// <c>data.id</c> (the VIN) is deliberately not mapped: nothing needs it, and what is never
/// deserialized can never be logged or returned.
/// </remarks>
internal sealed record KamereonData<TAttributes>(
    [property: JsonPropertyName("attributes")] TAttributes? Attributes)
    where TAttributes : class;
