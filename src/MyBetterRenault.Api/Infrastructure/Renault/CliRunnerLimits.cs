namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <param name="Timeout">Hard limit per CLI process; it is killed after this → <c>upstream_timeout</c>.</param>
/// <param name="QueueTimeout">Longest wait for the one-at-a-time slot → <c>busy</c>.</param>
/// <remarks>
/// Not configuration: the values are part of the design (src/MyBetterRenault.Api/AGENTS.md,
/// "CLI process rules"). A separate type only so runner tests can use short limits.
/// </remarks>
internal sealed record CliRunnerLimits(TimeSpan Timeout, TimeSpan QueueTimeout)
{
    public static CliRunnerLimits Default { get; } = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
}
