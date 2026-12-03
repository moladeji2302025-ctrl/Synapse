using System.Text.Json;

namespace Synapse.Agent.Core;

/// <summary>
/// The PC's consent categories. Keys match the server's list (migration 0002); each is off
/// until the user switches it on, and nothing in a category is recorded while it is off.
/// </summary>
public enum PcCategory
{
    ActiveWindow,
    PowerState,
    Presence,
    Programs,
    Files,
    NetworkDevices,
    Media,
    AvInUse,
    ScreenCompanion,
}

public static class PcCategories
{
    public static string Key(this PcCategory c) => c switch
    {
        PcCategory.ActiveWindow => "pc_active_window",
        PcCategory.PowerState => "pc_power_state",
        PcCategory.Presence => "pc_presence",
        PcCategory.Programs => "pc_programs",
        PcCategory.Files => "pc_files",
        PcCategory.NetworkDevices => "pc_network_devices",
        PcCategory.Media => "pc_media",
        PcCategory.AvInUse => "pc_av_in_use",
        PcCategory.ScreenCompanion => "screen_companion",
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };

    public static string Label(this PcCategory c) => c switch
    {
        PcCategory.ActiveWindow => "Active app and window",
        PcCategory.PowerState => "Start-up, sleep, lock and battery",
        PcCategory.Presence => "Idle or active",
        PcCategory.Programs => "Programs",
        PcCategory.Files => "Files opened",
        PcCategory.NetworkDevices => "Networks",
        PcCategory.Media => "Media playing",
        PcCategory.AvInUse => "Microphone and camera in use",
        PcCategory.ScreenCompanion => "Screen companion",
        _ => c.ToString(),
    };
}

/// <summary>The user's switches, kept in %LOCALAPPDATA%\Synapse\consent.json.</summary>
public sealed class ConsentStore
{
    private readonly string _path;
    private readonly object _lock = new();
    private State _state;

    public event Action? Changed;

    private sealed class State
    {
        public Dictionary<string, bool> Enabled { get; set; } = new();
        /// <summary>When each switch last changed on this PC (Unix ms), to settle edits made on the web.</summary>
        public Dictionary<string, long> ChangedAt { get; set; } = new();
        public bool Onboarded { get; set; }
    }

    public ConsentStore(string dataDir)
    {
        _path = Path.Combine(dataDir, "consent.json");
        _state = Load();
    }

    private State Load()
    {
        try
        {
            if (File.Exists(_path)) return JsonSerializer.Deserialize<State>(File.ReadAllText(_path)) ?? new State();
        }
        catch (JsonException) { }
        return new State();
    }

    private void Save() => File.WriteAllText(_path, JsonSerializer.Serialize(_state));

    public bool IsEnabled(PcCategory c)
    {
        lock (_lock) return _state.Enabled.TryGetValue(c.Key(), out var on) && on;
    }

    public long ChangedAt(PcCategory c)
    {
        lock (_lock) return _state.ChangedAt.TryGetValue(c.Key(), out var t) ? t : 0;
    }

    public bool AnyEnabled => Enum.GetValues<PcCategory>().Any(IsEnabled);

    public bool Onboarded
    {
        get { lock (_lock) return _state.Onboarded; }
        set { lock (_lock) { _state.Onboarded = value; Save(); } }
    }

    public void Set(PcCategory c, bool on)
    {
        lock (_lock)
        {
            _state.Enabled[c.Key()] = on;
            _state.ChangedAt[c.Key()] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            Save();
        }
        Changed?.Invoke();
    }

    public void Clear()
    {
        lock (_lock)
        {
            _state = new State();
            Save();
        }
        Changed?.Invoke();
    }
}
