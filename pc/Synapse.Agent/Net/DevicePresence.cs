using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Synapse.Agent.Net;

/// <summary>One of the user's devices as the others see it.</summary>
public sealed record DeviceStatus(string Id, string Name, string Platform, DateTimeOffset? LastSeen, DateTimeOffset? OnlineUntil)
{
    public bool Online(DateTimeOffset now) => OnlineUntil is { } u && u > now;
    public string Kind => Platform switch { "android" => "Phone", "pc" => "PC", _ => "Web" };
}

/// <summary>
/// Presence (migration 0009): while the agent runs and is signed in, it checks in every minute
/// (device_heartbeat; online for 150 s by the database's clock). Going to sleep, signing out and
/// quitting mark it offline at once; anything else (a crash, no network) lets it lapse by itself.
/// The same rows tell this PC which of the user's other devices are online, or when they were
/// last seen.
/// </summary>
public sealed class DevicePresence : IDisposable
{
    private const int TtlSeconds = 150;
    private readonly AgentGraph _g;
    private readonly CancellationTokenSource _stop = new();

    public DevicePresence(AgentGraph g) => _g = g;

    public void Start()
    {
        SystemEvents.PowerModeChanged += OnPower;
        _ = Task.Run(Loop);
    }

    private async Task Loop()
    {
        while (!_stop.IsCancellationRequested)
        {
            await Beat().ConfigureAwait(false);
            try { await Task.Delay(TimeSpan.FromMinutes(1), _stop.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    private void OnPower(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) GoOfflineNow();
        else if (e.Mode == PowerModes.Resume) _ = Task.Run(Beat);
    }

    public async Task Beat()
    {
        try
        {
            var s = await _g.Sync.FreshSession().ConfigureAwait(false);
            if (s is null || _g.Session.DeviceRegisteredFor != s.UserId) return;
            await _g.Api.Rpc(s, "device_heartbeat", new JsonObject { ["device"] = _g.Session.DeviceId, ["ttl_seconds"] = TtlSeconds }).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { }
    }

    private async Task GoOffline()
    {
        try
        {
            var s = await _g.Sync.FreshSession().ConfigureAwait(false);
            if (s is null || _g.Session.DeviceRegisteredFor != s.UserId) return;
            await _g.Api.Rpc(s, "device_offline", new JsonObject { ["device"] = _g.Session.DeviceId }).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { }
    }

    /// <summary>Marks this PC offline, waiting at most 3 seconds (sign-out, sleep, quit).</summary>
    public void GoOfflineNow() => Task.Run(GoOffline).Wait(TimeSpan.FromSeconds(3));

    /// <summary>The user's devices with their state, this PC first.</summary>
    public async Task<List<DeviceStatus>> Devices()
    {
        var s = await _g.Sync.FreshSession() ?? throw new IOException("Not signed in");
        var rows = await _g.Api.Select(s, "devices", "select=id,name,platform,last_seen,online_until&order=created_at");
        var me = _g.Session.DeviceId;
        return rows.OfType<JsonObject>()
            .Select(o => new DeviceStatus(
                (string?)o["id"] ?? "", (string?)o["name"] ?? "", (string?)o["platform"] ?? "",
                Time(o["last_seen"]), Time(o["online_until"])))
            .OrderBy(d => d.Id == me ? 0 : 1)
            .ToList();
    }

    private static DateTimeOffset? Time(JsonNode? n) =>
        n is not null && DateTimeOffset.TryParse((string?)n, out var t) ? t : null;

    /// <summary>"Online", "Last seen just now", "Last seen 14:02", "Last seen yesterday 21:10", "Last seen 3 Dec", "Not seen yet".</summary>
    public static string Label(DeviceStatus d, DateTimeOffset now, TimeZoneInfo? zone = null)
    {
        if (d.Online(now)) return "Online";
        if (d.LastSeen is not { } seen) return "Not seen yet";
        if (now - seen < TimeSpan.FromMinutes(1)) return "Last seen just now";
        zone ??= TimeZoneInfo.Local;
        var local = TimeZoneInfo.ConvertTime(seen, zone);
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        var days = (today - local.Date).Days;
        return days switch
        {
            0 => $"Last seen {local:HH:mm}",
            1 => $"Last seen yesterday {local:HH:mm}",
            _ => $"Last seen {local:d MMM}",
        };
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPower;
        _stop.Cancel();
        _stop.Dispose();
    }
}
