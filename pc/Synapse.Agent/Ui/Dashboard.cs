using System.Drawing.Drawing2D;
using System.Text.Json.Nodes;
using Synapse.Agent.Core;
using Synapse.Agent.Net;

namespace Synapse.Agent.Ui;

/// <summary>One block of the day: from the plan, the timetable or a linked calendar.</summary>
internal sealed record DayItem(DateTime Start, DateTime End, string Label, string Source, string State = "");

/// <summary>One task: what it does, when, how far it acts alone now and at most, and the user's verdict.</summary>
internal sealed record TaskItem(string Id, string Action, string Label, string When, string Level, string MaxLevel,
    string Origin, string Verdict);

/// <summary>The day's briefs, as made by the server or (when none is made yet) built here from the same facts.</summary>
internal sealed record BriefText(string Morning, string Evening, bool Local);

/// <summary>What the dashboard reads from the server: the user's name and today's blocks.</summary>
internal static class DashboardData
{
    public static async Task<(string? First, string? Last)> Name(AgentGraph g)
    {
        var s = await g.Sync.FreshSession();
        if (s is null) return (null, null);
        var rows = await g.Api.Select(s, "profiles", "select=first_name,last_name&limit=1");
        var o = rows.OfType<JsonObject>().FirstOrDefault();
        return ((string?)o?["first_name"], (string?)o?["last_name"]);
    }

    /// <summary>Today's plan (the replanned day when there is one), classes and calendar events, in order.</summary>
    public static async Task<List<DayItem>> Today(AgentGraph g)
    {
        var s = await g.Sync.FreshSession();
        if (s is null) return [];
        var today = DateTime.Today;
        var weekday = ((int)today.DayOfWeek + 6) % 7 + 1;
        var from = Uri.EscapeDataString(new DateTimeOffset(today).ToString("o"));
        var to = Uri.EscapeDataString(new DateTimeOffset(today.AddDays(1)).ToString("o"));
        var plans = g.Api.Select(s, "plans", $"select=items,replanned_items&plan_date=eq.{today:yyyy-MM-dd}&limit=1");
        var classes = g.Api.Select(s, "timetable_entries", $"select=title,location,start_time,end_time&weekday=eq.{weekday}&active=is.true&order=start_time");
        var calendar = g.Api.Select(s, "calendar_events", $"select=title,starts_at,ends_at&starts_at=gte.{from}&starts_at=lt.{to}&order=starts_at");
        await Task.WhenAll(plans, classes, calendar);

        var list = new List<DayItem>();
        static DateTime? Time(JsonNode? n) => n is JsonValue v && DateTimeOffset.TryParse(v.ToString(), out var t) ? t.LocalDateTime : null;
        var plan = plans.Result.OfType<JsonObject>().FirstOrDefault();
        var items = plan?["replanned_items"] is JsonArray r && r.Count > 0 ? r : plan?["items"] as JsonArray;
        foreach (var it in items?.OfType<JsonObject>() ?? [])
            if (Time(it["start"]) is { } a && Time(it["end"]) is { } b)
                list.Add(new DayItem(a, b, (string?)it["label"] ?? "", (string?)it["source"] == "routine" ? "Usual" : "Plan", (string?)it["state"] ?? ""));
        foreach (var c in classes.Result.OfType<JsonObject>())
            if (TimeSpan.TryParse((string?)c["start_time"], out var a) && TimeSpan.TryParse((string?)c["end_time"], out var b))
            {
                var label = (string?)c["title"] ?? "";
                if (list.Any(x => x.Start == today + a && x.Label == label)) continue;
                var where = (string?)c["location"];
                list.Add(new DayItem(today + a, today + b, string.IsNullOrEmpty(where) ? label : $"{label} · {where}", "Class"));
            }
        foreach (var e in calendar.Result.OfType<JsonObject>())
            if (Time(e["starts_at"]) is { } a && Time(e["ends_at"]) is { } b && !list.Any(x => x.Start == a))
                list.Add(new DayItem(a, b, (string?)e["title"] ?? "Busy", "Calendar"));
        return list.OrderBy(x => x.Start).ToList();
    }

