using System.Text.Json.Nodes;
using Synapse.Agent.Core;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Synapse.Agent.Collect;

/// <summary>
/// Devices connected to the PC (pc_network_devices, "Networks and devices"): Bluetooth devices
/// as they connect and disconnect (headphones, a phone, a keyboard), by name only, and removable
/// drives by label and size. Nothing on a device is read.
/// </summary>
public sealed class ConnectedDevicesCollector : IDisposable
{
    private readonly Recorder _recorder;
    private readonly ConsentStore _consent;
    private readonly DeviceWatcher? _watcher;
    private readonly Dictionary<string, string> _names = [];
    private string? _lastDrives;

    public ConnectedDevicesCollector(Recorder recorder, ConsentStore consent)
    {
        _recorder = recorder;
        _consent = consent;
        try
        {
            _watcher = DeviceInformation.CreateWatcher(
                BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected));
            _watcher.Added += (_, d) => Seen(d.Id, d.Name, "connected");
            _watcher.Removed += (_, d) =>
            {
                lock (_names) if (_names.Remove(d.Id, out var name)) Record(name, "disconnected");
            };
            _watcher.Start();
        }
        catch (Exception e) when (e is InvalidOperationException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            _watcher = null;   // no Bluetooth on this PC
        }
    }

    private void Seen(string id, string name, string state)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        lock (_names) _names[id] = name;
        Record(name, state);
    }

    private void Record(string name, string state)
    {
        if (!_consent.IsEnabled(PcCategory.NetworkDevices)) return;
        _recorder.Record(PcCategory.NetworkDevices, "device", DateTimeOffset.UtcNow, new JsonObject
        {
            ["kind"] = "bluetooth", ["name"] = name, ["state"] = state,
        });
    }

    /// <summary>Removable drives present now; recorded when the set changes.</summary>
    public void Snapshot()
    {
        if (!_consent.IsEnabled(PcCategory.NetworkDevices)) return;
        var drives = DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Removable && d.IsReady)
            .Select(d => new JsonObject
            {
                ["label"] = string.IsNullOrWhiteSpace(d.VolumeLabel) ? null : d.VolumeLabel,
                ["size_gb"] = Math.Round(d.TotalSize / 1e9, 1),
            })
            .ToList();
        var key = string.Join("|", drives.Select(d => d.ToJsonString()));
        if (key == _lastDrives) return;
        _lastDrives = key;
        _recorder.Record(PcCategory.NetworkDevices, "drives", DateTimeOffset.UtcNow, new JsonObject
        {
            ["removable"] = new JsonArray(drives.Cast<JsonNode>().ToArray()),
        });
    }

    public void Dispose()
    {
        try { _watcher?.Stop(); }
        catch (InvalidOperationException) { }
    }
}

/// <summary>
/// The shape of the user's own folders (pc_files, "Files opened"): once a week, the folder names
/// under Documents, Desktop and Downloads, three levels deep, with how many files each holds.
/// Folder names only: no file names, no contents. Hidden and system folders are skipped.
/// </summary>
public static class FolderSnapshot
{
    public const int MaxDepth = 3;
    public const int MaxFolders = 400;

    public static JsonArray Take(string root, int maxDepth = MaxDepth, int maxFolders = MaxFolders)
    {
        var list = new JsonArray();
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
        void Walk(string dir, string rel, int depth)
        {
            if (depth > maxDepth || list.Count >= maxFolders) return;
            foreach (var sub in Directory.EnumerateDirectories(dir, "*", options).Order())
            {
                if (list.Count >= maxFolders) return;
                var path = rel.Length == 0 ? Path.GetFileName(sub) : rel + "/" + Path.GetFileName(sub);
                list.Add(new JsonObject { ["path"] = path, ["files"] = Directory.EnumerateFiles(sub, "*", options).Count() });
                Walk(sub, path, depth + 1);
            }
        }
        if (Directory.Exists(root)) Walk(root, "", 1);
        return list;
    }

    public static void RecordIfDue(Recorder recorder, ConsentStore consent, LocalDb db)
    {
        if (!consent.IsEnabled(PcCategory.Files)) return;
        var last = long.TryParse(db.Get("folders_at"), out var t) ? t : 0;
        var now = DateTimeOffset.UtcNow;
        if (now.ToUnixTimeMilliseconds() - last < 7 * 86_400_000L) return;
        var roots = new (string Name, string Path)[]
        {
            ("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
            ("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.Desktop)),
            ("Downloads", System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")),
        };
        var payload = new JsonObject();
        foreach (var (name, path) in roots) payload[name.ToLowerInvariant()] = Take(path);
        recorder.Record(PcCategory.Files, "folders", now, payload);
        db.Put("folders_at", now.ToUnixTimeMilliseconds().ToString());
    }
}
