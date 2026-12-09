using System.Text.Json;
using System.Text.Json.Serialization;

namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>
/// Strict reading of Renault's output (docs/renault-cli-contract.md#parsing): a non-nullable
/// property must be present and non-null, enums accept only their names, numbers only as numbers.
/// Members the records don't declare are ignored.
/// </summary>
/// <remarks>
/// Not <see cref="JsonSerializerDefaults.Web"/>: it reads numbers from strings and matches names
/// case-insensitively, both looser than the contract.
/// </remarks>
internal static class KamereonJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters =
        {
            new JsonStringEnumConverter<KamereonHvacStatus>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
        },
    };
}
