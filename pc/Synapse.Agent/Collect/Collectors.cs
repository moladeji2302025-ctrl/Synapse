using System.Net.NetworkInformation;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using Synapse.Agent.Core;
using Windows.Media.Control;

namespace Synapse.Agent.Collect;

/// <summary>
/// Active app and window title (pc_active_window), as sessions. Sampled every second; the lock
/// screen and private browsing titles are never recorded, and idle or lock ends a session.
/// </summary>
public sealed class ActiveWindowCollector(Recorder recorder, ConsentStore consent)
{
    private readonly FocusTracker _tracker = new();

    public void Sample()
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (!consent.IsEnabled(PcCategory.ActiveWindow))
        {
            _tracker.Pause(now);       // drop any open session; nothing is recorded while off
            return;
        }
        var (app, title) = Native.Foreground();
        if (app is not null && Privacy.LockApps.Contains(app)) app = null;
        Emit(_tracker.Sample(app, app is null ? null : Privacy.SafeTitle(title), now));
    }

    public void Pause() => Emit(_tracker.Pause(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));

    private void Emit(WindowSession? s)
    {
        if (s is null) return;
        recorder.Record(PcCategory.ActiveWindow, "app_use", DateTimeOffset.FromUnixTimeMilliseconds(s.Start),
            new JsonObject
            {
                ["process"] = s.App,
                ["started"] = s.Start,
                ["ended"] = s.End,
                ["duration_s"] = s.DurationMs / 1000,
            },
            app: s.App, title: s.Title,
            id: Recorder.StableId($"pc_app_use|{s.App}|{s.Start}"));
    }
}

/// <summary>Idle versus active (pc_presence), from the time since the last input only.</summary>
public sealed class PresenceCollector(Recorder recorder, ConsentStore consent, Action onIdle)
{
    private readonly PresenceMachine _machine = new();

    public void Sample()
    {
        var change = _machine.Update(Native.MsSinceInput(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        if (change is null) return;
        if (change.Value.State == Presence.Idle) onIdle();
        if (!consent.IsEnabled(PcCategory.Presence)) return;
        recorder.Record(PcCategory.Presence, "presence", DateTimeOffset.FromUnixTimeMilliseconds(change.Value.Since),
            new JsonObject { ["state"] = change.Value.State == Presence.Idle ? "idle" : "active" });
    }
}

/// <summary>
/// Start-up, shut-down, sleep, wake, lock, unlock and battery (pc_power_state). Uses the
/// Windows session and power notifications, which need the UI thread's message loop.
/// </summary>
public sealed class PowerCollector : IDisposable
{
    private readonly Recorder _recorder;
    private readonly LocalDb _db;
    private readonly Action _onAway;
    private PowerLineStatus _line = SystemInformation.PowerStatus.PowerLineStatus;

    public PowerCollector(Recorder recorder, LocalDb db, Action onAway)
    {
        _recorder = recorder;
        _db = db;
        _onAway = onAway;
        SystemEvents.PowerModeChanged += OnPowerMode;
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.SessionEnding += OnSessionEnding;
    }

    /// <summary>Records start-up once per boot (the agent starts at sign-in, after the boot).</summary>
    public void RecordStartupIfNew()
    {
        var bootAt = DateTimeOffset.UtcNow.AddMilliseconds(-Environment.TickCount64);
        var bootKey = (bootAt.ToUnixTimeSeconds() / 60).ToString();   // to the minute; ticks drift
        if (_db.Get("last_boot") == bootKey) return;
        if (Record("startup", bootAt)) _db.Put("last_boot", bootKey);
    }

    private bool Record(string state, DateTimeOffset? at = null, string type = "power", JsonObject? extra = null)
    {
        var payload = extra ?? new JsonObject();
        payload["state"] = state;
        return _recorder.Record(PcCategory.PowerState, type, at ?? DateTimeOffset.UtcNow, payload);
    }

    private void OnPowerMode(object? sender, PowerModeChangedEventArgs e)
    {
        switch (e.Mode)
        {
            case PowerModes.Suspend:
                _onAway();
                Record("sleep");
                break;
            case PowerModes.Resume:
                Record("wake");
                break;
            case PowerModes.StatusChange:
                var status = SystemInformation.PowerStatus;
                if (status.PowerLineStatus == _line) break;
                _line = status.PowerLineStatus;
                var battery = status.BatteryLifePercent;
                Record(_line == PowerLineStatus.Online ? "charging" : "on_battery", extra: new JsonObject
                {
                    ["charging"] = _line == PowerLineStatus.Online,
                    ["battery"] = battery is >= 0 and <= 1 ? (int)Math.Round(battery * 100) : null,
                });
                break;
        }
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.SessionLock:
                _onAway();
                Record("locked", type: "screen");
                break;
            case SessionSwitchReason.SessionUnlock:
                Record("unlocked", type: "screen");
                break;
        }
    }

    private void OnSessionEnding(object? sender, SessionEndingEventArgs e)
    {
        _onAway();
        Record(e.Reason == SessionEndReasons.SystemShutdown ? "shutdown" : "sign_out");
    }

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerMode;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.SessionEnding -= OnSessionEnding;
    }
}

