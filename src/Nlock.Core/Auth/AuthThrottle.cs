using System.Text.Json;
using Nlock.Platform.Io;

namespace Nlock.Core.Auth;

/// <summary>
/// Failed-attempt counter kept on disk, so closing the app doesn't reset it. Instead of
/// sleeping, an attempt inside the wait window is refused with the time left.
/// </summary>
public sealed class AuthThrottle
{
    private readonly string _path;
    private readonly Func<DateTimeOffset> _clock;

    public AuthThrottle(string path, Func<DateTimeOffset>? clock = null)
    {
        _path = path;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public int Failures => Load().Failures;

    /// <summary>No wait for the first 3 failures, then 1, 2, 4 ... seconds, capped at 5 minutes.</summary>
    public static TimeSpan WaitAfter(int failures) =>
        failures < 3 ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Min(300, 1 << Math.Min(failures - 3, 9)));

    public void EnsureAllowed()
    {
        var state = Load();
        if (state.LastFailureUtc is not { } last)
        {
            return;
        }

        var retryAt = last + WaitAfter(state.Failures);
        var now = _clock();
        if (now < retryAt)
        {
            throw new AuthThrottledException(retryAt - now);
        }
    }

    public void RecordFailure()
    {
        var state = Load();
        Save(new State(state.Failures + 1, _clock()));
    }

    public void RecordSuccess()
    {
        if (Load().Failures != 0)
        {
            Save(new State(0, null));
        }
    }

    private State Load()
    {
        try
        {
            return File.Exists(_path)
                ? JsonSerializer.Deserialize<State>(DurableFile.ReadAllText(_path)) ?? new State(0, null)
                : new State(0, null);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            // A damaged counter fails safe: treat it as several failures just now.
            return new State(3, _clock());
        }
    }

    private void Save(State state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        DurableFile.WriteAllText(_path, JsonSerializer.Serialize(state));
    }

    private sealed record State(int Failures, DateTimeOffset? LastFailureUtc);
}

public sealed class AuthThrottledException : UnauthorizedAccessException
{
    public AuthThrottledException(TimeSpan retryAfter)
        : base($"Too many wrong attempts. Try again in {Math.Ceiling(retryAfter.TotalSeconds):0} seconds.")
    {
        RetryAfter = retryAfter;
    }

    public TimeSpan RetryAfter { get; }
}
