using System.Text.Json;
using System.Text.Json.Nodes;
using Synapse.Agent.Collect;
using Synapse.Agent.Core;
using Synapse.Agent.Engine;
using Synapse.Agent.Net;

namespace Synapse.Agent;

/// <summary>The agent's single set of shared objects, and the timers that drive collection.</summary>
public sealed class AgentGraph : IDisposable
{
    public static readonly string DataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Synapse");

    public LocalDb Db { get; }
    public ConsentStore Consent { get; }
    public SessionStore Session { get; }
    public SupabaseApi Api { get; }
    public Recorder Recorder { get; }
    public Sync Sync { get; }
    public PcLearner Learner { get; }
    public DevicePresence Presence { get; }
    public Companion.CompanionHub Hub { get; } = new();

    private readonly ActiveWindowCollector _window;
    private readonly PresenceCollector _presence;
    private readonly PowerCollector _power;
    private readonly ProgramsCollector _programs;
    private readonly FilesCollector _files;
    private readonly NetworkCollector _network;
    private readonly MediaCollector _media;
    private readonly AvCollector _av;
    private readonly ConnectedDevicesCollector _devices;

    private readonly System.Windows.Forms.Timer _fast = new() { Interval = 1_000 };
    private readonly System.Windows.Forms.Timer _medium = new() { Interval = 15_000 };
    private readonly System.Windows.Forms.Timer _slow = new() { Interval = 10 * 60_000 };
    private DateTimeOffset _lastProgramSnapshot = DateTimeOffset.MinValue;

    public event Action? Uploaded;

    /// <summary>Raised when everything local is wiped (sign-out, another user), so in-memory state goes too.</summary>
    public event Action? Wiped;

    internal void RaiseWiped() => Wiped?.Invoke();

    public AgentGraph()
    {
        Directory.CreateDirectory(DataDir);
        Db = new LocalDb(Path.Combine(DataDir, "agent.db"));
        Consent = new ConsentStore(DataDir);
        Session = new SessionStore(new SecureStore(DataDir), Db);
        var (url, key) = LoadSettings();
        Api = new SupabaseApi(url, key);
        Recorder = new Recorder(Consent, Db);
        Sync = new Sync(this);
        Learner = new PcLearner(this);
        Presence = new DevicePresence(this);
        Act.Chime.Enabled = Db.Get("chimes") != "off";

        _window = new ActiveWindowCollector(Recorder, Consent);
        _presence = new PresenceCollector(Recorder, Consent, onIdle: () => _window.Pause());
        _power = new PowerCollector(Recorder, Db, onAway: () => _window.Pause());
        _programs = new ProgramsCollector(Recorder, Consent, Db);
        _files = new FilesCollector(Recorder, Consent);
        _network = new NetworkCollector(Recorder, Consent);
        _media = new MediaCollector(Recorder, Consent);
        _av = new AvCollector(Recorder, Consent);
        _devices = new ConnectedDevicesCollector(Recorder, Consent);

        _fast.Tick += (_, _) => { if (Recording) _window.Sample(); };
        _medium.Tick += async (_, _) =>
        {
            if (!Recording) return;
            _presence.Sample();
            _av.Sample();
            await _media.Sample();
        };
        _slow.Tick += async (_, _) => await SlowTick();
    }

    /// <summary>Signed in with at least one category on: the tray shows the recording icon.</summary>
    public bool Recording => Session.Current is not null && Consent.AnyEnabled;

    public void Start()
    {
        _fast.Start();
        _medium.Start();
        _slow.Start();
        if (Recording) _power.RecordStartupIfNew();
        _ = SlowTick();
    }

    private async Task SlowTick()
    {
        if (Recording)
        {
            _network.Snapshot();
            _devices.Snapshot();
            FolderSnapshot.RecordIfDue(Recorder, Consent, Db);
            if (DateTimeOffset.UtcNow - _lastProgramSnapshot > TimeSpan.FromHours(6))
            {
                _programs.Snapshot();
                _lastProgramSnapshot = DateTimeOffset.UtcNow;
            }
        }
        await UploadNow();
        try { await Learner.RunIfDue(); }
        catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { }
    }

