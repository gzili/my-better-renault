namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>Runs the renault-api CLI. The only component that starts processes.</summary>
internal interface ICliProcessRunner
{
    /// <summary>
    /// Returns the result whenever the process ran to exit, whatever its exit code. Throws
    /// <see cref="RenaultException"/> only when there is no exit code to classify (<c>busy</c>,
    /// <c>upstream_timeout</c>, <c>cli_unavailable</c>), and <see cref="OperationCanceledException"/>
    /// when <paramref name="cancellationToken"/> fires (the process is killed first).
    /// </summary>
    Task<CliResult> RunAsync(string[] args, CancellationToken cancellationToken);
}
