using System.Collections.Concurrent;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>
/// Endpoint-test stand-in for the process runner: plays back scripted steps in order and records
/// the arguments of every call. Everything above the runner (client, mapping, errors) is real.
/// </summary>
internal sealed class ScriptedCliRunner : ICliProcessRunner
{
    private readonly ConcurrentQueue<Func<CancellationToken, Task<CliResult>>> _steps = new();
    private readonly ConcurrentQueue<string[]> _calls = new();

    public IReadOnlyList<string[]> Calls => [.. _calls];

    public void Reset()
    {
        _steps.Clear();
        _calls.Clear();
    }

    public void Returns(int exitCode, string stdout = "", string stderr = "") =>
        _steps.Enqueue(_ => Task.FromResult(new CliResult(exitCode, stdout, stderr, TimeSpan.FromMilliseconds(5))));

    // The CLI prints the response body of a successful call.
    public void ReturnsFixture(string name) => Returns(0, Fixtures.Response(name, 200).Body);

    public void Throws(Exception exception) => _steps.Enqueue(_ => Task.FromException<CliResult>(exception));

    public void Runs(Func<CancellationToken, Task<CliResult>> step) => _steps.Enqueue(step);

    public Task<CliResult> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        _calls.Enqueue(args);
        return _steps.TryDequeue(out var step)
            ? step(cancellationToken)
            : throw new InvalidOperationException("ScriptedCliRunner: no scripted step left for this call.");
    }
}
