using System.Text.Json.Nodes;
using Synapse.Agent.Core;
using Synapse.Agent.Net;

namespace Synapse.Agent.Engine;

/// <summary>A learned PC routine: on <see cref="Weekday"/>, during <see cref="Hour"/>, the app is usually used.</summary>
public sealed record PcRoutine(string Activity, int Weekday, int Hour, double Support, double Confidence, int Count,
    int MedianMinute, int MedianDurationMin);

/// <summary>One stretch of use of an app (pc_active_window, type app_use).</summary>
public sealed record AppStretch(string App, long Start, long End);

/// <summary>
/// The phone's periodic routine miner, ported to the PC's app use (FYP definition, "Routine
/// mining"), over weekday x hour (the PC has no place). Each observed day is a transaction for its
/// weekday, weighted by recency (a day's weight halves every 28 days). For app A in slot
/// (weekday w, hour h): count = days with A in that hour; support = weighted days with A /
/// weighted observed days of weekday w. A slot is a routine when count &gt;= 3 and support &gt;= 0.67.
/// Without a place, the context of every slot is the whole weekday, so confidence equals support.
/// Stretches shorter than a minute are ignored.
/// </summary>
public static class PcMiner
{
    public const int MinCount = 3;
    public const double MinSupport = 0.67;
    public const double HalfLifeDays = 28.0;
    public const long MinStretchMs = 60_000;

    public static double Weight(DateOnly day, DateOnly today) =>
        Math.Pow(0.5, Math.Max(0, today.DayNumber - day.DayNumber) / HalfLifeDays);

    public static int IsoWeekday(DayOfWeek d) => ((int)d + 6) % 7 + 1;

    public static List<PcRoutine> Mine(IEnumerable<AppStretch> stretches, ISet<DateOnly> observedDays, DateOnly today, TimeZoneInfo zone)
    {
        var observedW = new Dictionary<int, double>();
        foreach (var d in observedDays) observedW[IsoWeekday(d.DayOfWeek)] = observedW.GetValueOrDefault(IsoWeekday(d.DayOfWeek)) + Weight(d, today);

        // First minute of each app in each (day, hour), once per day, with that stretch's length.
        var first = new Dictionary<(string App, DateOnly Day, int Hour), (int Minute, long Length)>();
        foreach (var s in stretches)
        {
            if (s.End - s.Start < MinStretchMs) continue;
            var t = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(s.Start), zone);
            var end = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(s.End), zone);
            var firstHour = true;
            while (t < end)
            {
                var day = DateOnly.FromDateTime(t.DateTime);
                var key = (s.App, day, t.Hour);
                var minute = firstHour ? t.Minute : 0;
                if (observedDays.Contains(day) && (!first.TryGetValue(key, out var have) || minute < have.Minute))
                    first[key] = (minute, s.End - s.Start);
                firstHour = false;
                t = new DateTimeOffset(t.Year, t.Month, t.Day, t.Hour, 0, 0, t.Offset).AddHours(1);
            }
        }

        var hits = first.GroupBy(kv => (kv.Key.App, Weekday: IsoWeekday(kv.Key.Day.DayOfWeek), kv.Key.Hour));
        var routines = new List<PcRoutine>();
        foreach (var g in hits)
        {
            var count = g.Count();
            if (!observedW.TryGetValue(g.Key.Weekday, out var total) || total <= 0) continue;
            var support = Math.Min(1.0, g.Sum(kv => Weight(kv.Key.Day, today)) / total);
            if (count < MinCount || support < MinSupport) continue;
            var minutes = g.Select(kv => kv.Value.Minute).Order().ToList();
            var lengths = g.Select(kv => kv.Value.Length).Order().ToList();
            routines.Add(new PcRoutine("pc_app:" + g.Key.App, g.Key.Weekday, g.Key.Hour, support, support, count,
                minutes[minutes.Count / 2], (int)Math.Max(1, lengths[lengths.Count / 2] / 60_000)));
        }
        return routines.OrderBy(r => r.Weekday).ThenBy(r => r.Hour).ThenBy(r => r.Activity).ToList();
    }
}

/// <summary>
/// Once a day, mines the app use kept on this PC (the last 8 weeks, only while "Active app and
/// window" is on) and writes the routines to the server with ids stable across re-learning, so
/// the user's verdict on a routine survives. Routines that stop passing are marked inactive.
/// </summary>
public sealed class PcLearner(AgentGraph g)
{
    private const string LearnedOn = "pc_learned_on";
    private const string Known = "pc_routine_ids";

    public async Task RunIfDue()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (g.Db.Get(LearnedOn) == today.ToString("O")) return;
        if (!g.Consent.IsEnabled(PcCategory.ActiveWindow)) return;
        var s = await g.Sync.FreshSession();
        if (s is null) return;

        var events = g.Db.Since(PcCategory.ActiveWindow.Key(), DateTimeOffset.UtcNow.AddDays(-56).ToUnixTimeMilliseconds());
        var stretches = new List<AppStretch>();
        var observed = new HashSet<DateOnly>();
        foreach (var e in events)
        {
            observed.Add(DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(e.Ts).LocalDateTime));
            if (e.Type != "app_use" || e.App is null) continue;
            var p = JsonNode.Parse(e.Payload);
            var start = p?["started"]?.GetValue<long>() ?? e.Ts;
            var end = p?["ended"]?.GetValue<long>();
            if (end is not null) stretches.Add(new AppStretch(e.App, start, end.Value));
        }
        observed.Remove(today);   // today is not over
        var routines = PcMiner.Mine(stretches, observed, today, TimeZoneInfo.Local);
        await Upload(s, routines);
        g.Db.Put(LearnedOn, today.ToString("O"));
    }

    private async Task Upload(Session s, List<PcRoutine> routines)
    {
        var now = DateTimeOffset.UtcNow.ToString("o");
        var ids = new HashSet<string>();
        var rows = new JsonArray();
        foreach (var r in routines)
        {
            var id = Recorder.StableId($"{s.UserId}|pc_routine|{r.Activity}|{r.Weekday}|{r.Hour}");
            ids.Add(id);
            rows.Add(new JsonObject
            {
                ["id"] = id, ["user_id"] = s.UserId, ["activity"] = r.Activity, ["weekday"] = r.Weekday, ["hour"] = r.Hour,
                ["support"] = r.Support, ["confidence"] = r.Confidence, ["count"] = r.Count,
                ["median_minute"] = r.MedianMinute, ["median_duration_min"] = r.MedianDurationMin,
                ["active"] = true, ["updated_at"] = now,
            });
        }
        if (rows.Count > 0) await g.Api.Upsert(s, "routines", "id", rows, ignoreDuplicates: false);

        var before = (g.Db.Get(Known) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var gone = before.Where(id => !ids.Contains(id)).ToList();
        if (gone.Count > 0)
            await g.Api.Patch(s, "routines", $"id=in.({string.Join(",", gone)})", new JsonObject { ["active"] = false, ["updated_at"] = now });
        g.Db.Put(Known, string.Join(",", ids));
    }
}
