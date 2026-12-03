namespace Synapse.Agent.Collect;

/// <summary>A stretch of time one app (and window title) was in the foreground.</summary>
public sealed record WindowSession(string App, string? Title, long Start, long End)
{
    public long DurationMs => End - Start;
}

/// <summary>
/// Turns foreground samples into sessions. A session ends when the foreground app or title
/// changes, the PC goes idle, locks or sleeps. Sessions shorter than <see cref="MinMs"/> (alt-tab
/// flicks) are dropped. Pure, so it is unit-tested.
/// </summary>
public sealed class FocusTracker
{
    public const long MinMs = 2_000;
    private string? _app;
    private string? _title;
    private long _since;

    /// <summary>The foreground is now (app, title); returns the session that just ended, if any.</summary>
    public WindowSession? Sample(string? app, string? title, long now)
    {
        if (app == _app && title == _title) return null;
        var ended = Close(now);
        _app = app;
        _title = title;
        _since = now;
        return ended;
    }

    /// <summary>Idle, lock, sleep or shutdown: the current session ends and nothing is in focus.</summary>
    public WindowSession? Pause(long now) => Sample(null, null, now);

    private WindowSession? Close(long now)
    {
        if (_app is null) return null;
        var s = new WindowSession(_app, _title, _since, now);
        return s.DurationMs >= MinMs ? s : null;
    }
}

public enum Presence { Active, Idle }

/// <summary>
/// Idle versus active from the time since the last input (never the input itself). The PC is
/// idle once there has been no input for <see cref="IdleAfterMs"/>; the idle period is dated
/// from the last input, not from when it was noticed.
/// </summary>
public sealed class PresenceMachine
{
    public const long IdleAfterMs = 5 * 60_000;
    public Presence State { get; private set; } = Presence.Active;

    /// <returns>The new state and when it began, or null if unchanged.</returns>
    public (Presence State, long Since)? Update(long msSinceInput, long now)
    {
        var next = msSinceInput >= IdleAfterMs ? Presence.Idle : Presence.Active;
        if (next == State) return null;
        State = next;
        // Both changes date from the last input: idle began then, and so did the return.
        return (next, now - msSinceInput);
    }
}

/// <summary>One app's use of the microphone or camera, from Windows' capability usage records.</summary>
public sealed record AvUse(string Device, string App, long LastStart, long LastStop)
{
    /// <summary>Windows writes 0 as the stop time while the device is still in use.</summary>
    public bool InUse => LastStart > 0 && LastStop == 0;
}

public static class AvDiff
{
    /// <summary>Which (device, app) pairs started or stopped between two readings.</summary>
    public static List<(string Device, string App, bool Started)> Changes(
        IReadOnlySet<(string, string)> before, IEnumerable<AvUse> now)
    {
        var inUse = now.Where(u => u.InUse).Select(u => (u.Device, u.App)).ToHashSet();
        var changes = new List<(string, string, bool)>();
        foreach (var k in inUse.Except(before)) changes.Add((k.Item1, k.Item2, true));
        foreach (var k in before.Except(inUse)) changes.Add((k.Item1, k.Item2, false));
        return changes;
    }
}

public static class Privacy
{
    private static readonly string[] PrivateMarkers = ["InPrivate", "Incognito", "Private Browsing", "Private browsing"];

    /// <summary>Process names that are the lock screen or the secure desktop: never sessions.</summary>
    public static readonly HashSet<string> LockApps = new(StringComparer.OrdinalIgnoreCase) { "LockApp", "LogonUI", "consent" };

    /// <summary>The window title to record, or null for private browsing windows.</summary>
    public static string? SafeTitle(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return null;
        return PrivateMarkers.Any(m => title.Contains(m, StringComparison.Ordinal)) ? null : title.Trim();
    }
}