    public async Task UploadNow()
    {
        try
        {
            await Sync.Run();
        }
        catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException)
        {
            // Offline or the server is unreachable: the queue keeps everything for the next try.
        }
        Uploaded?.Invoke();
    }

    /// <summary>Lets idle, lock and sleep end the current window session immediately.</summary>
    public void PauseWindow() => _window.Pause();

    private static (string, string) LoadSettings()
    {
        var url = Environment.GetEnvironmentVariable("SYNAPSE_SUPABASE_URL") ?? "";
        var key = Environment.GetEnvironmentVariable("SYNAPSE_SUPABASE_ANON_KEY") ?? "";
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.local.json");
        if (File.Exists(path))
        {
            var o = JsonNode.Parse(File.ReadAllText(path))?.AsObject();
            url = o?["supabaseUrl"]?.GetValue<string>() ?? url;
            key = o?["supabaseAnonKey"]?.GetValue<string>() ?? key;
        }
        return (url, key);
    }

    public void Dispose()
    {
        Presence.Dispose();
        _window.Pause();
        _fast.Dispose();
        _medium.Dispose();
        _slow.Dispose();
        _power.Dispose();
        _files.Dispose();
        _network.Dispose();
        _devices.Dispose();
        Db.Dispose();
    }
}

/// <summary>What the windows can do. The rules around consent live here, as on the phone.</summary>
public static class AgentActions
{
    public static async Task OnSignedIn(AgentGraph g, Session s)
    {
        if (g.Session.LastUserId is not null && g.Session.LastUserId != s.UserId)
        {
            // A different person on this PC: nothing of the previous user's carries over.
            WipeLocal(g);
            g.Session.ResetDeviceId();
        }
        g.Session.Save(s);
        await g.UploadNow();      // registers this PC
        await g.Presence.Beat();  // and shows it online straight away
    }

    /// <summary>Switching a category off stops it at once and removes its events still on the PC.</summary>
    public static async Task SetConsent(AgentGraph g, PcCategory c, bool on)
    {
        g.Consent.Set(c, on);
        if (!on)
        {
            g.Db.DeleteCategory(c.Key());
            if (c == PcCategory.ActiveWindow) g.PauseWindow();
        }
        await g.UploadNow();
    }

    public static void SignOut(AgentGraph g)
    {
        g.Presence.GoOfflineNow();   // while the session still exists
        g.PauseWindow();
        WipeLocal(g);
        g.Session.Save(null);
    }

    /// <summary>Every server row the user owns plus what is still only on this PC, as one JSON file.</summary>
    public static async Task Export(AgentGraph g, string path)
    {
        var s = await g.Sync.FreshSession() ?? throw new IOException("Not signed in");
        var server = new JsonObject();
        foreach (var table in new[] { "devices", "consent_settings", "consent_audit", "events", "places",
                     "routines", "task_rules", "action_log", "plans", "device_triggers", "rule_dependencies",
                     "documents", "timetable_entries", "connector_accounts", "calendar_events", "guide_messages",
                     "briefs", "user_settings", "rule_level_history", "export_jobs", "embeddings", "profiles" })
        {
            var all = new JsonArray();
            for (var offset = 0; ; offset += 1000)
            {
                var page = await g.Api.Select(s, table, $"select=*&limit=1000&offset={offset}");
                var n = page.Count;
                foreach (var row in page.ToList()) { page.Remove(row); all.Add(row); }
                if (n < 1000) break;
            }
            server[table] = all;
        }
        var unsent = new JsonArray();
        foreach (var e in g.Db.Oldest(int.MaxValue))
            unsent.Add(JsonSerializer.SerializeToNode(e));
        var doc = new JsonObject
        {
            ["exported_at"] = DateTimeOffset.UtcNow.ToString("o"),
            ["user_id"] = s.UserId,
            ["server"] = server,
            ["this_pc"] = new JsonObject { ["unsent_events"] = unsent },
        };
        await File.WriteAllTextAsync(path, doc.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>
    /// Deletes the account and every server row (through the delete-account function), then
    /// everything on this PC. If the server cannot be reached nothing is deleted.
    /// </summary>
    public static async Task DeleteEverything(AgentGraph g)
    {
        var s = await g.Sync.FreshSession();
        if (s is not null) await g.Api.DeleteAccount(s);
        SignOut(g);
    }

    private static void WipeLocal(AgentGraph g)
    {
        g.Consent.Clear();
        g.Db.DeleteAll();
        g.RaiseWiped();
    }
}
