namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <param name="OperationTimeout">
/// The whole of one operation (JWT fetch, request and the 401 retry) → <c>upstream_timeout</c>.
/// <c>HttpClient.Timeout</c> is infinite, so nothing else times out a request. A shared JWT fetch
/// gets its own timeout of the same length, since no single caller's may cut it short.
/// </param>
/// <param name="CommandQueueTimeout">Longest wait in the command queue → <c>busy</c>.</param>
/// <remarks>
/// Not configuration: the values are part of the design (ADR 0009, "Concurrency and limits").
/// A separate type only so tests can use short limits.
/// </remarks>
internal sealed record RenaultLimits(TimeSpan OperationTimeout, TimeSpan CommandQueueTimeout)
{
    public static RenaultLimits Default { get; } = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
}
