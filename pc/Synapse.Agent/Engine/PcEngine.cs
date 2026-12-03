using System.Text.Json;
using System.Text.Json.Nodes;
using Synapse.Agent.Act;
using Synapse.Agent.Core;
using Synapse.Agent.Net;

namespace Synapse.Agent.Engine;

/// <summary>
/// Runs the tasks triggered by this PC's own events: pulls them from task_rules (those whose
/// condition.event is a PC event), listens to the recorder (so only events of categories the
/// user switched on can trigger anything), and when one holds either acts here, at the task's
/// level (suggest, ask first, or announce with Cancel), or sends a device trigger to the device
/// the task names. Every offer and outcome goes to action_log, and the answers move the task on
/// the earned-autonomy ladder; the ladder changes are written back to the task. State is kept
/// in the local database so tasks still run, and logs wait, while the PC is offline.
/// </summary>
public sealed class PcEngine : IDisposable
{
    private readonly AgentGraph _g;
    private readonly SynchronizationContext _ui;
    private readonly CancellationTokenSource _stop = new();
    private readonly object _lock = new();
    private State _state;
    private DateTimeOffset _lastPull = DateTimeOffset.MinValue;

    private sealed class Awaiting
    {
        public string TriggerId { get; set; } = "";
        public string RuleId { get; set; } = "";
        public string Action { get; set; } = "";
        public string Level { get; set; } = "";
        public string Target { get; set; } = "";
        public long Since { get; set; }
    }

    private sealed class State
    {
        public List<PcRule> Rules { get; set; } = [];
        public HashSet<string> Dirty { get; set; } = [];
        public List<Awaiting> Awaiting { get; set; } = [];
        public Dictionary<string, long> LastFired { get; set; } = [];
        public Dictionary<string, long> LastDone { get; set; } = [];
        public List<JsonObject> LogOutbox { get; set; } = [];
    }

    private const string Key = "pc_engine";
    private static readonly JsonSerializerOptions Json = new();

    public PcEngine(AgentGraph g, SynchronizationContext ui)
    {
        _g = g;
        _ui = ui;
        _state = Load();
        _g.Recorder.Recorded += OnRecorded;
    }

    private State Load()
    {
        try
        {
            var text = _g.Db.Get(Key);
            if (text is not null) return JsonSerializer.Deserialize<State>(text, Json) ?? new State();
        }
        catch (JsonException) { }
        return new State();
    }

    private void Save()
    {
        lock (_lock) _g.Db.Put(Key, JsonSerializer.Serialize(_state, Json));
    }

    /// <summary>Signed out or a different user: nothing of the previous user's tasks stays.</summary>
    public void Reset()
    {
        lock (_lock) _state = new State();
        _g.Db.Put(Key, null);
    }

    public void Start() => _ = Task.Run(Loop);