    private static readonly string[] Levels = ["suggest", "ask_first", "always"];

    public static string LevelLabel(string level) => level switch { "suggest" => "Suggest", "ask_first" => "Ask first", "always" => "Always", _ => level };

    private static string ActionLabel(string a) => a switch
    {
        "dnd_on" => "Do not disturb on", "dnd_off" => "Do not disturb off",
        "ringer_silent" => "Silent", "ringer_vibrate" => "Vibrate", "ringer_normal" => "Ringer on",
        "pc_mute" => "Mute the PC", "pc_unmute" => "Unmute the PC", "pc_volume" => "Set the PC volume",
        "pc_wifi_on" => "Wi-Fi on", "pc_wifi_off" => "Wi-Fi off", "pc_bluetooth_on" => "Bluetooth on", "pc_bluetooth_off" => "Bluetooth off",
        "pc_lock" => "Lock the PC", "pc_open_app" => "Open an app", "pc_open_document" => "Open a document", "pc_open_url" => "Open a link",
        "pc_pause_media" => "Pause media", "pc_play_media" => "Play media", "pc_notifications_off" => "Notifications off",
        "pc_notifications_on" => "Notifications on", "brightness" => "Set brightness",
        _ => a.Replace('_', ' ') is { Length: > 0 } t ? char.ToUpperInvariant(t[0]) + t[1..] : a,
    };

    private static string WhenLabel(JsonObject o)
    {
        var parts = new List<string>();
        if (o["condition"] is JsonObject c && (string?)c["event"] is { Length: > 0 } ev)
            parts.Add(ev switch
            {
                "arrive" => "On arrival", "leave" => "On leaving", "pc_locked" => "When the PC locks", "pc_unlocked" => "When the PC unlocks",
                "pc_idle" => "When the PC goes idle", "pc_active" => "When the PC is used again", "headphones_on" => "Headphones connected",
                "headphones_off" => "Headphones disconnected", "charging" => "When charging starts", "class_start" => "When a class starts",
                "class_end" => "When a class ends", "meeting_start" => "When the mic or camera turns on", _ => ev,
            });
        if (o["bucket"] is JsonValue b && b.TryGetValue<int>(out var h)) parts.Add($"Around {h:00}:00");
        if (o["calendar_busy"] is JsonValue cb && cb.TryGetValue<bool>(out var busy)) parts.Add(busy ? "During calendar events" : "Outside calendar events");
        return parts.Count == 0 ? "Anytime" : string.Join(" · ", parts);
    }

    public static async Task<List<TaskItem>> Tasks(AgentGraph g)
    {
        var s = await g.Sync.FreshSession();
        if (s is null) return [];
        var rows = await g.Api.Select(s, "task_rules",
            "select=id,action,level,max_level,source,verdict,condition,bucket,calendar_busy&active=is.true&order=updated_at.desc&limit=60");
        return rows.OfType<JsonObject>().Select(o => new TaskItem(
            (string?)o["id"] ?? "", (string?)o["action"] ?? "", ActionLabel((string?)o["action"] ?? ""), WhenLabel(o),
            (string?)o["level"] ?? "suggest", (string?)o["max_level"] ?? "always",
            (string?)o["source"] switch { "learned" => "Learned", "user" => "Added", _ => "Starter" },
            (string?)o["verdict"] ?? "")).ToList();
    }

    /// <summary>Yes keeps a task; No retires it. The same edit the web makes.</summary>
    public static async Task SetVerdict(AgentGraph g, string id, bool keep)
    {
        var s = await g.Sync.FreshSession();
        if (s is null) return;
        var v = new JsonObject { ["verdict"] = keep ? "confirmed" : "rejected", ["edited_at"] = DateTimeOffset.UtcNow.ToString("o") };
        if (!keep) v["active"] = false;
        await g.Api.Patch(s, "task_rules", $"id=eq.{Uri.EscapeDataString(id)}", v);
    }

