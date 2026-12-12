using System.Collections.Concurrent;
using MyBetterRenault.Api.Infrastructure.Renault;

namespace MyBetterRenault.Api.Tests.TestSupport;

/// <summary>
/// Hands out <c>jwt-1</c>, then <c>jwt-2</c> once <c>jwt-1</c> is invalidated, and so on. Records
/// invalidations; <see cref="OnGet"/> can delay or fail a call.
/// </summary>
internal sealed class FakeJwtSource : IGigyaJwtSource
{
    private readonly ConcurrentQueue<string> _invalidated = new();
    private int _generation = 1;
    private int _calls;

    /// <summary>Runs before each call returns; gets the call's 1-based index.</summary>
    public Func<int, CancellationToken, Task>? OnGet { get; set; }

    public IReadOnlyList<string> Invalidated => [.. _invalidated];

    public static string Jwt(int generation) => TestJwt.Create(1_700_000_000, 1_700_000_900, $"jwt-{generation}");

    public async Task<string> GetAsync(CancellationToken cancellationToken)
    {
        var call = Interlocked.Increment(ref _calls);
        if (OnGet is { } onGet)
        {
            await onGet(call, cancellationToken);
        }

        return Jwt(Volatile.Read(ref _generation));
    }

    public void Invalidate(string rejectedJwt)
    {
        _invalidated.Enqueue(rejectedJwt);
        var current = Volatile.Read(ref _generation);
        if (rejectedJwt == Jwt(current))
        {
            Interlocked.CompareExchange(ref _generation, current + 1, current);
        }
    }
}
