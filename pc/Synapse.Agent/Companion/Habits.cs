using System.Text.Json.Nodes;
using Synapse.Agent.Core;
using Synapse.Agent.Engine;

namespace Synapse.Agent.Companion;

/// <summary>What the user has just been doing, what they usually do at this time of the week, and what usually follows the app they are in.</summary>
public sealed record HabitView(string Recent, IReadOnlyList<string> UsualNow, IReadOnlyList<string> After)
{
    public static readonly HabitView Empty = new("", [], []);
    public bool IsEmpty => Recent.Length == 0 && UsualNow.Count == 0 && After.Count == 0;
}

/// <summary>
/// The companion's memory of the user's routine, worked out on this PC from the app use already
/// kept locally (the last 8 weeks, only while "Active app and window" is on). Nothing is invented:
/// every habit comes with how often it was seen ("4 of 5 Thursdays"), so a reply can say "you
/// usually" only when the data does. The server gets this short text, never the raw history.
/// </summary>
public static class Habits
{
    public const int Weeks = 8;
    public const int RecentMinutes = 90;
    public const int MinDays = 2;           // a slot habit needs two separate days
    public const int MinFollows = 2;        // a follow-on needs two separate times
    public static readonly TimeSpan FollowGap = TimeSpan.FromMinutes(10);
    private const long MinStretchMs = 60_000;

    /// <summary>The app stretches kept locally, minus this agent and the apps the companion never touches.</summary>
    public static List<AppStretch> Load(LocalDb db, DateTimeOffset now)
    {
        var events = db.Since(PcCategory.ActiveWindow.Key(), now.AddDays(-7 * Weeks).ToUnixTimeMilliseconds());
        var list = new List<AppStretch>();
        foreach (var e in events)
        {
            if (e.Type != "app_use" || e.App is null || WindowReader.NeverProcesses.Contains(e.App)) continue;
            try
            {
                var p = JsonNode.Parse(e.Payload);
                var end = p?["ended"]?.GetValue<long>();
                if (end is not null) list.Add(new AppStretch(e.App, p?["started"]?.GetValue<long>() ?? e.Ts, end.Value));
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
        }
        return list;
    }

    public static HabitView Compute(IEnumerable<AppStretch> all, DateTimeOffset now, string? currentApp, TimeZoneInfo zone)
    {
        var stretches = all.Where(s => s.End - s.Start >= MinStretchMs).OrderBy(s => s.Start).ToList();
        if (stretches.Count == 0) return HabitView.Empty;
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var today = DateOnly.FromDateTime(local.DateTime);

        return new HabitView(Recent(stretches, now), UsualNow(stretches, local, today, zone), After(stretches, currentApp));
    }

    private static string Recent(List<AppStretch> stretches, DateTimeOffset now)
    {
        var from = now.AddMinutes(-RecentMinutes).ToUnixTimeMilliseconds();
        var to = now.ToUnixTimeMilliseconds();
        var parts = new List<(string App, double Min)>();
        foreach (var s in stretches)
        {
            var a = Math.Max(s.Start, from);
            var b = Math.Min(s.End, to);
            if (b - a < MinStretchMs) continue;
            var min = (b - a) / 60000.0;
            var i = parts.FindIndex(p => p.App == s.App);
            if (i >= 0) parts[i] = (s.App, parts[i].Min + min); else parts.Add((s.App, min));
        }
        return string.Join(", ", parts.OrderByDescending(p => p.Min).Take(4).Select(p => $"{Insight.AppName(p.App)} {Math.Max(1, (int)Math.Round(p.Min))} min"));
    }

    private static List<string> UsualNow(List<AppStretch> stretches, DateTimeOffset local, DateOnly today, TimeZoneInfo zone)
    {
        var weekday = local.DayOfWeek;
        var hours = new[] { local.Hour, (local.Hour + 1) % 24 };
        var observed = new HashSet<DateOnly>();
        var hits = new Dictionary<string, (HashSet<DateOnly> Days, List<long> Lengths)>();
        foreach (var s in stretches)
        {
            var t = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(s.Start), zone);
            var day = DateOnly.FromDateTime(t.DateTime);
            if (day == today || t.DayOfWeek != weekday) continue;
            observed.Add(day);
            var end = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(s.End), zone);
            // the hours of this stretch that fall in the window of interest
            for (var h = t; h < end; h = new DateTimeOffset(h.Year, h.Month, h.Day, h.Hour, 0, 0, h.Offset).AddHours(1))
                if (hours.Contains(h.Hour))
                {
                    if (!hits.TryGetValue(s.App, out var v)) hits[s.App] = v = ([], []);
                    v.Days.Add(day);
                    v.Lengths.Add(s.End - s.Start);
                    break;
                }
        }
        var name = weekday.ToString() + "s";
        return hits
            .Where(h => h.Value.Days.Count >= MinDays)
            .OrderByDescending(h => h.Value.Days.Count)
            .Take(3)
            .Select(h =>
            {
                var mins = h.Value.Lengths.Order().ToList()[h.Value.Lengths.Count / 2] / 60000;
                return $"{Insight.AppName(h.Key)}, {h.Value.Days.Count} of {observed.Count} {name} around {local.Hour:00}:00, about {Math.Max(1, mins)} min";
            })
            .ToList();
    }

    private static List<string> After(List<AppStretch> stretches, string? currentApp)
    {
        if (string.IsNullOrEmpty(currentApp)) return [];
        var next = new Dictionary<string, int>();
        var total = 0;
        for (var i = 0; i + 1 < stretches.Count; i++)
        {
            var a = stretches[i];
            var b = stretches[i + 1];
            if (!string.Equals(a.App, currentApp, StringComparison.OrdinalIgnoreCase) || string.Equals(b.App, a.App, StringComparison.OrdinalIgnoreCase)) continue;
            if (b.Start - a.End > FollowGap.TotalMilliseconds) continue;
            next[b.App] = next.GetValueOrDefault(b.App) + 1;
            total++;
        }
        return next.Where(n => n.Value >= MinFollows)
            .OrderByDescending(n => n.Value).Take(2)
            .Select(n => $"After {Insight.AppName(currentApp)} you go to {Insight.AppName(n.Key)} ({n.Value} of {total} times)")
            .ToList();
    }

    /// <summary>The short text sent with a question, empty when there is nothing to say.</summary>
    public static string Prompt(HabitView v)
    {
        var lines = new List<string>();
        if (v.Recent.Length > 0) lines.Add($"Last {RecentMinutes} min: {v.Recent}");
        lines.AddRange(v.UsualNow.Select(u => $"Usually at this time: {u}"));
        lines.AddRange(v.After);
        var text = string.Join("\n", lines);
        return text.Length > 800 ? text[..800] : text;
    }

    /// <summary>Plain lines for the card when there is no model: only what the data supports.</summary>
    public static List<string> Lines(HabitView v)
    {
        var lines = new List<string>();
        lines.AddRange(v.After.Take(1).Select(a => a.Replace("you go to", "you usually go to")));
        lines.AddRange(v.UsualNow.Take(1).Select(u => "At this time you usually have " + u));
        return lines;
    }
}