/// <summary>
/// Installed programs (changes against the last list) and which windowed programs are running
/// (pc_programs). Names, versions and publishers only.
/// </summary>
public sealed class ProgramsCollector(Recorder recorder, ConsentStore consent, LocalDb db)
{
    public void Snapshot()
    {
        if (!consent.IsEnabled(PcCategory.Programs)) return;
        var now = DateTimeOffset.UtcNow;

        var installed = Installed();
        var before = (db.Get("installed") ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var names = installed.Keys.ToHashSet();
        foreach (var name in names.Except(before))
        {
            var (version, publisher) = installed[name];
            recorder.Record(PcCategory.Programs, "program", now, new JsonObject
            {
                ["change"] = before.Count == 0 ? "present" : "installed",
                ["name"] = name, ["version"] = version, ["publisher"] = publisher,
            }, app: name);
        }
        foreach (var name in before.Except(names))
            recorder.Record(PcCategory.Programs, "program", now, new JsonObject { ["change"] = "removed", ["name"] = name }, app: name);
        db.Put("installed", string.Join('\n', names.Order()));

        var running = System.Diagnostics.Process.GetProcesses()
            .Where(p => { try { return p.MainWindowHandle != IntPtr.Zero; } catch { return false; } })
            .Select(p => p.ProcessName).Distinct(StringComparer.OrdinalIgnoreCase).Order().ToArray();
        recorder.Record(PcCategory.Programs, "program", now, new JsonObject
        {
            ["change"] = "running",
            ["names"] = new JsonArray(running.Select(n => (JsonNode)n!).ToArray()),
        });
    }

    private static Dictionary<string, (string?, string?)> Installed()
    {
        var result = new Dictionary<string, (string?, string?)>(StringComparer.OrdinalIgnoreCase);
        const string path = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            using var root = RegistryKey.OpenBaseKey(hive == Registry.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, view);
            using var key = root.OpenSubKey(path);
            if (key is null) continue;
            foreach (var sub in key.GetSubKeyNames())
            {
                using var k = key.OpenSubKey(sub);
                if (k?.GetValue("DisplayName") is not string name || (k.GetValue("SystemComponent") as int?) == 1) continue;
                result[name.Trim()] = (k.GetValue("DisplayVersion") as string, k.GetValue("Publisher") as string);
            }
        }
        return result;
    }
}

/// <summary>
/// Files opened (pc_files): the name, type and folder of items Windows adds to Recent. Never
/// the contents.
/// </summary>
public sealed class FilesCollector : IDisposable
{
    private readonly Recorder _recorder;
    private readonly ConsentStore _consent;
    private readonly FileSystemWatcher? _watcher;

    public FilesCollector(Recorder recorder, ConsentStore consent)
    {
        _recorder = recorder;
        _consent = consent;
        var recent = Environment.GetFolderPath(Environment.SpecialFolder.Recent);
        if (!Directory.Exists(recent)) return;
        _watcher = new FileSystemWatcher(recent, "*.lnk") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
        _watcher.Created += OnRecent;
        _watcher.Changed += OnRecent;
        _watcher.EnableRaisingEvents = true;
    }

    private void OnRecent(object sender, FileSystemEventArgs e)
    {
        if (!_consent.IsEnabled(PcCategory.Files)) return;
        var target = ResolveShortcut(e.FullPath);
        if (string.IsNullOrEmpty(target)) return;
        var now = DateTimeOffset.UtcNow;
        var isFolder = Directory.Exists(target);
        _recorder.Record(PcCategory.Files, "file", now, new JsonObject
        {
            ["name"] = Path.GetFileName(target.TrimEnd('\\')),
            ["extension"] = isFolder ? null : Path.GetExtension(target).ToLowerInvariant(),
            ["folder"] = Path.GetDirectoryName(target),
            ["kind"] = isFolder ? "folder" : "file",
        }, id: Recorder.StableId($"file|{target}|{now.ToUnixTimeSeconds() / 60}"));   // once a minute at most
    }

    private static string? ResolveShortcut(string lnk)
    {
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null) return null;
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(lnk);
            return (string)shortcut.TargetPath;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose() => _watcher?.Dispose();
}

/// <summary>Which networks the PC is on (pc_network_devices): connection kind and Wi-Fi name.</summary>
public sealed class NetworkCollector : IDisposable
{
    private readonly Recorder _recorder;
    private readonly ConsentStore _consent;
    private string? _last;

    public NetworkCollector(Recorder recorder, ConsentStore consent)
    {
        _recorder = recorder;
        _consent = consent;
        NetworkChange.NetworkAddressChanged += OnChange;
    }