    private async Task Loop()
    {
        while (!_stop.IsCancellationRequested)
        {
            try { await Tick(); }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or JsonException) { }
            await Task.Delay(TimeSpan.FromMinutes(1), _stop.Token).ContinueWith(_ => { });
        }
    }

    /// <summary>Every minute: send waiting logs and ladder changes, check sent triggers, and every 10 minutes pull the tasks.</summary>
    private async Task Tick()
    {
        var s = await _g.Sync.FreshSession();
        if (s is null || _g.Session.DeviceRegisteredFor != s.UserId) return;
        await FlushLogs(s);
        await PushRuleChanges(s);
        await CheckAwaiting(s);
        if (DateTimeOffset.UtcNow - _lastPull > TimeSpan.FromMinutes(10))
        {
            await PullRules(s);
            _lastPull = DateTimeOffset.UtcNow;
        }
    }

    private static string? Str(JsonNode? n, string k) => n?[k] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    private static int? Int(JsonNode? n, string k) => n?[k] is JsonValue v && v.TryGetValue<int>(out var i) ? i : null;
    private static bool? Bool(JsonNode? n, string k) => n?[k] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : null;
    private static long Ms(string? iso) => DateTimeOffset.TryParse(iso, out var t) ? t.ToUnixTimeMilliseconds() : 0;

    private async Task PullRules(Session s)
    {
        var deps = (await _g.Api.Select(s, "rule_dependencies", "select=rule_id,needs_rule_id,expires_after_s"))
            .GroupBy(d => Str(d, "rule_id") ?? "")
            .ToDictionary(g => g.Key, g => g.Select(d => new Need(Str(d, "needs_rule_id") ?? "", Int(d, "expires_after_s") ?? 3600)).ToList());
        var rows = await _g.Api.Select(s, "task_rules", "select=*&active=eq.true");
        var rules = new List<PcRule>();
        foreach (var r in rows)
        {
            var evt = Str(r?["condition"], "event");
            var id = Str(r, "id");
            var action = Str(r, "action");
            if (evt is null || !PcRules.Events.Contains(evt) || id is null || action is null) continue;
            if (Str(r, "verdict") == "rejected") continue;
            rules.Add(new PcRule(id, action, evt, Int(r, "bucket"), Str(r, "place_id"), Bool(r, "calendar_busy"),
                Str(r, "target_device_id"), r?["params"] as JsonObject is { } p ? (JsonObject)p.DeepClone() : new JsonObject(),
                Str(r, "level") ?? "suggest", Str(r, "max_level") ?? "ask_first",
                Int(r, "accepted") ?? 0, Int(r, "rejected") ?? 0, Int(r, "observed") ?? 0, Ms(Str(r, "locked_until")),
                deps.GetValueOrDefault(id) ?? []));
        }

        // When each task was last done, for tasks that wait on another.
        var since = DateTimeOffset.UtcNow.AddDays(-1).ToString("o");
        var done = await _g.Api.Select(s, "action_log",
            $"select=rule_id,at&outcome=in.(executed,manual)&rule_id=not.is.null&at=gte.{Uri.EscapeDataString(since)}");
        lock (_lock)
        {
            // A task changed here and not yet sent keeps its local ladder state.
            var local = _state.Rules.ToDictionary(r => r.Id);
            _state.Rules = rules.Select(r => _state.Dirty.Contains(r.Id) && local.TryGetValue(r.Id, out var l)
                ? r.With(l.Autonomy) : r).ToList();
            foreach (var d in done)
            {
                var rid = Str(d, "rule_id");
                var at = Ms(Str(d, "at"));
                if (rid is not null && at > _state.LastDone.GetValueOrDefault(rid)) _state.LastDone[rid] = at;
            }
        }
        Save();
    }

    private async Task PushRuleChanges(Session s)
    {
        List<PcRule> dirty;
        lock (_lock) dirty = _state.Rules.Where(r => _state.Dirty.Contains(r.Id)).ToList();
        foreach (var r in dirty)
        {
            await _g.Api.Patch(s, "task_rules", $"id=eq.{r.Id}", new JsonObject
            {
                ["level"] = r.Level,
                ["accepted"] = r.Accepted,
                ["rejected"] = r.Rejected,
                ["observed"] = r.Observed,
                ["locked_until"] = r.LockedUntil > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(r.LockedUntil).ToString("o") : null,
                ["updated_at"] = DateTimeOffset.UtcNow.ToString("o"),
            });
            lock (_lock) _state.Dirty.Remove(r.Id);
        }
        if (dirty.Count > 0) Save();
    }

    private async Task FlushLogs(Session s)
    {
        List<JsonObject> logs;
        lock (_lock) logs = [.. _state.LogOutbox];
        if (logs.Count == 0) return;
        var rows = new JsonArray();
        foreach (var l in logs)
        {
            var row = (JsonObject)l.DeepClone();
            row["user_id"] = s.UserId;
            rows.Add(row);
        }
        await _g.Api.Upsert(s, "action_log", "id", rows, ignoreDuplicates: true);
        lock (_lock) _state.LogOutbox.RemoveAll(l => logs.Contains(l));
        Save();
    }

    private void Log(PcRule r, string outcome, string? device, long conditionMetAt)
    {
        lock (_lock)
        {
            _state.LogOutbox.Add(new JsonObject
            {
                ["id"] = Guid.NewGuid().ToString(),
                ["rule_id"] = r.Id,
                ["device_id"] = device,
                ["action"] = r.Action,
                ["level"] = r.EffectiveLevel.Key(),
                ["outcome"] = outcome,
                ["condition_met_at"] = DateTimeOffset.FromUnixTimeMilliseconds(conditionMetAt).ToString("o"),
                ["at"] = DateTimeOffset.UtcNow.ToString("o"),
            });
        }
        Save();
    }

    private void Update(string ruleId, Func<Autonomy, Autonomy> change)
    {
        lock (_lock)
        {
            var i = _state.Rules.FindIndex(r => r.Id == ruleId);
            if (i < 0) return;
            _state.Rules[i] = _state.Rules[i].With(change(_state.Rules[i].Autonomy));
            _state.Dirty.Add(ruleId);
        }
        Save();
    }

    private void OnRecorded(QueuedEvent e)
    {
        string? evt;
        try { evt = PcRules.EventOf(e); }
        catch (JsonException) { return; }
        if (evt is null) return;
        _ = Task.Run(async () =>
        {
            try { await Fire(evt, e.Ts); }
            catch (Exception ex) when (ex is IOException or HttpRequestException or TaskCanceledException or JsonException) { }
        });
    }

    private async Task Fire(string evt, long at)
    {
        List<PcRule> candidates;
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        lock (_lock)
        {
            candidates = _state.Rules.Where(r => r.Event == evt &&
                nowMs - _state.LastFired.GetValueOrDefault(r.Id) > PcRules.CooldownMs &&
                PcRules.NeedsMet(r, _state.LastDone, nowMs)).ToList();
        }
        if (candidates.Count == 0) return;

        var s = await _g.Sync.FreshSession();
        var now = new PcNow(
            PcRules.BucketOf(DateTimeOffset.Now),
            candidates.Any(r => r.CalendarBusy is not null) && s is not null ? await Busy(s) : null,
            candidates.Any(r => r.PlaceId is not null) && s is not null ? await Place(s) : null);

        foreach (var r in candidates.Where(r => PcRules.Holds(r, evt, now)))
        {
            lock (_lock) _state.LastFired[r.Id] = nowMs;
            Save();
            if (r.RunsHere(_g.Session.DeviceId)) await RunHere(r, at);
            else if (s is not null && r.TargetDeviceId is not null) await Send(s, r, at);
        }
    }

    /// <summary>Busy now in a linked calendar (needs calendar consent; events exist only with it).</summary>
    private async Task<bool?> Busy(Session s)
    {
        var now = Uri.EscapeDataString(DateTimeOffset.UtcNow.ToString("o"));
        var rows = await _g.Api.Select(s, "calendar_events",
            $"select=id&busy=eq.true&all_day=eq.false&starts_at=lte.{now}&ends_at=gt.{now}&limit=1");
        return rows.Count > 0;
    }

    /// <summary>The place the phone last reported entering, within the last 12 hours (needs location consent).</summary>
    private async Task<string?> Place(Session s)
    {
        var rows = await _g.Api.Select(s, "events",
            "select=payload,ts&category=eq.location&type=eq.place&order=ts.desc&limit=1");
        var last = rows.FirstOrDefault();
        if (last is null || Str(last["payload"], "change") != "entered") return null;
        return DateTimeOffset.UtcNow - DateTimeOffset.Parse(Str(last, "ts")!) < TimeSpan.FromHours(12)
            ? Str(last["payload"], "place_id") : null;
    }

    private async Task RunHere(PcRule r, long at)
    {
        if (!PcActuator.Actions.Contains(r.Action)) return;
        var me = _g.Session.DeviceId;
        var param = PcActuator.ParamOf(r.Params);
        var title = PcActuator.Describe(r.Action, param);
        var level = r.EffectiveLevel;
        var now = () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        Log(r, level switch { Level.Suggest => "suggested", Level.AskFirst => "asked", _ => "announced" }, me, at);
        var answer = await PromptForm.On(_ui, () => level == Level.Always
            ? PromptForm.Announce(title)
            : PromptForm.Ask(title, speak: level == Level.AskFirst));

        if (level == Level.Always)
        {
            if (answer == PromptAnswer.No)
            {
                Log(r, "cancelled", me, at);
                Update(r.Id, a => a.CancelOrUndo(now()));
                return;
            }
        }
        else if (answer == PromptAnswer.Yes)
        {
            Log(r, "accepted", me, at);
        }
        else
        {
            Log(r, answer == PromptAnswer.No ? "rejected" : "expired", me, at);
            if (answer == PromptAnswer.No) Update(r.Id, a => a.Reject());
            return;
        }

        var ok = await PcActuator.Run(r.Action, param);
        Chime.Play(ok ? ChimeKind.Done : ChimeKind.Soft);
        Log(r, ok ? "executed" : "failed", me, at);
        if (ok)
        {
            Update(r.Id, a => a.Accept(now()));
            lock (_lock) _state.LastDone[r.Id] = now();
            Save();
        }
    }

    /// <summary>The task acts on another device: send it a trigger and wait for its outcome.</summary>
    private async Task Send(Session s, PcRule r, long at)
    {
        var id = Guid.NewGuid().ToString();
        var level = r.EffectiveLevel;
        await _g.Api.Upsert(s, "device_triggers", "id", [new JsonObject
        {
            ["id"] = id,
            ["user_id"] = s.UserId,
            ["source_device_id"] = _g.Session.DeviceId,
            ["target_device_id"] = r.TargetDeviceId,
            ["rule_id"] = r.Id,
            ["action"] = r.Action,
            ["params"] = r.Params.DeepClone(),
            ["level"] = level.Key(),
        }], ignoreDuplicates: true);
        Log(r, level switch { Level.Suggest => "suggested", Level.AskFirst => "asked", _ => "announced" }, r.TargetDeviceId, at);
        lock (_lock)
        {
            _state.Awaiting.Add(new Awaiting
            {
                TriggerId = id, RuleId = r.Id, Action = r.Action, Level = level.Key(), Target = r.TargetDeviceId!,
                Since = at,
            });
        }
        Save();
    }

    /// <summary>Outcomes of triggers this PC sent: logged once, and fed to the ladder.</summary>
    private async Task CheckAwaiting(Session s)
    {
        List<Awaiting> waiting;
        lock (_lock)
        {
            _state.Awaiting.RemoveAll(a => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - a.Since > 3_600_000);
            waiting = [.. _state.Awaiting];
        }
        if (waiting.Count == 0) return;
        var ids = string.Join(",", waiting.Select(w => w.TriggerId));
        var rows = await _g.Api.Select(s, "device_triggers", $"select=id,outcome&id=in.({ids})&done_at=not.is.null");
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (var row in rows)
        {
            var w = waiting.FirstOrDefault(x => x.TriggerId == Str(row, "id"));
            var outcome = Str(row, "outcome");
            if (w is null || outcome is null) continue;
            PcRule? rule;
            lock (_lock) rule = _state.Rules.FirstOrDefault(r => r.Id == w.RuleId);
            if (rule is not null)
            {
                Log(rule, outcome, w.Target, w.Since);
                switch (outcome)
                {
                    case "executed":
                        Update(rule.Id, a => a.Accept(now));
                        lock (_lock) _state.LastDone[rule.Id] = now;
                        break;
                    case "rejected": Update(rule.Id, a => a.Reject()); break;
                    case "cancelled": Update(rule.Id, a => a.CancelOrUndo(now)); break;
                }
            }
            lock (_lock) _state.Awaiting.RemoveAll(a => a.TriggerId == w.TriggerId);
        }
        Save();
    }

    public void Dispose()
    {
        _g.Recorder.Recorded -= OnRecorded;
        _stop.Cancel();
        _stop.Dispose();
    }
}