    /// <summary>Sets the most a task may do on its own; its level never sits above it.</summary>
    public static async Task SetMax(AgentGraph g, TaskItem t, string max)
    {
        var s = await g.Sync.FreshSession();
        if (s is null) return;
        var level = Array.IndexOf(Levels, t.Level) > Array.IndexOf(Levels, max) ? max : t.Level;
        await g.Api.Patch(s, "task_rules", $"id=eq.{Uri.EscapeDataString(t.Id)}", new JsonObject
        {
            ["max_level"] = max, ["level"] = level, ["edited_at"] = DateTimeOffset.UtcNow.ToString("o"),
        });
    }

    /// <summary>How many things were done today (actions run, kept or accepted).</summary>
    public static async Task<int> DoneToday(AgentGraph g)
    {
        var s = await g.Sync.FreshSession();
        if (s is null) return 0;
        var from = Uri.EscapeDataString(new DateTimeOffset(DateTime.Today).ToString("o"));
        var rows = await g.Api.Select(s, "action_log", $"select=outcome&at=gte.{from}&outcome=in.(executed,manual,accepted)&limit=200");
        return rows.Count;
    }

    /// <summary>Today's briefs. With none made yet, a plain one from the day's own blocks, never invented.</summary>
    public static async Task<BriefText> Brief(AgentGraph g, List<DayItem> day)
    {
        string morning = "", evening = "";
        try
        {
            var s = await g.Sync.FreshSession();
            if (s is not null)
            {
                var rows = await g.Api.Select(s, "briefs", $"select=kind,content&brief_date=eq.{DateTime.Today:yyyy-MM-dd}");
                foreach (var o in rows.OfType<JsonObject>())
                    if ((string?)o["kind"] == "evening") evening = (string?)o["content"] ?? "";
                    else morning = (string?)o["content"] ?? "";
            }
        }
        catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { }
        var local = morning.Length == 0;
        if (local) morning = PlainBrief(day);
        return new BriefText(morning, evening, local);
    }

    /// <summary>The brief without a model, as the server builds it: what is fixed today, in order.</summary>
    public static string PlainBrief(List<DayItem> day)
    {
        var fixedToday = day.Where(i => i.Source is "Class" or "Calendar").Take(4).ToList();
        var rest = day.Where(i => i.End > DateTime.Now && i.Source is not ("Class" or "Calendar") && i.State != "skipped").Take(3).ToList();
        var lines = fixedToday.Concat(rest).OrderBy(i => i.Start).Take(5).Select(i => $"{i.Start:HH:mm}  {i.Label}").ToList();
        return lines.Count == 0 ? "Nothing fixed today." : string.Join("\n", lines);
    }
}

