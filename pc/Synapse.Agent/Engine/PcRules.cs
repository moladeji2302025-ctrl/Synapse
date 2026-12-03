using System.Text.Json.Nodes;
using Synapse.Agent.Core;

namespace Synapse.Agent.Engine;

public enum Level { Suggest, AskFirst, Always }

public static class Levels
{
    public static string Key(this Level l) => l switch
    {
        Level.Suggest => "suggest",
        Level.AskFirst => "ask_first",
        _ => "always",
    };

    public static Level Parse(string? key) => key switch
    {
        "always" => Level.Always,
        "ask_first" => Level.AskFirst,
        _ => Level.Suggest,
    };
}

/// <summary>
/// Earned autonomy, the same ladder as the phone's (FYP definition, "Earned autonomy"): the
/// chance of a yes is Beta(1 + accepted, 1 + rejected); a task starts at suggest, moves to ask
/// first after 3 occurrences, to always when the mean reaches 0.85 with at least 6 answers, one
/// level at a time. A cancel drops it one level and blocks any rise for a week.
/// </summary>
public sealed record Autonomy(Level Level, int Accepted, int Rejected, int Observed, long LockedUntil)
{
    public const int AskFirstAfterObserved = 3;
    public const double AlwaysAtMean = 0.85;
    public const int AlwaysAfterResponses = 6;
    public const long LockMs = 7 * 86_400_000L;

    public int Responses => Accepted + Rejected;
    public double Mean => (Accepted + 1.0) / (Responses + 2.0);

    public Autonomy Accept(long now) => (this with { Accepted = Accepted + 1, Observed = Observed + 1 }).Rise(now);
    public Autonomy Reject() => this with { Rejected = Rejected + 1 };

    public Autonomy CancelOrUndo(long now) => this with
    {
        Rejected = Rejected + 1,
        Level = Level == Level.Suggest ? Level.Suggest : Level - 1,
        LockedUntil = now + LockMs,
    };

    private Autonomy Rise(long now)
    {
        if (now < LockedUntil) return this;
        return Level switch
        {
            Level.Suggest when Observed >= AskFirstAfterObserved => this with { Level = Level.AskFirst },
            Level.AskFirst when Mean >= AlwaysAtMean && Responses >= AlwaysAfterResponses => this with { Level = Level.Always },
            _ => this,
        };
    }
}

/// <summary>A task this one waits for: it must have been done within <see cref="WithinS"/> seconds.</summary>
public sealed record Need(string RuleId, int WithinS);

/// <summary>
/// A task whose trigger is something that happens on this PC (it locks, unlocks, goes idle, is
/// used again, or the microphone or camera turns on). The PC watches for these; the phone runs
/// every other task. The action may be on this PC or on another of the user's devices.
/// </summary>
public sealed record PcRule(
    string Id,
    string Action,
    string Event,
    int? Bucket,
    string? PlaceId,
    bool? CalendarBusy,
    string? TargetDeviceId,
    JsonObject Params,
    string Level,
    string MaxLevel,
    int Accepted,
    int Rejected,
    int Observed,
    long LockedUntil,
    List<Need> Needs)
{
    public Autonomy Autonomy => new(Levels.Parse(Level), Accepted, Rejected, Observed, LockedUntil);

    /// <summary>The earned level, never above the user's ceiling.</summary>
    public Level EffectiveLevel => (Level)Math.Min((int)Levels.Parse(Level), (int)Levels.Parse(MaxLevel));

    public PcRule With(Autonomy a) => this with
    {
        Level = a.Level.Key(), Accepted = a.Accepted, Rejected = a.Rejected, Observed = a.Observed, LockedUntil = a.LockedUntil,
    };

    /// <summary>Runs here when it names this PC, or names no device and is a PC action.</summary>
    public bool RunsHere(string myDeviceId) =>
        TargetDeviceId == myDeviceId || (TargetDeviceId is null && Action.StartsWith("pc_"));
}

/// <summary>What the PC knows about the present moment when one of its events happens.</summary>
public sealed record PcNow(int Bucket, bool? Busy, string? Place);

public static class PcRules
{
    public static readonly HashSet<string> Events = ["pc_locked", "pc_unlocked", "pc_idle", "pc_active", "meeting_start"];

    /// <summary>The same task is not offered twice within this long (idle and active can flap).</summary>
    public const long CooldownMs = 20 * 60_000L;

    /// <summary>The PC event a recorded event stands for, if any.</summary>
    public static string? EventOf(QueuedEvent e)
    {
        var state = JsonNode.Parse(e.Payload)?["state"]?.GetValue<string>();
        return (e.Category, e.Type, state) switch
        {
            ("pc_power_state", "screen", "locked") => "pc_locked",
            ("pc_power_state", "screen", "unlocked") => "pc_unlocked",
            ("pc_presence", "presence", "idle") => "pc_idle",
            ("pc_presence", "presence", "active") => "pc_active",
            ("pc_av_in_use", "av_in_use", "started") => "meeting_start",
            _ => null,
        };
    }

    /// <summary>2-hour slot of the day, as on the phone and the web: bucket b is 2b:00 to 2b+2:00.</summary>
    public static int BucketOf(DateTimeOffset local) => local.Hour / 2;

    public static bool Holds(PcRule r, string evt, PcNow now) =>
        r.Event == evt &&
        (r.Bucket is null || r.Bucket == now.Bucket) &&
        (r.CalendarBusy is null || (now.Busy is not null && r.CalendarBusy == now.Busy)) &&
        (r.PlaceId is null || r.PlaceId == now.Place);

    /// <summary>Every task this one waits for was done recently enough (rule id to time done).</summary>
    public static bool NeedsMet(PcRule r, IReadOnlyDictionary<string, long> lastDone, long now) =>
        r.Needs.All(n => lastDone.TryGetValue(n.RuleId, out var t) && now - t >= 0 && now - t <= n.WithinS * 1000L);
}
