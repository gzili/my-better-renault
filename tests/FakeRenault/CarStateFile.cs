using System.Text.Json;
using System.Text.Json.Serialization;

namespace FakeRenault;

/// <summary>Reads and writes the <see cref="CarState"/> file; one request at a time changes it.</summary>
public sealed class CarStateFile(string path, FixtureStore fixtures) : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        WriteIndented = true,
    };

    private readonly SemaphoreSlim _lock = new(1, 1);

    public string Path { get; } = path;

    public void Delete()
    {
        if (File.Exists(Path))
        {
            File.Delete(Path);
        }
    }

    /// <summary>Serializes requests that read and then change the state.</summary>
    public async Task<IDisposable> LockAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        return new Releaser(_lock);
    }

    /// <summary>The state, the defaults when there is no file, or the reason the file is unusable.</summary>
    public bool TryLoad(out CarState state, out string problem)
    {
        state = new CarState();
        problem = "";
        string json;
        try
        {
            json = File.ReadAllText(Path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (IOException ex)
        {
            problem = $"cannot read the state file {Path}: {ex.Message}";
            return false;
        }

        try
        {
            state = JsonSerializer.Deserialize<CarState>(json, JsonOptions)
                ?? throw new JsonException("The state is null.");
        }
        catch (JsonException ex)
        {
            problem = $"invalid state file {Path}: {ex.Message}";
            return false;
        }

        if (state.Validate(fixtures) is { } invalid)
        {
            problem = $"invalid state file {Path}: {invalid}";
            return false;
        }

        return true;
    }

    // Write-then-rename, so a reader (or an editor) never sees half a file.
    public void Save(CarState state)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var temporary = Path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(state, JsonOptions));
        File.Move(temporary, Path, overwrite: true);
    }

    public void Dispose() => _lock.Dispose();

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        public void Dispose() => semaphore.Release();
    }
}
