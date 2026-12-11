using System.Diagnostics;
using Microsoft.Extensions.Options;
using MyBetterRenault.Api.Infrastructure.Errors;
using MyBetterRenault.Api.Infrastructure.Renault;
using MyBetterRenault.Api.Tests.TestSupport;

namespace MyBetterRenault.Api.Tests.Renault;

// Margins are deliberately wide (1 s limits vs 10 s fake delays): CI machines are slow.
[Collection(nameof(SerialProcessTests))]
public sealed class ProcessCliRunnerTests : IDisposable
{
    private static readonly TimeSpan ShortLimit = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan LongDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Margin = TimeSpan.FromSeconds(4);

    private readonly FakeCli _fake = new();

    public void Dispose() => _fake.Dispose();

    private static ProcessCliRunner CreateRunner(string cliPath, CliRunnerLimits? limits = null) =>
        new(Options.Create(new RenaultOptions { CliPath = cliPath }), limits ?? CliRunnerLimits.Default);

    [Fact]
    public async Task Returns_exit_code_stdout_and_stderr()
    {
        var stdout = Fixtures.Read("kamereon/hvac-status.on.json");
        _fake.WithStdout(stdout).WithStderr("some warning\n").WithExitCode(3);
        using var runner = CreateRunner(_fake.Path);

        var result = await runner.RunAsync(["--json"], TestContext.Current.CancellationToken);

        Assert.Equal(3, result.ExitCode);
        Assert.Equal(stdout, result.Stdout);
        Assert.Equal("some warning\n", result.Stderr);
        Assert.True(result.Duration > TimeSpan.Zero);
    }

    [Fact]
    public async Task Passes_arguments_verbatim_without_a_shell()
    {
        string[] args = ["--json", "http", "get", "/a/{account_id}/b with space/\"quoted\"", "$HOME", "x;y|z"];
        using var runner = CreateRunner(_fake.Path);

        await runner.RunAsync(args, TestContext.Current.CancellationToken);

        Assert.Equal(args, await File.ReadAllLinesAsync(_fake.ArgsFile, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Missing_executable_is_cli_unavailable()
    {
        using var runner = CreateRunner(Path.Combine(Path.GetTempPath(), "does-not-exist", "renault-api"));

        var exception = await Assert.ThrowsAsync<RenaultException>(
            () => runner.RunAsync(["--json"], TestContext.Current.CancellationToken));

        Assert.Equal(ApiErrorCodes.CliUnavailable, exception.Code);
    }

    [Fact]
    public async Task Timeout_kills_the_process_and_frees_the_slot()
    {
        _fake.WithDelay(LongDelay);
        using var runner = CreateRunner(_fake.Path, new CliRunnerLimits(ShortLimit, ShortLimit));
        var elapsed = Stopwatch.StartNew();

        var exception = await Assert.ThrowsAsync<RenaultException>(
            () => runner.RunAsync(["--json"], TestContext.Current.CancellationToken));

        Assert.Equal(ApiErrorCodes.UpstreamTimeout, exception.Code);
        Assert.True(elapsed.Elapsed < ShortLimit + Margin, $"Took {elapsed.Elapsed}.");
        Assert.True(FakeCli.HasExited(await _fake.WaitForPidAsync()), "The timed-out process is still running.");
        await AssertNextCallSucceedsImmediately(runner);
    }

    [Fact]
    public async Task Cancellation_kills_the_process_and_frees_the_slot()
    {
        _fake.WithDelay(LongDelay);
        using var runner = CreateRunner(_fake.Path);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        var call = runner.RunAsync(["--json"], cts.Token);
        var pid = await _fake.WaitForPidAsync();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        Assert.True(FakeCli.HasExited(pid), "The cancelled process is still running.");
        await AssertNextCallSucceedsImmediately(runner);
    }

    [Fact]
    public async Task Second_call_waiting_longer_than_the_queue_bound_is_busy()
    {
        _fake.WithDelay(TimeSpan.FromSeconds(5));
        using var runner = CreateRunner(_fake.Path, new CliRunnerLimits(TimeSpan.FromSeconds(30), ShortLimit));
        var first = runner.RunAsync(["--json"], TestContext.Current.CancellationToken);
        await _fake.WaitForPidAsync();
        var elapsed = Stopwatch.StartNew();

        var exception = await Assert.ThrowsAsync<RenaultException>(
            () => runner.RunAsync(["--json"], TestContext.Current.CancellationToken));

        Assert.Equal(ApiErrorCodes.Busy, exception.Code);
        Assert.True(elapsed.Elapsed >= ShortLimit - TimeSpan.FromMilliseconds(100), $"Gave up after {elapsed.Elapsed}.");
        Assert.True(elapsed.Elapsed < ShortLimit + Margin, $"Took {elapsed.Elapsed}.");
        Assert.Equal(0, (await first).ExitCode);
    }

    [Fact]
    public async Task Calls_run_one_at_a_time()
    {
        _fake.WithDelay(TimeSpan.FromSeconds(1));
        using var runner = CreateRunner(_fake.Path);
        var elapsed = Stopwatch.StartNew();

        var results = await Task.WhenAll(
            runner.RunAsync(["--json"], TestContext.Current.CancellationToken),
            runner.RunAsync(["--json"], TestContext.Current.CancellationToken));

        Assert.All(results, result => Assert.Equal(0, result.ExitCode));
        Assert.True(elapsed.Elapsed >= TimeSpan.FromSeconds(2), $"Both finished after {elapsed.Elapsed}: they overlapped.");
    }

    private async Task AssertNextCallSucceedsImmediately(ProcessCliRunner runner)
    {
        _fake.WithDelay(TimeSpan.Zero);
        var elapsed = Stopwatch.StartNew();

        var result = await runner.RunAsync(["--json"], TestContext.Current.CancellationToken);

        Assert.Equal(0, result.ExitCode);
        Assert.True(elapsed.Elapsed < Margin, $"The next call took {elapsed.Elapsed}: the slot was not released.");
    }
}
