using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Infrastructure.Renault.Kamereon;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>
/// Every operation throws <paramref name="exception"/>: for endpoint tests of codes the simulated
/// Renault cannot produce on demand (<c>busy</c>, <c>upstream_timeout</c>, unexpected exceptions).
/// </summary>
internal sealed class ThrowingRenaultClient(Exception exception) : IRenaultClient
{
    public Task<HvacStatusAttributes> GetHvacStatusAsync(CancellationToken cancellationToken) =>
        Task.FromException<HvacStatusAttributes>(exception);

    public Task<BatteryStatusAttributes> GetBatteryStatusAsync(CancellationToken cancellationToken) =>
        Task.FromException<BatteryStatusAttributes>(exception);

    public Task<KamereonSocLevelsResponse> GetBatteryLevelsAsync(CancellationToken cancellationToken) =>
        Task.FromException<KamereonSocLevelsResponse>(exception);

    public Task StartHvacAsync(int temperature) => Task.FromException(exception);

    public Task StopHvacAsync() => Task.FromException(exception);

    public Task SetBatteryLevelsAsync(int reserveLevel, int chargeLimit) => Task.FromException(exception);
}