/// <summary>
/// Base for the dashboard's cards: a white rounded card with a soft shadow, an optional title, and
/// an entrance (a value from 0 to 1 that eases out over about half a second) for its contents.
/// </summary>
internal abstract class DashCard : Control
{
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 15 };
    protected float Appear { get; private set; }
    public string Title { get; set; } = "";

    protected DashCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Margin = new Padding(0);
        _tick.Tick += (_, _) =>
        {
            Appear += (1 - Appear) * 0.11f + 0.004f;
            if (Appear >= 1) { Appear = 1; _tick.Stop(); }
            Invalidate();
        };
    }

    /// <summary>Plays the entrance again (when new data arrives).</summary>
    public void Replay() { Appear = 0; _tick.Start(); }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _tick.Start(); }

    protected Rectangle Face => new(SoftCard.Shade, SoftCard.Shade, Width - SoftCard.Shade * 2, Height - SoftCard.Shade * 2);

    protected virtual void PaintFace(Graphics g, Rectangle face)
    {
        using var path = SettingsForm.Round(face, 22);
        using var b = new SolidBrush(Color.White);
        g.FillPath(b, path);
    }

    protected abstract void PaintBody(Graphics g, Rectangle body);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Look.Ground(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var face = Face;
        Look.Shadow(g, face, 22);
        PaintFace(g, face);
        var top = face.Y + 20;
        if (Title.Length > 0)
        {
            TextRenderer.DrawText(g, Title, Look.CardTitle, new Point(face.X + 22, top), SettingsForm.Ink, TextFormatFlags.NoPadding);
            top += 40;
        }
        PaintBody(g, new Rectangle(face.X + 22, top, face.Width - 44, face.Bottom - top - 18));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tick.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// A headline number: label, value, a change chip against yesterday, and a sparkline of the
/// last seven days that draws itself in. The first card is filled with the accent gradient.
/// </summary>
internal sealed class StatCard : DashCard
{
    public enum Tone { Neutral, Good, Bad }
    private string _label = "", _value = "", _chip = "";
    private Tone _tone;
    private double[] _spark = [];
    public bool Filled { get; init; }

    public void Set(string label, string value, string chip, Tone tone, double[] spark)
    {
        _label = label; _value = value; _chip = chip; _tone = tone; _spark = spark;
        Invalidate();
    }

    protected override void PaintFace(Graphics g, Rectangle face)
    {
        if (!Filled) { base.PaintFace(g, face); return; }
        using var path = SettingsForm.Round(face, 22);
        using var b = new LinearGradientBrush(face, Color.FromArgb(0x5B, 0x5F, 0xC7), Color.FromArgb(0x8E, 0x7C, 0xF0), 35f);
        g.FillPath(b, path);
        // A soft light in the corner.
        using var glow = new GraphicsPath();
        glow.AddEllipse(face.Right - face.Width * 0.55f, face.Y - face.Height * 0.6f, face.Width * 0.9f, face.Height * 1.3f);
        using var pg = new PathGradientBrush(glow) { CenterColor = Color.FromArgb(60, 255, 255, 255), SurroundColors = [Color.FromArgb(0, 255, 255, 255)] };
        var clip = g.Clip;
        g.SetClip(path);
        g.FillPath(pg, glow);
        g.Clip = clip;
    }

    protected override void PaintBody(Graphics g, Rectangle r)
    {
        var ink = Filled ? Color.White : SettingsForm.Ink;
        var soft = Filled ? Color.FromArgb(215, 255, 255, 255) : Look.Ink2;
        TextRenderer.DrawText(g, _label, Look.Body, new Point(r.X, r.Y), soft, TextFormatFlags.NoPadding);
        var lift = (int)((1 - Appear) * 8);
        TextRenderer.DrawText(g, _value, Look.Big, new Point(r.X - 2, r.Y + 24 + lift), Tint.Mix(Look.Ground(this), ink, Appear), TextFormatFlags.NoPadding);

        if (_chip.Length > 0)
        {
            var (bg, fg) = Filled ? (Color.FromArgb(50, 255, 255, 255), Color.White)
                : _tone switch
                {
                    Tone.Good => (Color.FromArgb(0xE5, 0xF6, 0xEE), Color.FromArgb(0x23, 0x7A, 0x55)),
                    Tone.Bad => (Color.FromArgb(0xFD, 0xE9, 0xEC), Color.FromArgb(0xB4, 0x3A, 0x48)),
                    _ => (Look.AccentSoft, Look.AccentInk),
                };
            var w = TextRenderer.MeasureText(_chip, Look.Label).Width + 16;
            var chip = new Rectangle(r.X, r.Bottom - 22, w, 22);
            using var cp = SettingsForm.Round(chip, 11);
            using var cb = new SolidBrush(bg);
            g.FillPath(cb, cp);
            TextRenderer.DrawText(g, _chip, Look.Label, chip, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        if (_spark.Length > 1)
        {
            var area = new RectangleF(r.Right - r.Width * 0.42f, r.Y + 26, r.Width * 0.42f, r.Height - 30);
            var max = Math.Max(1, _spark.Max());
            var pts = _spark.Select((v, i) => new PointF(
                area.X + i * area.Width / (_spark.Length - 1),
                area.Bottom - (float)(v / max) * area.Height * 0.9f)).ToArray();
            var line = Filled ? Color.White : Look.Accent;
            var clip = g.Clip;
            g.SetClip(new RectangleF(area.X - 2, area.Y - 4, (area.Width + 4) * Appear, area.Height + 8));
            using (var fill = new GraphicsPath())
            {
                fill.AddLines(pts);
                fill.AddLine(pts[^1], new PointF(area.Right, area.Bottom));
                fill.AddLine(new PointF(area.Right, area.Bottom), new PointF(area.X, area.Bottom));
                fill.CloseFigure();
                using var fb = new LinearGradientBrush(area, Color.FromArgb(Filled ? 70 : 55, line), Color.FromArgb(0, line), 90f);
                g.FillPath(fb, fill);
            }
            using (var pen = new Pen(line, 2f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawCurve(pen, pts, 0.35f);
            using (var dot = new SolidBrush(line)) g.FillEllipse(dot, pts[^1].X - 3.5f, pts[^1].Y - 3.5f, 7, 7);
            g.Clip = clip;
        }
    }
}

/// <summary>
/// Minutes active in each hour today: rounded bars that grow in, the current hour in the accent,
/// a faint grid, and a small readout above the bar under the pointer.
/// </summary>
internal sealed class HourChart : DashCard
{
    private double[] _hours = new double[24];
    private int _hot = -1;
    private Rectangle _plot;

    public HourChart() { Title = "Active time"; }

    public void Set(double[] hours) { _hours = hours; Invalidate(); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hot = -1;
        if (_plot.Contains(e.Location)) hot = Math.Clamp((int)((e.X - _plot.X) / (_plot.Width / 24f)), 0, 23);
        if (hot != _hot) { _hot = hot; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hot = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void PaintBody(Graphics g, Rectangle r)
    {
        var max = Math.Max(60, Math.Ceiling(_hours.Max() / 15) * 15);
        _plot = new Rectangle(r.X + 34, r.Y + 6, r.Width - 34, r.Height - 30);
        using var grid = new Pen(Look.Line) { DashStyle = DashStyle.Dot };
        foreach (var v in new[] { 0, max / 2, max })
        {
            var y = _plot.Bottom - (float)(v / max) * _plot.Height;
            g.DrawLine(grid, _plot.X, y, _plot.Right, y);
            TextRenderer.DrawText(g, $"{v:0}m", Look.Tiny, new Rectangle(r.X, (int)y - 8, 30, 16), SettingsForm.Muted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        var now = DateTime.Now.Hour;
        var slot = _plot.Width / 24f;
        var bw = Math.Max(4, slot * 0.46f);
        for (var h = 0; h < 24; h++)
        {
            var x = _plot.X + h * slot + (slot - bw) / 2;
            if (h % 6 == 0 || h == 23)
                TextRenderer.DrawText(g, h.ToString("00"), Look.Tiny, new Rectangle((int)(x - 10), _plot.Bottom + 8, (int)bw + 20, 16),
                    SettingsForm.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            var hgt = (float)(_hours[h] / max) * _plot.Height * Ease(Appear, h);
            var rest = new RectangleF(x, _plot.Y, bw, _plot.Height);
            using (var track = SettingsForm.Round(Rectangle.Round(rest), (int)(bw / 2)))
            using (var tb = new SolidBrush(Color.FromArgb(0xF6, 0xF6, 0xFB))) g.FillPath(tb, track);
            if (hgt < 1) continue;
            var bar = new RectangleF(x, _plot.Bottom - hgt, bw, hgt);
            using var bp = SettingsForm.Round(Rectangle.Round(bar), (int)Math.Min(bw / 2, hgt / 2));
            Brush brush = h == now || h == _hot
                ? new LinearGradientBrush(new RectangleF(bar.X, bar.Y - 1, bar.Width, bar.Height + 2), Color.FromArgb(0x8E, 0x7C, 0xF0), Look.Accent, 90f)
                : new SolidBrush(h < now ? Color.FromArgb(0xC9, 0xCA, 0xF4) : Color.FromArgb(0xE4, 0xE4, 0xF6));
            using (brush) g.FillPath(brush, bp);
        }
        if (_hot >= 0)
        {
            var text = $"{_hot:00}:00  ·  {ActivityStats.Duration(_hours[_hot])}";
            var size = TextRenderer.MeasureText(text, Look.Small);
            var cx = _plot.X + _hot * slot + slot / 2;
            var top = _plot.Bottom - (float)(_hours[_hot] / max) * _plot.Height - 34;
            var tip = new Rectangle((int)(cx - size.Width / 2f - 10), (int)Math.Max(r.Y - 6, top), size.Width + 20, 26);
            tip.X = Math.Clamp(tip.X, r.X, r.Right - tip.Width);
            using var tp = SettingsForm.Round(tip, 13);
            using var tb = new SolidBrush(SettingsForm.Navy);
            g.FillPath(tb, tp);
            TextRenderer.DrawText(g, text, Look.Small, tip, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    // Each bar starts a little after the one before it (a ripple from left to right).
    private static float Ease(float t, int i)
    {
        var x = Math.Clamp(t * 1.6f - i * 0.025f, 0f, 1f);
        return 1 - (1 - x) * (1 - x) * (1 - x);
    }
}

/// <summary>Today's most-used apps: an initial tile, the name, the time, and a bar that fills in.</summary>
internal sealed class TopAppsCard : DashCard
{
    private List<(string App, double Minutes)> _apps = [];
    private static readonly Color[] Shades =
    [
        Color.FromArgb(0x5B, 0x5F, 0xC7), Color.FromArgb(0x7A, 0x6F, 0xE6), Color.FromArgb(0x93, 0x8C, 0xEE),
        Color.FromArgb(0xAE, 0xA9, 0xF2), Color.FromArgb(0xC6, 0xC3, 0xF6), Color.FromArgb(0xD8, 0xD6, 0xF8),
    ];

    public TopAppsCard() { Title = "Top apps"; }

    public void Set(List<(string App, double Minutes)> apps) { _apps = apps; Invalidate(); }

    protected override void PaintBody(Graphics g, Rectangle r)
    {
        var rows = _apps.Take(Math.Max(1, r.Height / 44)).ToList();
        if (rows.Count == 0)
        {
            TextRenderer.DrawText(g, "Nothing yet today", Look.Body, r, SettingsForm.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        var max = rows.Max(x => x.Minutes);
        for (var i = 0; i < rows.Count; i++)
        {
            var (app, minutes) = rows[i];
            var y = r.Y + i * 44;
            var tile = new Rectangle(r.X, y + 4, 30, 30);
            using (var tp = SettingsForm.Round(tile, 9))
            using (var tb = new SolidBrush(Tint.Mix(Color.White, Shades[i % Shades.Length], 0.22f))) g.FillPath(tb, tp);
            var name = ActivityStats.AppName(app);
            TextRenderer.DrawText(g, name[..1].ToUpperInvariant(), Look.BodyBold, tile, Shades[Math.Min(i, 2)],
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            var time = ActivityStats.Duration(minutes);
            var tw = TextRenderer.MeasureText(time, Look.Small).Width;
            TextRenderer.DrawText(g, name, Look.Body, new Rectangle(r.X + 42, y + 2, r.Width - 42 - tw - 8, 20), SettingsForm.Ink,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, time, Look.Small, new Point(r.Right - tw, y + 3), Look.Ink2, TextFormatFlags.NoPadding);
            var track = new Rectangle(r.X + 42, y + 26, r.Width - 42, 6);
            using (var trp = SettingsForm.Round(track, 3))
            using (var trb = new SolidBrush(Color.FromArgb(0xF1, 0xF1, 0xF8))) g.FillPath(trb, trp);
            var t = Math.Clamp(Appear * 1.4f - i * 0.08f, 0f, 1f);
            var fill = new Rectangle(track.X, track.Y, Math.Max(6, (int)(track.Width * minutes / max * (1 - Math.Pow(1 - t, 3)))), 6);
            using var fp = SettingsForm.Round(fill, 3);
            using var fb = new SolidBrush(Shades[i % Shades.Length]);
            g.FillPath(fb, fp);
        }
    }
}

/// <summary>
/// The day as a timeline: time, a dot on a thin line, the block, and where it came from. The block
/// happening now is washed in the accent and its dot breathes; finished blocks go quiet.
/// </summary>
internal sealed class DayCard : DashCard
{
    private readonly System.Windows.Forms.Timer _breath = new() { Interval = 50 };
    private readonly DateTime _start = DateTime.UtcNow;
    private List<DayItem> _items = [];
    private bool _loaded;

    public DayCard()
    {
        Title = "Today";
        _breath.Tick += (_, _) => { if (_items.Any(Now)) Invalidate(); };
        _breath.Start();
    }

    private static bool Now(DayItem i) => i.Start <= DateTime.Now && DateTime.Now < i.End;

    public void Set(List<DayItem> items) { _items = items; _loaded = true; Replay(); }

    protected override void PaintBody(Graphics g, Rectangle r)
    {
        if (_items.Count == 0)
        {
            if (_loaded)
                TextRenderer.DrawText(g, "Nothing planned", Look.Body, r, SettingsForm.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        // Show from the block before the current one, so the list stays on the present.
        var first = Math.Max(0, _items.FindIndex(i => i.End > DateTime.Now) - 1);
        var rows = _items.Skip(first).Take(Math.Max(1, r.Height / 50)).ToList();
        using var rail = new Pen(Look.Line, 2f);
        if (rows.Count > 1) g.DrawLine(rail, r.X + 63, r.Y + 18, r.X + 63, r.Y + (rows.Count - 1) * 50 + 18);
        var t = (DateTime.UtcNow - _start).TotalSeconds;
        for (var i = 0; i < rows.Count; i++)
        {
            var it = rows[i];
            var y = r.Y + i * 50 + (int)((1 - Math.Clamp(Appear * 1.5f - i * 0.1f, 0, 1)) * 10);
            var now = Now(it);
            var past = it.End <= DateTime.Now;
            if (now)
            {
                using var wp = SettingsForm.Round(new Rectangle(r.X + 78, y, r.Width - 78, 38), 12);
                using var wb = new SolidBrush(Look.AccentSoft);
                g.FillPath(wb, wp);
            }
            TextRenderer.DrawText(g, it.Start.ToString("HH:mm"), Look.Small, new Rectangle(r.X, y, 50, 38),
                past ? SettingsForm.Muted : Look.Ink2, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            var dot = now ? Look.Accent : past ? Look.Off : Color.FromArgb(0xB4, 0xB5, 0xEC);
            if (now)
            {
                var p = (float)(0.5 - 0.5 * Math.Cos(t * Math.PI * 2 / 2.4));
                using var halo = new SolidBrush(Color.FromArgb((int)(80 * (1 - p)), Look.Accent));
                g.FillEllipse(halo, r.X + 63 - 5 - p * 5, y + 19 - 5 - p * 5, 10 + p * 10, 10 + p * 10);
            }
            using (var db = new SolidBrush(Color.White)) g.FillEllipse(db, r.X + 63 - 7, y + 19 - 7, 14, 14);
            using (var db = new SolidBrush(dot)) g.FillEllipse(db, r.X + 63 - 5, y + 19 - 5, 10, 10);

            var tag = now ? "Now" : it.State == "moved" ? "Moved" : it.State == "skipped" ? "Skipped" : it.Source;
            var tw = TextRenderer.MeasureText(tag, Look.Label).Width + 14;
            TextRenderer.DrawText(g, it.Label, Look.Body, new Rectangle(r.X + 92, y, r.Width - 92 - tw - 18, 20),
                past ? SettingsForm.Muted : SettingsForm.Ink, TextFormatFlags.Left | TextFormatFlags.Bottom | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, $"{it.Start:HH:mm} – {it.End:HH:mm}", Look.Tiny, new Point(r.X + 92, y + 22), SettingsForm.Muted, TextFormatFlags.NoPadding);
            var chip = new Rectangle(r.Right - tw - 8, y + 9, tw, 20);
            using var cp = SettingsForm.Round(chip, 10);
            using var cb = new SolidBrush(now ? Look.Accent : Color.FromArgb(0xF3, 0xF3, 0xF9));
            g.FillPath(cb, cp);
            TextRenderer.DrawText(g, tag, Look.Label, chip, now ? Color.White : Look.Ink2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _breath.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>The account's devices on the dashboard: tile, name, and Online / Last seen.</summary>
internal sealed class DevicesCard : DashCard
{
    private readonly System.Windows.Forms.Timer _breath = new() { Interval = 50 };
    private readonly DateTime _start = DateTime.UtcNow;
    private List<DeviceStatus> _devices = [];
    private string _me = "";

    public DevicesCard()
    {
        Title = "Devices";
        _breath.Tick += (_, _) => Invalidate();
        _breath.Start();
    }

    public void Set(List<DeviceStatus> devices, string me) { _devices = devices; _me = me; Invalidate(); }

    protected override void PaintBody(Graphics g, Rectangle r)
    {
        var now = DateTimeOffset.UtcNow;
        var t = (DateTime.UtcNow - _start).TotalSeconds;
        var rows = _devices.Take(Math.Max(1, r.Height / 52)).ToList();
        for (var i = 0; i < rows.Count; i++)
        {
            var d = rows[i];
            var me = d.Id == _me;
            var online = me || d.Online(now);
            var y = r.Y + i * 52;
            var glyph = d.Platform switch { "android" => "", "pc" => "", _ => "" };
            Look.Tile(g, new Rectangle(r.X, y + 4, 34, 34), glyph, online ? 1 : 0);
            var name = d.Name.Length > 0 ? d.Name : d.Kind;
            TextRenderer.DrawText(g, name + (me ? "  ·  This PC" : ""), Look.Body, new Rectangle(r.X + 46, y + 4, r.Width - 46, 18),
                SettingsForm.Ink, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            var status = me ? "Online" : DevicePresence.Label(d, now);
            var dx = r.X + 47f;
            if (online)
            {
                var p = (float)(0.5 - 0.5 * Math.Cos(t * Math.PI * 2 / 2.4));
                using var halo = new SolidBrush(Color.FromArgb((int)(70 * (1 - p)), Look.Good));
                g.FillEllipse(halo, dx - p * 3, y + 29 - p * 3, 7 + p * 6, 7 + p * 6);
            }
            using (var b = new SolidBrush(online ? Look.Good : Look.Off)) g.FillEllipse(b, dx, y + 29, 7, 7);
            TextRenderer.DrawText(g, status, Look.Small, new Point(r.X + 60, y + 25),
                online ? Color.FromArgb(0x23, 0x7A, 0x55) : SettingsForm.Muted, TextFormatFlags.NoPadding);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _breath.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>The user's initials in an accent circle.</summary>
internal sealed class Avatar : Control
{
    public Avatar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(38, 38);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Look.Ground(this));
        if (Text.Length == 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(1, 1, Width - 3, Height - 3);
        using (var b = new LinearGradientBrush(r, Color.FromArgb(0x8E, 0x7C, 0xF0), Look.Accent, 45f)) g.FillEllipse(b, r);
        using (var pen = new Pen(Color.White, 2f)) g.DrawEllipse(pen, r);
        TextRenderer.DrawText(g, Text, Look.BodyBold, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
