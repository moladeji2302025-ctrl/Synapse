using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;

namespace Synapse.Agent.Ui;

/// <summary>
/// Today's brief: what is fixed today as lines, time first, then the evening note once it exists.
/// A line that starts with a time is set in two columns; anything else is plain text.
/// </summary>
internal sealed class BriefCard : DashCard
{
    private BriefText _brief = new("", "", true);
    private bool _loaded;

    public BriefCard() { Title = "Brief"; }

    public void Set(BriefText b) { _brief = b; _loaded = true; Replay(); }

    private static readonly Regex Timed = new(@"^(\d{1,2}:\d{2})\s+(.*)$");

    protected override void PaintBody(Graphics g, Rectangle r)
    {
        if (!_loaded) return;
        var y = r.Y;
        var n = 0;
        int Section(string text, string? head)
        {
            if (head is not null)
            {
                TextRenderer.DrawText(g, head.ToUpperInvariant(), Look.Label, new Point(r.X, y + 4), SettingsForm.Muted, TextFormatFlags.NoPadding);
                y += 28;
            }
            foreach (var raw in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (y + 24 > r.Bottom) return n;
                var rise = (int)((1 - Math.Clamp(Appear * 1.6f - n * 0.1f, 0, 1)) * 8);
                var alpha = Math.Clamp(Appear * 1.6f - n * 0.1f, 0, 1);
                var ink = Tint.Mix(Look.Ground(this), SettingsForm.Ink, alpha);
                var m = Timed.Match(raw.Trim());
                if (m.Success)
                {
                    TextRenderer.DrawText(g, m.Groups[1].Value, Look.Small, new Point(r.X, y + 3 + rise), Tint.Mix(Look.Ground(this), Look.Ink2, alpha), TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, m.Groups[2].Value, Look.Body, new Rectangle(r.X + 52, y + rise, r.Width - 52, 22), ink,
                        TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
                else
                {
                    var size = TextRenderer.MeasureText(g, raw, Look.Body, new Size(r.Width, 200), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, raw, Look.Body, new Rectangle(r.X, y + rise, r.Width, size.Height), ink, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                    y += size.Height - 22;
                }
                y += 28;
                n++;
            }
            return n;
        }
        Section(_brief.Morning, null);
        if (_brief.Evening.Length > 0)
        {
            y += 8;
            Section(_brief.Evening, "Evening");
        }
    }
}

/// <summary>
/// The tasks, one row each: what it does, when, and where it stands. Up to is the most it may do
/// alone (Suggest, Ask first or Always); Yes keeps it and No retires it. Both write to the same
/// rows the web edits.
/// </summary>
internal sealed class TasksCard : DashCard
{
    private List<TaskItem> _tasks = [];
    private bool _loaded;
    private readonly List<(Rectangle Rect, int Row, string Kind)> _hits = [];
    private (int Row, string Kind) _hot = (-1, "");
    private int _scroll;

    public event Action<TaskItem, string>? Max;
    public event Action<TaskItem, bool>? Verdict;

    private static readonly string[] Levels = ["suggest", "ask_first", "always"];
    private static readonly string[] Short = ["Suggest", "Ask first", "Always"];
    private const int RowH = 62;

    public TasksCard() { Title = "Tasks"; }

    public void Set(List<TaskItem> tasks) { _tasks = tasks; _loaded = true; _scroll = Math.Min(_scroll, Math.Max(0, tasks.Count - 1)); Replay(); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hot = _hits.FirstOrDefault(h => h.Rect.Contains(e.Location));
        var next = hot.Rect.IsEmpty ? (-1, "") : (hot.Row, hot.Kind);
        if (next != _hot) { _hot = next; Cursor = hot.Rect.IsEmpty ? Cursors.Default : Cursors.Hand; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hot = (-1, ""); Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        var next = Math.Clamp(_scroll - Math.Sign(e.Delta), 0, Math.Max(0, _tasks.Count - 1));
        if (next != _scroll) { _scroll = next; Invalidate(); }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        var hit = _hits.FirstOrDefault(h => h.Rect.Contains(e.Location));
        if (hit.Rect.IsEmpty || hit.Row >= _tasks.Count) { base.OnMouseClick(e); return; }
        var t = _tasks[hit.Row];
        switch (hit.Kind)
        {
            case "yes": Verdict?.Invoke(t, true); break;
            case "no": Verdict?.Invoke(t, false); break;
            default:
                if (hit.Kind.StartsWith("max")) Max?.Invoke(t, Levels[int.Parse(hit.Kind[3..])]);
                break;
        }
        base.OnMouseClick(e);
    }

    /// <summary>Applied at once so the row answers the click before the server does.</summary>
    public void Apply(TaskItem was, TaskItem now)
    {
        var i = _tasks.FindIndex(t => t.Id == was.Id);
        if (i >= 0) { _tasks[i] = now; Invalidate(); }
    }

    public void Drop(TaskItem t) { _tasks.RemoveAll(x => x.Id == t.Id); Invalidate(); }

    protected override void PaintBody(Graphics g, Rectangle r)
    {
        _hits.Clear();
        if (_tasks.Count == 0)
        {
            if (_loaded)
                TextRenderer.DrawText(g, "No tasks yet", Look.Body, r, SettingsForm.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        var rows = Math.Max(1, r.Height / RowH);
        for (var i = 0; i < rows && _scroll + i < _tasks.Count; i++)
        {
            var idx = _scroll + i;
            var t = _tasks[idx];
            var y = r.Y + i * RowH + (int)((1 - Math.Clamp(Appear * 1.5f - i * 0.08f, 0, 1)) * 8);
            if (i > 0)
            {
                using var sep = new Pen(Look.Line);
                g.DrawLine(sep, r.X, y - 4, r.Right, y - 4);
            }
            var tile = new Rectangle(r.X, y + 8, 38, 38);
            using (var tp = SettingsForm.Round(tile, 11))
            using (var tb = new SolidBrush(Look.AccentSoft)) g.FillPath(tb, tp);
            TextRenderer.DrawText(g, t.Label[..1].ToUpperInvariant(), Look.BodyBold, tile, Look.Accent,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            // Right side: Yes / No, then the three ceilings.
            var x = r.Right;
            foreach (var (kind, text) in new[] { ("no", "No"), ("yes", "Yes") })
            {
                var w = 52;
                x -= w;
                var rect = new Rectangle(x, y + 12, w, 30);
                var on = kind == "yes" ? t.Verdict == "confirmed" : t.Verdict == "rejected";
                Chip(g, rect, text, on, _hot == (idx, kind));
                _hits.Add((rect, idx, kind));
                x -= 6;
            }
            x -= 14;
            for (var k = 2; k >= 0; k--)
            {
                var w = TextRenderer.MeasureText(Short[k], Look.Small).Width + 22;
                x -= w;
                var rect = new Rectangle(x, y + 12, w, 30);
                Chip(g, rect, Short[k], t.MaxLevel == Levels[k], _hot == (idx, "max" + k));
                _hits.Add((rect, idx, "max" + k));
                x -= 4;
            }
            var labelRight = x - 12;
            TextRenderer.DrawText(g, t.Label, Look.BodyBold, new Rectangle(r.X + 50, y + 6, Math.Max(40, labelRight - r.X - 50), 22), SettingsForm.Ink,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, $"{t.When}  ·  Now {DashboardData.LevelLabel(t.Level).ToLowerInvariant()}  ·  {t.Origin}", Look.Small,
                new Rectangle(r.X + 50, y + 29, Math.Max(40, labelRight - r.X - 50), 18), SettingsForm.Muted,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
        if (_tasks.Count > rows)
        {
            var more = $"{_scroll + 1}–{Math.Min(_tasks.Count, _scroll + rows)} of {_tasks.Count}";
            TextRenderer.DrawText(g, more, Look.Tiny, new Rectangle(r.X, r.Bottom - 14, r.Width, 14), SettingsForm.Muted,
                TextFormatFlags.Right | TextFormatFlags.NoPadding);
        }
    }

    private static void Chip(Graphics g, Rectangle r, string text, bool on, bool hot)
    {
        using var p = SettingsForm.Round(r, r.Height / 2);
        using (var b = new SolidBrush(on ? Look.Accent : hot ? Look.AccentSoft : Color.FromArgb(0xF3, 0xF3, 0xF9))) g.FillPath(b, p);
        TextRenderer.DrawText(g, text, Look.Small, r, on ? Color.White : hot ? Look.AccentInk : Look.Ink2,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
}
