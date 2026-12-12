namespace MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

/// <summary>Renault's <c>{"data": {"attributes": …}}</c> envelope around a status read's attributes.</summary>
internal sealed record KamereonResponse<TAttributes>(KamereonResponse<TAttributes>.DataObject Data)
    where TAttributes : class
{
    /// <remarks>
    /// <c>data.id</c> (the VIN) is deliberately not mapped: nothing needs it, and what is never
    /// deserialized can never be logged or returned.
    /// </remarks>
    internal sealed record DataObject(TAttributes Attributes);
}
