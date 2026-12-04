using System.Text.RegularExpressions;
using Synapse.Agent.Ui;

namespace Synapse.Agent.Companion;

public sealed record CompanionLink(string Text, string Url);

/// <summary>What the companion shows: what the user is doing, what is coming up, next steps, places to look, and (online model only) a plan to run.</summary>
public sealed record CompanionReply(string Doing, string Heads, List<string> Steps, List<CompanionLink> Links, List<PlanStep> Plan, bool Online);

/// <summary>
/// The companion's own reading of a window, with no model: the app and what is open in it from
/// the title, a few keys that help in that app, the next thing on the day's plan, and searches for
/// the topic. Nothing here is guessed beyond the title and the plan; the online model, when it is
/// set up, adds the deeper help on top.
/// </summary>
internal static class Insight
{
    private sealed record Known(string Name, string Verb, string[] Tips);

    private static readonly Dictionary<string, Known> Apps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = new("Chrome", "Reading", ["Ctrl+L goes to the address bar", "Ctrl+F finds on the page", "Ctrl+Shift+T brings back a closed tab"]),
        ["msedge"] = new("Edge", "Reading", ["Ctrl+L goes to the address bar", "Ctrl+F finds on the page", "Ctrl+Shift+T brings back a closed tab"]),
        ["firefox"] = new("Firefox", "Reading", ["Ctrl+L goes to the address bar", "Ctrl+F finds on the page", "Ctrl+Shift+T brings back a closed tab"]),
        ["brave"] = new("Brave", "Reading", ["Ctrl+L goes to the address bar", "Ctrl+F finds on the page", "Ctrl+Shift+T brings back a closed tab"]),
        ["code"] = new("VS Code", "Editing", ["Ctrl+P opens a file by name", "Ctrl+Shift+P runs any command", "F12 goes to a definition", "Ctrl+` opens the terminal"]),
        ["devenv"] = new("Visual Studio", "Editing", ["Ctrl+, searches everything", "F12 goes to a definition", "Ctrl+. offers fixes"]),
        ["idea64"] = new("IntelliJ", "Editing", ["Shift twice searches everything", "Alt+Enter offers fixes"]),
        ["pycharm64"] = new("PyCharm", "Editing", ["Shift twice searches everything", "Alt+Enter offers fixes"]),
        ["studio64"] = new("Android Studio", "Editing", ["Shift twice searches everything", "Alt+Enter offers fixes", "Ctrl+F9 builds"]),
        ["winword"] = new("Word", "Writing", ["Ctrl+K adds a link", "F7 checks spelling", "Ctrl+Alt+M adds a comment", "Ctrl+Enter starts a new page"]),
        ["excel"] = new("Excel", "Working in", ["F2 edits a cell", "Ctrl+T makes a table", "Alt+= adds up a column", "Ctrl+Shift+L adds filters"]),
        ["powerpnt"] = new("PowerPoint", "Building", ["F5 starts the show", "Ctrl+D copies the slide", "Ctrl+Shift+> grows the text"]),
        ["onenote"] = new("OneNote", "Taking notes in", ["Ctrl+Alt+N adds a page", "Ctrl+Shift+T adds a to-do"]),
        ["notepad"] = new("Notepad", "Writing in", ["Ctrl+H replaces text", "F5 adds the time"]),
        ["notion"] = new("Notion", "Writing in", ["Ctrl+P finds a page", "/ opens the block menu"]),
        ["obsidian"] = new("Obsidian", "Writing in", ["Ctrl+O opens a note", "Ctrl+P runs a command"]),
        ["explorer"] = new("File Explorer", "Looking through", ["Ctrl+Shift+N makes a folder", "F2 renames", "Alt+Up goes up a folder", "Ctrl+E searches"]),
        ["windowsterminal"] = new("Terminal", "Working in", ["Ctrl+Shift+T opens a tab", "Ctrl+Shift+F searches the output"]),
        ["powershell"] = new("PowerShell", "Working in", ["Up arrow brings back the last command", "Ctrl+R searches the history"]),
        ["cmd"] = new("Command Prompt", "Working in", ["Up arrow brings back the last command", "F7 shows the history"]),
        ["teams"] = new("Teams", "In", ["Ctrl+Shift+M mutes", "Ctrl+Shift+O turns the camera on or off"]),
        ["ms-teams"] = new("Teams", "In", ["Ctrl+Shift+M mutes", "Ctrl+Shift+O turns the camera on or off"]),
        ["zoom"] = new("Zoom", "In", ["Alt+A mutes", "Alt+V turns the camera on or off"]),
        ["outlook"] = new("Outlook", "In", ["Ctrl+R replies", "Ctrl+Shift+M writes a message", "Ctrl+2 opens the calendar"]),
        ["olk"] = new("Outlook", "In", ["Ctrl+R replies", "Ctrl+N writes a message"]),
        ["acrord32"] = new("Acrobat", "Reading", ["Ctrl+F finds in the document", "Ctrl+Shift+H highlights"]),
        ["sumatrapdf"] = new("SumatraPDF", "Reading", ["Ctrl+F finds in the document", "Ctrl+G goes to a page"]),
        ["spotify"] = new("Spotify", "Listening in", ["Space plays or pauses", "Ctrl+Shift+Up raises the volume"]),
        ["whatsapp"] = new("WhatsApp", "Chatting in", ["Ctrl+F searches chats"]),
        ["discord"] = new("Discord", "In", ["Ctrl+K jumps to a chat"]),
        ["slack"] = new("Slack", "In", ["Ctrl+K jumps to a chat"]),
        ["calculatorapp"] = new("Calculator", "Using", ["Alt+1 standard, Alt+2 scientific"]),
        ["calc"] = new("Calculator", "Using", ["Alt+1 standard, Alt+2 scientific"]),
    };

    private static readonly Regex Tail = new(
        @"\s+[-–—|]\s+(Google Chrome|Microsoft Edge|Mozilla Firefox|Brave|Visual Studio Code|Microsoft Word|Word|Excel|Microsoft Excel|PowerPoint|Microsoft PowerPoint|Notepad|OneNote|Opera|Vivaldi)\s*$",
        RegexOptions.IgnoreCase);

    /// <summary>The topic of the window: its title without the app's name and any unread count.</summary>
    public static string Topic(string app, string title)
    {
        var t = Tail.Replace(title ?? "", "").Trim();
        t = Regex.Replace(t, @"^\(\d+\)\s*", "");
        t = Regex.Replace(t, @"\s+[-–—]\s+(Personal|Work|Profile \d+).*$", "", RegexOptions.IgnoreCase);
        if (app.Equals("code", StringComparison.OrdinalIgnoreCase))
        {
            var parts = t.Split(" - ", StringSplitOptions.RemoveEmptyEntries);
            return parts.Length > 0 ? parts[0].Trim('●', ' ', '•') : t;
        }
        return t.Length > 120 ? t[..120] : t;
    }

    public static string AppName(string app) => Apps.TryGetValue(app, out var k) ? k.Name : Pretty(app);

    private static string Pretty(string app)
    {
        var s = Regex.Replace(app, @"[_\-]+", " ");
        s = Regex.Replace(s, @"(?<=[a-z])(?=[A-Z])", " ");
        return s.Length == 0 ? app : char.ToUpperInvariant(s[0]) + s[1..];
    }

    /// <summary>What the plan says is next or on now, as a short heads-up; empty when there is nothing close.</summary>
    public static string Heads(IReadOnlyList<DayItem> day, DateTime now)
    {
        var current = day.FirstOrDefault(i => i.Start <= now && now < i.End && i.State != "skipped");
        if (current is not null)
            return $"{current.Label} is on until {current.End:HH:mm}";
        var next = day.Where(i => i.Start > now && i.State != "skipped").OrderBy(i => i.Start).FirstOrDefault();
        if (next is null) return "";
        var mins = (int)Math.Ceiling((next.Start - now).TotalMinutes);
        if (mins > 90) return $"Next: {next.Label} at {next.Start:HH:mm}";
        return mins <= 1 ? $"{next.Label} starts now" : $"{next.Label} in {Spoken(mins)}";
    }

    /// <summary>True when something on the plan has just started or starts within ten minutes: the companion shows itself.</summary>
    public static bool Soon(IReadOnlyList<DayItem> day, DateTime now)
    {
        if (day.Any(i => i.State != "skipped" && i.Start <= now && now < i.Start.AddMinutes(5))) return true;
        var next = day.Where(i => i.Start > now && i.State != "skipped").OrderBy(i => i.Start).FirstOrDefault();
        return next is not null && (next.Start - now).TotalMinutes <= 10;
    }

    public static string Spoken(int mins) => mins < 60 ? $"{mins} min" : mins % 60 == 0 ? $"{mins / 60} h" : $"{mins / 60} h {mins % 60} min";

    /// <summary>A reading of the window with no model.</summary>
    public static CompanionReply Read(WindowText w, IReadOnlyList<DayItem> day)
    {
        var known = Apps.TryGetValue(w.App, out var k) ? k : null;
        var name = known?.Name ?? Pretty(w.App);
        var topic = Topic(w.App, w.Title);
        var doing = topic.Length == 0 || topic.Equals(name, StringComparison.OrdinalIgnoreCase)
            ? $"In {name}"
            : $"{known?.Verb ?? "Working in"} {Quote(topic, w.App)}";
        var steps = (known?.Tips ?? []).Take(3).ToList();
        var links = new List<CompanionLink>();
        if (topic.Length > 0 && !topic.Equals(name, StringComparison.OrdinalIgnoreCase))
            links.Add(Search(topic));
        links.Add(Search($"{name} tips"));
        return new CompanionReply(doing, Heads(day, DateTime.Now), steps, links, [], false);
    }

    private static string Quote(string topic, string app) =>
        app.Equals("code", StringComparison.OrdinalIgnoreCase) || app.Equals("winword", StringComparison.OrdinalIgnoreCase)
            || app.Equals("excel", StringComparison.OrdinalIgnoreCase) || app.Equals("powerpnt", StringComparison.OrdinalIgnoreCase)
            ? topic : $"“{topic}”";

    public static CompanionLink Search(string q) =>
        new($"Search “{(q.Length > 48 ? q[..48] + "…" : q)}”", "https://www.bing.com/search?q=" + Uri.EscapeDataString(q));

    /// <summary>
    /// A question about the user's own day (what is next, today, the tasks, the brief) is answered
    /// from their data, with no model. Null when the question is about something else.
    /// </summary>
    public static CompanionReply? Intent(string q, IReadOnlyList<DayItem> day, IReadOnlyList<TaskItem> tasks, string brief)
    {
        var s = q.ToLowerInvariant().Trim();
        var now = DateTime.Now;
        string Time(DayItem i) => $"{i.Start:HH:mm}  {i.Label}";
        // Only short, plain questions about the schedule are answered here. Anything about what is
        // on the screen, or that is longer or open-ended, goes to the model (or to searches).
        if (s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 8 ||
            Regex.IsMatch(s, @"\b(screen|window|tab|file|code|page|this|here|error|how|why|should|explain|help)\b"))
            return null;
        if (Regex.IsMatch(s, @"^(next|now)\??$|\bwhat'?s next\b|\bwhat is next\b|\bwhat'?s on\b|\bwhat is on (now|next|today)\b|\bwhat do i have\b|\bnext (class|lecture|thing|up)\b|\bwhen is my next\b|\bam i late\b|\bwhat now\b"))
        {
            var heads = Heads(day, now);
            var rest = day.Where(i => i.End > now && i.State != "skipped").Take(5).Select(Time).ToList();
            return new CompanionReply(heads.Length > 0 ? heads : "Nothing left today", "", rest, [], [], false);
        }
        if (Regex.IsMatch(s, @"\b(today|my plan|my schedule|my day|my classes|my calendar)\b|^(plan|schedule)\??$|\bshow (my )?(plan|schedule|day)\b"))
        {
            var all = day.Where(i => i.State != "skipped").Take(8).Select(Time).ToList();
            return new CompanionReply(all.Count == 0 ? "Nothing planned today" : "Today", "", all, [], [], false);
        }
        if (Regex.IsMatch(s, @"\bmy tasks?\b|^tasks?\??$|\bshow (my )?tasks\b|\bautomations?\b"))
        {
            var list = tasks.Take(6).Select(t => $"{t.Label} · {DashboardData.LevelLabel(t.Level).ToLowerInvariant()}").ToList();
            return new CompanionReply(list.Count == 0 ? "No tasks yet" : $"{tasks.Count} task{(tasks.Count == 1 ? "" : "s")}", "", list, [], [], false);
        }
        if (Regex.IsMatch(s, @"\b(my |morning |evening )?brief\b"))
            return new CompanionReply("Brief", "", brief.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(6).ToList(), [], [], false);
        return null;
    }

    /// <summary>A question the model can't be asked: searches for it, and for it in the window's topic.</summary>
    public static CompanionReply Searches(string q, WindowText? w, IReadOnlyList<DayItem> day)
    {
        var now = DateTime.Now;
        var links = new List<CompanionLink> { Search(q) };
        if (w is not null)
        {
            var topic = Topic(w.App, w.Title);
            if (topic.Length > 0) links.Add(Search($"{q} {AppName(w.App)}"));
        }
        return new CompanionReply($"“{(q.Length > 90 ? q[..90] + "…" : q)}”", Heads(day, now), [], links, [], false);
    }
}
