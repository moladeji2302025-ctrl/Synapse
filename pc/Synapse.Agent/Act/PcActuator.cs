using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using Windows.Devices.Radios;
using Windows.Media.Control;

namespace Synapse.Agent.Act;

/// <summary>
/// The PC actions a trigger may ask for, all through official Windows interfaces: volume and
/// mute (Core Audio), Wi-Fi and Bluetooth radios, launching an installed app from the Start
/// menu by its name, and locking the PC. Never payments, passwords or an arbitrary command: a
/// launch names a Start-menu entry, and no path or argument from the server is ever run. A file
/// to open must be a document or media file (by extension) inside the user's own Documents,
/// Desktop, Downloads, Pictures, Music or Videos folders; a link must be http or https.
/// </summary>
public static class PcActuator
{
    public static readonly string[] Actions =
        ["pc_mute", "pc_unmute", "pc_volume", "pc_wifi_on", "pc_wifi_off", "pc_bluetooth_on", "pc_bluetooth_off", "pc_launch", "pc_lock",
         "pc_media_pause", "pc_media_play", "pc_focus_assist_on", "pc_focus_assist_off", "pc_open_file", "pc_open_url"];

    /// <summary>Document and media types a task may open; never anything that runs.</summary>
    public static readonly HashSet<string> OpenableTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".odt", ".rtf", ".txt", ".md", ".ppt", ".pptx", ".odp", ".xls", ".xlsx",
        ".ods", ".csv", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".mp3", ".m4a", ".wav", ".mp4", ".mkv", ".epub",
    };

    /// <summary>The one parameter an action takes, whichever key the task stored it under.</summary>
    public static string? ParamOf(JsonNode? p)
    {
        foreach (var k in new[] { "value", "app", "url", "file" })
            if (p?[k] is JsonValue v) return v.ToString();
        return null;
    }

    public static string Describe(string action, string? param) => action switch
    {
        "pc_mute" => "Mute this PC",
        "pc_unmute" => "Unmute this PC",
        "pc_volume" => $"Volume {param ?? ""}%",
        "pc_wifi_on" => "Wi-Fi on",
        "pc_wifi_off" => "Wi-Fi off",
        "pc_bluetooth_on" => "Bluetooth on",
        "pc_bluetooth_off" => "Bluetooth off",
        "pc_launch" => $"Open {param}",
        "pc_lock" => "Lock this PC",
        "pc_media_pause" => "Pause playback",
        "pc_media_play" => "Resume playback",
        "pc_focus_assist_on" => "Notifications off",
        "pc_focus_assist_off" => "Notifications on",
        "pc_open_file" => $"Open {Path.GetFileName(param ?? "")}",
        "pc_open_url" => $"Open {(Uri.TryCreate(param, UriKind.Absolute, out var u) ? u.Host : "link")}",
        _ => action,
    };

    /// <summary>Runs the action; returns false if Windows refused or it is not possible here.</summary>
    public static async Task<bool> Run(string action, string? param)
    {
        try
        {
            switch (action)
            {
                case "pc_mute": Audio.SetMute(true); return true;
                case "pc_unmute": Audio.SetMute(false); return true;
                case "pc_volume":
                    if (!int.TryParse(param, out var level) || level is < 0 or > 100) return false;
                    Audio.SetVolume(level / 100f);
                    return true;
                case "pc_wifi_on": return await SetRadio(RadioKind.WiFi, RadioState.On);
                case "pc_wifi_off": return await SetRadio(RadioKind.WiFi, RadioState.Off);
                case "pc_bluetooth_on": return await SetRadio(RadioKind.Bluetooth, RadioState.On);
                case "pc_bluetooth_off": return await SetRadio(RadioKind.Bluetooth, RadioState.Off);
                case "pc_launch": return Launch(param);
                case "pc_lock": return LockWorkStation();
                case "pc_media_pause": return await Media(play: false);
                case "pc_media_play": return await Media(play: true);
                case "pc_focus_assist_on": return SetToasts(false);
                case "pc_focus_assist_off": return SetToasts(true);
                case "pc_open_file": return OpenFile(param);
                case "pc_open_url": return OpenUrl(param);
                default: return false;
            }
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static async Task<bool> SetRadio(RadioKind kind, RadioState state)
    {
        if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return false;
        var radios = (await Radio.GetRadiosAsync()).Where(r => r.Kind == kind).ToList();
        if (radios.Count == 0) return false;
        var ok = true;
        foreach (var r in radios) ok &= await r.SetStateAsync(state) == RadioAccessStatus.Allowed;
        return ok;
    }

    /// <summary>Start-menu entries by display name, the only things a trigger can open.</summary>
    public static Dictionary<string, string> StartMenuApps()
    {
        var apps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                     Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                 })
        {
            if (!Directory.Exists(root)) continue;
            foreach (var lnk in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                apps.TryAdd(Path.GetFileNameWithoutExtension(lnk), lnk);
        }
        return apps;
    }

    private static bool Launch(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || !StartMenuApps().TryGetValue(name, out var lnk)) return false;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(lnk) { UseShellExecute = true });
        return true;
    }

    private static async Task<bool> Media(bool play)
    {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var session = manager.GetCurrentSession();
        if (session is null) return false;
        return play ? await session.TryPlayAsync() : await session.TryPauseAsync();
    }

    /// <summary>
    /// The Windows "Notifications" switch for this user (Settings, System, Notifications): off
    /// silences app banners and sounds, the nearest thing to Focus that Windows lets an app set.
    /// </summary>
    private static bool SetToasts(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"SoftwareMicrosoftWindowsCurrentVersionPushNotifications");
        key.SetValue("ToastEnabled", on ? 1 : 0, RegistryValueKind.DWord);
        return true;
    }

    private static readonly Environment.SpecialFolder[] OpenRoots =
    [
        Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.MyPictures,
        Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos,
    ];

    private static IEnumerable<string> Roots() =>
        OpenRoots.Select(Environment.GetFolderPath)
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"))
            .Where(r => r.Length > 0 && Directory.Exists(r))
            .Select(r => Path.GetFullPath(r).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar);

    /// <summary>The file a task names, if it is an openable type inside the user's own folders.</summary>
    public static string? ResolveFile(string? name, IEnumerable<string>? roots = null)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var allowed = (roots ?? Roots()).ToList();
        if (!OpenableTypes.Contains(Path.GetExtension(name))) return null;
        if (Path.IsPathRooted(name))
        {
            var full = Path.GetFullPath(name);
            return allowed.Any(r => full.StartsWith(r, StringComparison.OrdinalIgnoreCase)) && File.Exists(full) ? full : null;
        }
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 4 };
        foreach (var root in allowed)
        {
            var hit = Directory.EnumerateFiles(root, name, options).FirstOrDefault();
            if (hit is not null) return hit;
        }
        return null;
    }

    private static bool OpenFile(string? name)
    {
        var file = ResolveFile(name);
        if (file is null) return false;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file) { UseShellExecute = true });
        return true;
    }

    public static Uri? SafeUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) ? u : null;

    private static bool OpenUrl(string? url)
    {
        var u = SafeUrl(url);
        if (u is null) return false;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
        return true;
    }

    [DllImport("user32.dll")]
    private static extern bool LockWorkStation();
}

