using System.Text.Json.Nodes;

namespace Synapse.Agent.Core;

/// <summary>One stretch of time in one app, in local time.</summary>
public sealed record AppSpan(string App, DateTime Start, DateTime End)
{
    public double Minutes => (End - Start).TotalMinutes;
}

/// <summary>
/// The numbers on the dashboard, worked out on the PC from its own app-use sessions (category
/// pc_active_window; nothing else is read). Pure, so it is tested without a database.
/// </summary>
public sealed class ActivityStats
{
    public double TodayMinutes { get; init; }
    public double YesterdayMinutes { get; init; }
    public double[] Hours { get; init; } = new double[24];          // minutes active in each hour today
    public double[] Week { get; init; } = new double[7];            // minutes per day, oldest first, today last
    public List<(string App, double Minutes)> TopApps { get; init; } = [];
    public double LongestFocusMinutes { get; init; }
    public string? LongestFocusApp { get; init; }
    public int AppCount { get; init; }

    /// <summary>Two sessions of the same app this close together count as one stretch of focus.</summary>
    public static readonly TimeSpan FocusGap = TimeSpan.FromMinutes(2);

    /// <summary>Reads app_use events (payload: started, ended, duration_s; times in Unix ms).</summary>
    public static List<AppSpan> Spans(IEnumerable<QueuedEvent> events, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        var list = new List<AppSpan>();
        foreach (var e in events)
        {
            if (e.Type != "app_use" || string.IsNullOrEmpty(e.App)) continue;
            long start = e.Ts, end;
            try
            {
                var p = JsonNode.Parse(e.Payload)?.AsObject();
                start = p?["started"]?.GetValue<long>() ?? e.Ts;
                end = p?["ended"]?.GetValue<long>() ?? start + (p?["duration_s"]?.GetValue<long>() ?? 0) * 1000;
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException or FormatException)
            {
                continue;
            }
            if (end <= start) continue;
            DateTime Local(long ms) => TimeZoneInfo.ConvertTimeFromUtc(DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime, zone);
            list.Add(new AppSpan(e.App!, Local(start), Local(end)));
        }
        return list.OrderBy(s => s.Start).ToList();
    }

    public static ActivityStats From(IReadOnlyList<AppSpan> spans, DateTime now)
    {
        var today = now.Date;
        double Overlap(AppSpan s, DateTime from, DateTime to)
        {
            var a = s.Start > from ? s.Start : from;
            var b = s.End < to ? s.End : to;
            return b > a ? (b - a).TotalMinutes : 0;
        }

        var hours = new double[24];
        for (var h = 0; h < 24; h++)
        {
            var from = today.AddHours(h);
            hours[h] = spans.Sum(s => Overlap(s, from, from.AddHours(1)));
        }
        var week = new double[7];
        for (var d = 0; d < 7; d++)
        {
            var from = today.AddDays(d - 6);
            week[d] = spans.Sum(s => Overlap(s, from, from.AddDays(1)));
        }

        var todays = spans.Select(s => s with
        {
            Start = s.Start < today ? today : s.Start,
            End = s.End > today.AddDays(1) ? today.AddDays(1) : s.End,
        }).Where(s => s.End > s.Start).ToList();

        var top = todays.GroupBy(s => s.App)
            .Select(g => (App: g.Key, Minutes: g.Sum(s => s.Minutes)))
            .OrderByDescending(x => x.Minutes)
            .ToList();

        // Longest focus: back-to-back sessions of one app with gaps under FocusGap, joined.
        double best = 0;
        string? bestApp = null;
        AppSpan? run = null;
        foreach (var s in todays)
        {
            if (run is not null && s.App == run.App && s.Start - run.End <= FocusGap)
                run = run with { End = s.End > run.End ? s.End : run.End };
            else
                run = s;
            if (run.Minutes > best) { best = run.Minutes; bestApp = run.App; }
        }

        return new ActivityStats
        {
            TodayMinutes = week[6],
            YesterdayMinutes = week[5],
            Hours = hours,
            Week = week,
            TopApps = top,
            LongestFocusMinutes = best,
            LongestFocusApp = bestApp,
            AppCount = top.Count,
        };
    }

    /// <summary>"0m", "45m", "3h 05m".</summary>
    public static string Duration(double minutes)
    {
        var m = (int)Math.Round(minutes);
        return m < 60 ? $"{m}m" : $"{m / 60}h {m % 60:00}m";
    }

    /// <summary>Change against yesterday, as a whole percentage; null when there is nothing to compare.</summary>
    public static int? Change(double today, double yesterday) =>
        yesterday < 1 ? null : (int)Math.Round((today - yesterday) / yesterday * 100);

    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Chrome", ["msedge"] = "Edge", ["firefox"] = "Firefox", ["brave"] = "Brave", ["opera"] = "Opera",
        ["code"] = "VS Code", ["devenv"] = "Visual Studio", ["idea64"] = "IntelliJ IDEA", ["studio64"] = "Android Studio",
        ["winword"] = "Word", ["excel"] = "Excel", ["powerpnt"] = "PowerPoint", ["onenote"] = "OneNote", ["outlook"] = "Outlook",
        ["olk"] = "Outlook", ["ms-teams"] = "Teams", ["teams"] = "Teams", ["explorer"] = "File Explorer",
        ["windowsterminal"] = "Terminal", ["cmd"] = "Command Prompt", ["powershell"] = "PowerShell", ["pwsh"] = "PowerShell",
        ["spotify"] = "Spotify", ["discord"] = "Discord", ["slack"] = "Slack", ["zoom"] = "Zoom", ["notion"] = "Notion",
        ["obsidian"] = "Obsidian", ["acrobat"] = "Acrobat", ["acrord32"] = "Acrobat Reader", ["notepad"] = "Notepad",
        ["whatsapp"] = "WhatsApp", ["telegram"] = "Telegram", ["vlc"] = "VLC", ["claude"] = "Claude",
    };

    /// <summary>A readable name for a process ("WINWORD.EXE" becomes "Word").</summary>
    public static string AppName(string process)
    {
        var p = process.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? process[..^4] : process;
        if (Names.TryGetValue(p, out var n)) return n;
        return p.Length == 0 ? process : char.ToUpperInvariant(p[0]) + p[1..];
    }
}
