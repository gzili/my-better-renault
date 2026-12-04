namespace MyBetterRenault.Api.Infrastructure.Renault;

/// <summary>A CLI process that ran to exit. Exit code 0 does not imply usable stdout.</summary>
internal sealed record CliResult(int ExitCode, string Stdout, string Stderr, TimeSpan Duration);