    private void OnChange(object? sender, EventArgs e) => Snapshot();

    public void Snapshot()
    {
        if (!_consent.IsEnabled(PcCategory.NetworkDevices)) return;
        var ssid = WifiName();
        var connections = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet)
            .Select(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? "wifi" : "ethernet")
            .Distinct().Order().ToList();
        var key = string.Join(',', connections) + "|" + ssid;
        if (key == _last) return;
        _last = key;
        _recorder.Record(PcCategory.NetworkDevices, "nearby", DateTimeOffset.UtcNow, new JsonObject
        {
            ["connections"] = new JsonArray(connections.Select(c => (JsonNode)c!).ToArray()),
            ["wifi"] = ssid,
        });
    }

    /// <summary>The connected Wi-Fi network's name, or null (Windows may withhold it without location access).</summary>
    private static string? WifiName()
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("netsh", "wlan show interfaces")
            {
                RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
            };
            using var p = System.Diagnostics.Process.Start(psi);
            var text = p?.StandardOutput.ReadToEnd() ?? "";
            p?.WaitForExit(3000);
            var line = text.Split('\n').Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith("SSID", StringComparison.Ordinal) && !l.StartsWith("SSID BSSID", StringComparison.Ordinal));
            var name = line?.Split(':', 2).ElementAtOrDefault(1)?.Trim();
            return string.IsNullOrEmpty(name) ? null : name;
        }
        catch
        {
            return null;
        }
    }

    public void Dispose() => NetworkChange.NetworkAddressChanged -= OnChange;
}

/// <summary>
/// What kind of media is playing (pc_media): the source app and whether it plays. Never the
/// title, artist or the media itself.
/// </summary>
public sealed class MediaCollector(Recorder recorder, ConsentStore consent)
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private string? _last;

    public async Task Sample()
    {
        if (!consent.IsEnabled(PcCategory.Media)) return;
        try
        {
            _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            var session = _manager.GetCurrentSession();
            var source = session?.SourceAppUserModelId;
            var status = session?.GetPlaybackInfo()?.PlaybackStatus.ToString().ToLowerInvariant() ?? "none";
            var key = $"{source}|{status}";
            if (key == _last) return;
            _last = key;
            recorder.Record(PcCategory.Media, "media", DateTimeOffset.UtcNow,
                new JsonObject { ["source"] = source, ["status"] = status }, app: source);
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or UnauthorizedAccessException)
        {
            _manager = null;
        }
    }
}

/// <summary>
/// Whether the microphone or camera is in use and by which app (pc_av_in_use), from Windows'
/// own capability usage records. Never audio, video or images.
/// </summary>
public sealed class AvCollector(Recorder recorder, ConsentStore consent)
{
    private const string Root = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore";
    private HashSet<(string, string)> _inUse = [];

    public void Sample()
    {
        if (!consent.IsEnabled(PcCategory.AvInUse))
        {
            _inUse = [];
            return;
        }
        var uses = Read("microphone", "microphone").Concat(Read("webcam", "camera")).ToList();
        foreach (var (device, app, started) in AvDiff.Changes(_inUse, uses))
        {
            recorder.Record(PcCategory.AvInUse, "av_in_use", DateTimeOffset.UtcNow, new JsonObject
            {
                ["device"] = device, ["app"] = app, ["state"] = started ? "started" : "stopped",
            }, app: app);
        }
        _inUse = uses.Where(u => u.InUse).Select(u => (u.Device, u.App)).ToHashSet();
    }

    private static IEnumerable<AvUse> Read(string capability, string device)
    {
        using var key = Registry.CurrentUser.OpenSubKey($@"{Root}\{capability}");
        if (key is null) yield break;
        foreach (var (k, name) in Apps(key))
        {
            using (k)
            {
                var start = k.GetValue("LastUsedTimeStart") is long s ? s : 0;
                var stop = k.GetValue("LastUsedTimeStop") is long t ? t : 0;
                yield return new AvUse(device, name, start, stop);
            }
        }
    }

    /// <summary>Packaged apps are named by package; desktop apps by their path, '#' for '\'.</summary>
    private static IEnumerable<(RegistryKey, string)> Apps(RegistryKey key)
    {
        foreach (var sub in key.GetSubKeyNames())
        {
            if (sub == "NonPackaged")
            {
                using var np = key.OpenSubKey(sub);
                if (np is null) continue;
                foreach (var app in np.GetSubKeyNames())
                {
                    var k = np.OpenSubKey(app);
                    if (k is not null) yield return (k, Path.GetFileNameWithoutExtension(app.Replace('#', '\\')));
                }
            }
            else
            {
                var k = key.OpenSubKey(sub);
                if (k is not null) yield return (k, sub.Split('_')[0]);
            }
        }
    }
}