/// <summary>The default playback device's volume and mute, through Core Audio.</summary>
internal static class Audio
{
    public static void SetMute(bool mute)
    {
        var v = Endpoint();
        try { Marshal.ThrowExceptionForHR(v.SetMute(mute, Guid.Empty)); }
        finally { Marshal.ReleaseComObject(v); }
    }

    public static void SetVolume(float level)
    {
        var v = Endpoint();
        try { Marshal.ThrowExceptionForHR(v.SetMasterVolumeLevelScalar(level, Guid.Empty)); }
        finally { Marshal.ReleaseComObject(v); }
    }

    private static IAudioEndpointVolume Endpoint()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        try
        {
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0 /* render */, 1 /* multimedia */, out var device));
            try
            {
                var iid = typeof(IAudioEndpointVolume).GUID;
                Marshal.ThrowExceptionForHR(device.Activate(ref iid, 1 /* CLSCTX_INPROC_SERVER */, IntPtr.Zero, out var o));
                return (IAudioEndpointVolume)o;
            }
            finally { Marshal.ReleaseComObject(device); }
        }
        finally { Marshal.ReleaseComObject(enumerator); }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr notify);
        int UnregisterControlChangeNotify(IntPtr notify);
        int GetChannelCount(out uint count);
        int SetMasterVolumeLevel(float levelDb, Guid context);
        int SetMasterVolumeLevelScalar(float level, Guid context);
        int GetMasterVolumeLevel(out float levelDb);
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint channel, float levelDb, Guid context);
        int SetChannelVolumeLevelScalar(uint channel, float level, Guid context);
        int GetChannelVolumeLevel(uint channel, out float levelDb);
        int GetChannelVolumeLevelScalar(uint channel, out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, Guid context);
    }
}
