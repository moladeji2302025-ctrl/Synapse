using System.Drawing.Drawing2D;
using Synapse.Agent.Act;

namespace Synapse.Agent.Ui;

/// <summary>Colour helpers shared by the soft controls.</summary>
internal static class Tint
{
    public static Color Mix(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    /// <summary>Hover colour: dark fills lift a little, light fills deepen a little.</summary>
    public static Color Hover(Color c) =>
        c.GetBrightness() < 0.4f ? Mix(c, Color.White, 0.12f) : Mix(c, Color.FromArgb(0x5B, 0x5F, 0xC7), 0.08f);

    /// <summary>Slow in and slow out: eases a value toward its target each frame.</summary>
    public static float Ease(float value, float target, float rate = 0.22f) =>
        Math.Abs(target - value) < 0.01f ? target : value + (target - value) * rate;

    public static Color Back(Control c) => c.Parent?.BackColor ?? SettingsForm.Ground;
}

/// <summary>
/// A rounded, anti-aliased button. Fill is BackColor; hover eases the fill, a press squashes it
/// a pixel or two and it springs back. Optional border (outline style) and icon painter.
/// </summary>
internal sealed class SoftButton : Control, IButtonControl
{
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 15 };
    private float _hover, _press, _hoverTo, _pressTo;

    public Color BorderColor { get; set; } = Color.Empty;
    public Action<Graphics, Rectangle>? Icon { get; set; }
    public DialogResult DialogResult { get; set; }

    public SoftButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.StandardClick, true);
        Cursor = Cursors.Hand;
        TabStop = true;
        Font = new Font("Segoe UI Variable Text", 10f, FontStyle.Bold);
        _tick.Tick += (_, _) =>
        {
            _hover = Tint.Ease(_hover, _hoverTo);
            _press = Tint.Ease(_press, _pressTo, 0.35f);
            if (_hover == _hoverTo && _press == _pressTo) _tick.Stop();
            Invalidate();
        };
    }

    private void Animate() { if (!_tick.Enabled) _tick.Start(); }

    protected override void OnMouseEnter(EventArgs e) { _hoverTo = 1; Animate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hoverTo = 0; _pressTo = 0; Animate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { _pressTo = 1; Animate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { _pressTo = 0; Animate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter) PerformClick();
        base.OnKeyUp(e);
    }

    protected override void OnClick(EventArgs e)
    {
        if (!Enabled) return;
        Chime.Play(ChimeKind.Tap);
        base.OnClick(e);
    }

    public void NotifyDefault(bool value) { }
    public void PerformClick() { if (Enabled && Visible) OnClick(EventArgs.Empty); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Tint.Back(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var inset = 1 + _press * 1.5f;
        var r = new RectangleF(inset, inset, Width - 1 - inset * 2, Height - 1 - inset * 2);
        using var path = SettingsForm.Round(Rectangle.Round(r), (int)(r.Height / 2));
        var fill = Tint.Mix(BackColor, Tint.Hover(BackColor), _hover);
        if (!Enabled) fill = Tint.Mix(fill, Tint.Back(this), 0.45f);
        using (var b = new SolidBrush(fill)) g.FillPath(b, path);
        if (BorderColor != Color.Empty)
        {
            using var pen = new Pen(Tint.Mix(BorderColor, SettingsForm.Muted, _hover * 0.5f), 1f);
            g.DrawPath(pen, path);
        }
        if (Focused && ShowFocusCues)
        {
            using var ring = new Pen(Color.FromArgb(120, 0x6D, 0x6F, 0xE0), 2f);
            g.DrawPath(ring, path);
        }

        var fore = Enabled ? ForeColor : Tint.Mix(ForeColor, Tint.Back(this), 0.5f);
        var text = TextRenderer.MeasureText(g, Text, Font);
        const int iconSize = 18, gap = 10;
        var total = text.Width + (Icon is null ? 0 : iconSize + gap);
        var x = (Width - total) / 2;
        if (Icon is not null)
        {
            Icon(g, new Rectangle(x, (Height - iconSize) / 2, iconSize, iconSize));
            x += iconSize + gap;
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, text.Width + 2, Height), fore,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tick.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>A rounded text field: a borderless TextBox inside a soft outline that deepens on focus.</summary>
internal sealed class SoftField : Control
{
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 15 };
    private float _focus, _focusTo;
    // Made in the initializer, before Control's constructor runs: the base class can lay out or
    // read Text during construction, and both use Box.
    public TextBox Box { get; } = new()
    {
        BorderStyle = BorderStyle.None, Font = new Font("Segoe UI Variable Text", 11f),
        BackColor = Color.White, ForeColor = SettingsForm.Ink,
    };

    public SoftField(string placeholder, bool secret = false)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Box.PlaceholderText = placeholder;
        Box.UseSystemPasswordChar = secret;
        Controls.Add(Box);
        Height = 46;
        BackColor = Color.White;
        Cursor = Cursors.IBeam;
        Box.GotFocus += (_, _) => { _focusTo = 1; _tick.Start(); };
        Box.LostFocus += (_, _) => { _focusTo = 0; _tick.Start(); };
        Click += (_, _) => Box.Focus();
        _tick.Tick += (_, _) =>
        {
            _focus = Tint.Ease(_focus, _focusTo, 0.25f);
            if (_focus == _focusTo) _tick.Stop();
            Invalidate();
        };
    }

    [System.Diagnostics.CodeAnalysis.AllowNull]
    public override string Text { get => Box.Text; set => Box.Text = value ?? ""; }

    protected override void OnLayout(LayoutEventArgs e)
    {
        Box.SetBounds(16, (Height - Box.PreferredHeight) / 2, Width - 32, Box.PreferredHeight);
        base.OnLayout(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Tint.Back(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = SettingsForm.Round(new Rectangle(1, 1, Width - 3, Height - 3), 14);
        using (var b = new SolidBrush(Color.White)) g.FillPath(b, path);
        var edge = Tint.Mix(Color.FromArgb(0xE2, 0xE2, 0xEE), Color.FromArgb(0x6D, 0x6F, 0xE0), _focus);
        using var pen = new Pen(edge, 1f + _focus * 0.6f);
        g.DrawPath(pen, path);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tick.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// The mark: a soft orb that breathes (slow in and out), with a highlight that drifts on an arc
/// behind the breath (secondary action) and a faint halo that lags it (follow-through).
/// </summary>
internal sealed class Mark : Control
{
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 33 };
    private readonly DateTime _start = DateTime.UtcNow;

    public Mark(int size = 64)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(size, size);
        _tick.Tick += (_, _) => Invalidate();
        _tick.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Tint.Back(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var t = (DateTime.UtcNow - _start).TotalSeconds;
        var breath = (float)(0.5 - 0.5 * Math.Cos(t * Math.PI * 2 / 4.2));          // 0..1, 4.2 s
        var lag = (float)(0.5 - 0.5 * Math.Cos((t - 0.35) * Math.PI * 2 / 4.2));
        var c = Width / 2f;
        var halo = Width * (0.40f + lag * 0.08f);
        using (var b = new SolidBrush(Color.FromArgb((int)(28 + lag * 18), 0x6D, 0x6F, 0xE0)))
            g.FillEllipse(b, c - halo, c - halo, halo * 2, halo * 2);
        // Squash and stretch: wider as it breathes out, taller as it breathes in.
        var rx = Width * (0.30f + breath * 0.025f);
        var ry = Width * (0.31f - breath * 0.012f);
        var body = new RectangleF(c - rx, c - ry, rx * 2, ry * 2);
        using (var grad = new LinearGradientBrush(body, Color.FromArgb(0x8C, 0x8E, 0xF0), Color.FromArgb(0x3E, 0x41, 0xA8), 60f))
            g.FillEllipse(grad, body);
        var angle = t * 0.9;
        var hx = c - rx * 0.35f + (float)Math.Cos(angle) * rx * 0.12f;
        var hy = c - ry * 0.40f + (float)Math.Sin(angle) * ry * 0.10f;
        using (var shine = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
            g.FillEllipse(shine, hx - rx * 0.28f, hy - ry * 0.2f, rx * 0.56f, ry * 0.4f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tick.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>A thin rule with a word in the middle ("or").</summary>
internal sealed class Divider : Control
{
    public Divider(string word, int width)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Text = word;
        Size = new Size(width, 36);
        Font = new Font("Segoe UI Variable Text", 9f);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Tint.Back(this));
        var w = TextRenderer.MeasureText(Text, Font).Width + 16;
        var y = Height / 2;
        using var pen = new Pen(Color.FromArgb(0xDF, 0xDF, 0xEC));
        g.DrawLine(pen, 0, y, (Width - w) / 2, y);
        g.DrawLine(pen, (Width + w) / 2, y, Width, y);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), SettingsForm.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Google's four-colour G, drawn (no image files).</summary>
internal static class GoogleMark
{
    public static void Draw(Graphics g, Rectangle r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var w = r.Width * 0.2f;
        var box = new RectangleF(r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w);
        void Arc(Color c, float from, float sweep)
        {
            using var pen = new Pen(c, w) { StartCap = LineCap.Flat, EndCap = LineCap.Flat };
            g.DrawArc(pen, box, from, sweep);
        }
        Arc(Color.FromArgb(0xEA, 0x43, 0x35), 200, 115);  // red, top
        Arc(Color.FromArgb(0xFB, 0xBC, 0x05), 135, 65);   // yellow, left
        Arc(Color.FromArgb(0x34, 0xA8, 0x53), 45, 90);    // green, bottom
        Arc(Color.FromArgb(0x42, 0x85, 0xF4), 0, 45);     // blue, right
        using var bar = new SolidBrush(Color.FromArgb(0x42, 0x85, 0xF4));
        var cy = r.Y + r.Height / 2f;
        g.FillRectangle(bar, r.X + r.Width / 2f, cy - w / 2, r.Width / 2f, w);
    }
}

/// <summary>Shared look for the main window: palette, fonts, the icon font and soft shadows.</summary>
internal static class Look
{
    public static readonly Color Accent = Color.FromArgb(0x5B, 0x5F, 0xC7);
    public static readonly Color AccentSoft = Color.FromArgb(0xEC, 0xEB, 0xFD);
    public static readonly Color AccentInk = Color.FromArgb(0x33, 0x36, 0x6F);
    public static readonly Color Ink2 = Color.FromArgb(0x4A, 0x4F, 0x66);
    public static readonly Color Line = Color.FromArgb(0xEE, 0xEE, 0xF5);
    public static readonly Color Good = Color.FromArgb(0x2F, 0x9E, 0x6E);
    public static readonly Color Off = Color.FromArgb(0xC9, 0xCB, 0xD8);
    public static readonly Color Track = Color.FromArgb(0xDD, 0xDE, 0xEA);

    public static readonly Font Body = new("Segoe UI Variable Text", 10f);
    public static readonly Font BodyBold = new("Segoe UI Variable Text", 10f, FontStyle.Bold);
    public static readonly Font Small = new("Segoe UI Variable Text", 8.5f);
    public static readonly Font Label = new("Segoe UI Variable Text", 8f, FontStyle.Bold);
    public static readonly Font Heading = new("Segoe UI Variable Display", 15f, FontStyle.Bold);
    public static readonly Font CardTitle = new("Segoe UI Variable Display", 11.5f, FontStyle.Bold);
    public static readonly Font Big = new("Segoe UI Variable Display", 21f, FontStyle.Bold);
    public static readonly Font Tiny = new("Segoe UI Variable Text", 7.5f);

    // Windows 11 ships Segoe Fluent Icons; Windows 10 has the same code points in MDL2 Assets.
    private static readonly string IconFamily =
        FontFamily.Families.Any(f => f.Name == "Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
    public static readonly Font Icon = new(IconFamily, 11f);

    public static void Glyph(Graphics g, string glyph, Rectangle r, Color c) =>
        TextRenderer.DrawText(g, glyph, Icon, r, c,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

    /// <summary>A rounded tile holding a glyph; tint blends from grey (0) to the accent (1).</summary>
    public static void Tile(Graphics g, Rectangle r, string glyph, float tint)
    {
        using var path = SettingsForm.Round(r, 10);
        using (var b = new SolidBrush(Tint.Mix(Color.FromArgb(0xF2, 0xF2, 0xF7), AccentSoft, tint))) g.FillPath(b, path);
        Glyph(g, glyph, r, Tint.Mix(SettingsForm.Muted, Accent, tint));
    }

    /// <summary>Layered translucent fills under a rounded shape, read as a soft drop shadow.</summary>
    public static void Shadow(Graphics g, Rectangle r, int radius)
    {
        for (var i = 6; i >= 1; i--)
        {
            using var p = SettingsForm.Round(new Rectangle(r.X - i + 1, r.Y - i + 3, r.Width + (i - 1) * 2, r.Height + (i - 1) * 2), radius + i);
            using var b = new SolidBrush(Color.FromArgb(4, 0x17, 0x1A, 0x2B));
            g.FillPath(b, p);
        }
    }

    public static Color Ground(Control c) => Tint.Back(c);
}

/// <summary>
/// A white card with a soft shadow, drawn (not clipped), so its corners stay smooth. Children go
/// in <see cref="Body"/>, a column laid out top to bottom.
/// </summary>
internal sealed class SoftCard : Panel
{
    public const int Shade = 8;
    public FlowLayoutPanel Body { get; } = new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Color.White,
        Margin = new Padding(0), Padding = new Padding(0),
    };

    public SoftCard(int width, Padding inner)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Width = width;
        Padding = new Padding(Shade + inner.Left, Shade + inner.Top, Shade + inner.Right, Shade + inner.Bottom);
        Margin = new Padding(0, 0, 0, 4);
        Body.Dock = DockStyle.Fill;
        Controls.Add(Body);
    }

    public int InnerWidth => Width - Padding.Horizontal;

    /// <summary>Sizes the card to its children.</summary>
    public SoftCard Fit()
    {
        var h = 0;
        foreach (Control c in Body.Controls) h += c.Height + c.Margin.Vertical;
        Height = h + Padding.Vertical;
        return this;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Look.Ground(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(Shade, Shade, Width - Shade * 2, Height - Shade * 2);
        Look.Shadow(g, r, 20);
        using var path = SettingsForm.Round(r, 20);
        using var b = new SolidBrush(Color.White);
        g.FillPath(b, path);
    }
}

/// <summary>
/// One recording category: icon tile, label and a switch, drawn as one row. The knob slides with
/// slow in and out and stretches while it travels; the track and the tile take the accent as it
/// arrives. The whole row is the hit target; a faint wash follows the pointer.
/// </summary>
internal sealed class SwitchRow : Control
{
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 15 };
    private readonly string _glyph;
    private float _pos, _hover, _hoverTo;
    private bool _on;

    public event Action<bool>? Toggled;
    public bool Separator { get; set; } = true;

    public SwitchRow(string label, string glyph, bool on, int width)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Text = label;
        _glyph = glyph;
        _on = on;
        _pos = on ? 1 : 0;
        Size = new Size(width, 52);
        Margin = new Padding(0);
        Cursor = Cursors.Hand;
        TabStop = true;
        _tick.Tick += (_, _) =>
        {
            _pos = Tint.Ease(_pos, _on ? 1 : 0, 0.2f);
            _hover = Tint.Ease(_hover, _hoverTo, 0.25f);
            if (_pos == (_on ? 1 : 0) && _hover == _hoverTo) _tick.Stop();
            Invalidate();
        };
    }

    public bool On
    {
        get => _on;
        set { if (_on == value) return; _on = value; _tick.Start(); }
    }

    private void Flip()
    {
        On = !_on;
        Chime.Play(_on ? ChimeKind.Tap : ChimeKind.Soft);
        Toggled?.Invoke(_on);
    }

    protected override void OnClick(EventArgs e) { Focus(); Flip(); base.OnClick(e); }
    protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode is Keys.Space or Keys.Enter) Flip(); base.OnKeyUp(e); }
    protected override void OnMouseEnter(EventArgs e) { _hoverTo = 1; _tick.Start(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hoverTo = 0; _tick.Start(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Look.Ground(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_hover > 0)
        {
            using var wash = SettingsForm.Round(new Rectangle(-6, 3, Width + 12, Height - 6), 12);
            using var b = new SolidBrush(Color.FromArgb((int)(_hover * 255), 0xF8, 0xF8, 0xFD));
            g.FillPath(b, wash);
        }
        Look.Tile(g, new Rectangle(0, (Height - 34) / 2, 34, 34), _glyph, _pos);
        TextRenderer.DrawText(g, Text, Look.Body, new Rectangle(48, 0, Width - 48 - 56, Height), SettingsForm.Ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

        // The switch.
        var track = new Rectangle(Width - 44, (Height - 24) / 2, 44, 24);
        using (var tp = SettingsForm.Round(track, 12))
        using (var tb = new SolidBrush(Tint.Mix(Look.Track, Look.Accent, _pos))) g.FillPath(tb, tp);
        var travel = (float)Math.Sin(_pos * Math.PI);                     // 0 at rest, 1 mid-way
        var kw = 18 + travel * 6;                                          // stretch in motion
        var kx = track.X + 3 + _pos * (track.Width - 6 - 18) - travel * 3;
        var knob = new RectangleF(kx, track.Y + 3, kw, 18);
        using (var sh = new SolidBrush(Color.FromArgb(28, 0x17, 0x1A, 0x2B)))
            g.FillEllipse(sh, knob.X, knob.Y + 1.2f, knob.Width, knob.Height);
        using (var kp = SettingsForm.Round(Rectangle.Round(knob), 9))
        using (var kb = new SolidBrush(Color.White)) g.FillPath(kb, kp);
        if (Focused && ShowFocusCues)
        {
            using var ring = new Pen(Color.FromArgb(110, Look.Accent), 2f);
            using var rp = SettingsForm.Round(Rectangle.Inflate(track, 3, 3), 15);
            g.DrawPath(ring, rp);
        }

        if (Separator)
        {
            using var pen = new Pen(Look.Line);
            g.DrawLine(pen, 48, Height - 1, Width, Height - 1);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tick.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// The page switcher: a white pill with a lavender indicator that slides (slow in and out) to the
/// chosen page, overshooting a touch and settling.
/// </summary>
internal sealed class PillNav : Control
{
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 15 };
    private readonly string[] _items;
    private float _x, _w, _vx;
    private int _selected, _hot = -1;

    public event Action<int>? Selected;

    public PillNav(string[] items, int width, int selected = 0)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _items = items;
        _selected = selected;
        Size = new Size(width, 56);
        Margin = new Padding(0, 0, 0, 2);
        Cursor = Cursors.Hand;
        (_x, _w) = Slot(selected);
        _tick.Tick += (_, _) =>
        {
            var (tx, tw) = Slot(_selected);
            // A light spring: quick to leave, a small overshoot, then rest.
            _vx = _vx * 0.62f + (tx - _x) * 0.22f;
            _x += _vx;
            _w = Tint.Ease(_w, tw, 0.3f);
            if (Math.Abs(tx - _x) < 0.3f && Math.Abs(_vx) < 0.3f && _w == tw) { _x = tx; _vx = 0; _tick.Stop(); }
            Invalidate();
        };
    }

    private Rectangle Bar => new(SoftCard.Shade, SoftCard.Shade, Width - SoftCard.Shade * 2, Height - SoftCard.Shade * 2);

    private (float x, float w) Slot(int i)
    {
        var bar = Bar;
        var w = (bar.Width - 8) / (float)_items.Length;
        return (bar.X + 4 + i * w, w);
    }

    private int HitTest(Point p)
    {
        for (var i = 0; i < _items.Length; i++)
        {
            var (x, w) = Slot(i);
            if (p.X >= x && p.X < x + w) return i;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var hot = HitTest(e.Location);
        if (hot != _hot) { _hot = hot; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hot = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        var i = HitTest(e.Location);
        if (i >= 0 && i != _selected)
        {
            _selected = i;
            Chime.Play(ChimeKind.Tap);
            _tick.Start();
            Selected?.Invoke(i);
        }
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Look.Ground(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bar = Bar;
        Look.Shadow(g, bar, bar.Height / 2);
        using (var bp = SettingsForm.Round(bar, bar.Height / 2))
        using (var bb = new SolidBrush(Color.White)) g.FillPath(bb, bp);
        var ind = new Rectangle((int)_x, bar.Y + 4, (int)_w, bar.Height - 8);
        using (var ip = SettingsForm.Round(ind, ind.Height / 2))
        using (var ib = new SolidBrush(Look.AccentSoft)) g.FillPath(ib, ip);
        for (var i = 0; i < _items.Length; i++)
        {
            var (x, w) = Slot(i);
            var color = i == _selected ? Look.AccentInk : i == _hot ? SettingsForm.Ink : Look.Ink2;
            TextRenderer.DrawText(g, _items[i], i == _selected ? Look.BodyBold : Look.Body,
                new Rectangle((int)x, bar.Y, (int)w, bar.Height), color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tick.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>A status pill: a dot that breathes while live, and a word.</summary>
internal sealed class StatusPill : Control
{
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 40 };
    private readonly DateTime _start = DateTime.UtcNow;
    private bool _live;

    public StatusPill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Size = new Size(110, 30);
        _tick.Tick += (_, _) => Invalidate();
    }

    public void Set(bool live, string text)
    {
        _live = live;
        Text = text;
        Width = TextRenderer.MeasureText(text, Look.Small).Width + 40;
        if (live) _tick.Start(); else _tick.Stop();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Look.Ground(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var p = SettingsForm.Round(r, Height / 2))
        using (var b = new SolidBrush(_live ? Color.FromArgb(0xE5, 0xF6, 0xEE) : Color.White)) g.FillPath(b, p);
        var dot = _live ? Look.Good : Look.Off;
        var t = (DateTime.UtcNow - _start).TotalSeconds;
        var pulse = _live ? (float)(0.5 - 0.5 * Math.Cos(t * Math.PI * 2 / 2.4)) : 0f;
        using (var halo = new SolidBrush(Color.FromArgb((int)(70 * (1 - pulse)), dot)))
            g.FillEllipse(halo, 14 - 4 - pulse * 4, Height / 2f - 4 - pulse * 4, 8 + pulse * 8, 8 + pulse * 8);
        using (var b = new SolidBrush(dot)) g.FillEllipse(b, 10, Height / 2f - 4, 8, 8);
        TextRenderer.DrawText(g, Text, Look.Small, new Rectangle(24, 0, Width - 28, Height),
            _live ? Color.FromArgb(0x23, 0x7A, 0x55) : Look.Ink2, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tick.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>A device: tile, name (with a tag for this one), and Online / Last seen with a dot.</summary>
internal sealed class DeviceRow : Control
{
    private readonly System.Windows.Forms.Timer _tick = new() { Interval = 40 };
    private readonly DateTime _start = DateTime.UtcNow;
    private readonly string _glyph, _status, _tag;
    private readonly bool _online;
    public bool Separator { get; set; } = true;

    public DeviceRow(string name, string glyph, string tag, bool online, string status, int width)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Text = name;
        _glyph = glyph; _tag = tag; _online = online; _status = status;
        Size = new Size(width, 56);
        Margin = new Padding(0);
        _tick.Tick += (_, _) => Invalidate(new Rectangle(Width - 150, 0, 150, Height));
        if (online) _tick.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Look.Ground(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Look.Tile(g, new Rectangle(0, (Height - 34) / 2, 34, 34), _glyph, _online ? 1 : 0);
        var name = TextRenderer.MeasureText(g, Text, Look.Body);
        TextRenderer.DrawText(g, Text, Look.Body, new Rectangle(48, 0, Width - 200, Height), SettingsForm.Ink,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        if (_tag.Length > 0)
        {
            var tw = TextRenderer.MeasureText(_tag, Look.Label).Width + 14;
            var tr = new Rectangle(Math.Min(48 + name.Width + 6, Width - 200), (Height - 20) / 2, tw, 20);
            using var tp = SettingsForm.Round(tr, 10);
            using var tb = new SolidBrush(Look.AccentSoft);
            g.FillPath(tb, tp);
            TextRenderer.DrawText(g, _tag, Look.Label, tr, Look.AccentInk, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        var sw = TextRenderer.MeasureText(_status, Look.Small).Width;
        TextRenderer.DrawText(g, _status, Look.Small, new Rectangle(Width - sw - 2, 0, sw + 2, Height),
            _online ? Color.FromArgb(0x23, 0x7A, 0x55) : SettingsForm.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        var dx = Width - sw - 16f;
        if (_online)
        {
            var t = (DateTime.UtcNow - _start).TotalSeconds;
            var pulse = (float)(0.5 - 0.5 * Math.Cos(t * Math.PI * 2 / 2.4));
            using var halo = new SolidBrush(Color.FromArgb((int)(70 * (1 - pulse)), Look.Good));
            g.FillEllipse(halo, dx - pulse * 4, Height / 2f - 4 - pulse * 4, 8 + pulse * 8, 8 + pulse * 8);
        }
        using (var b = new SolidBrush(_online ? Look.Good : Look.Off)) g.FillEllipse(b, dx, Height / 2f - 4, 8, 8);
        if (Separator)
        {
            using var pen = new Pen(Look.Line);
            g.DrawLine(pen, 48, Height - 1, Width, Height - 1);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tick.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>A row with a tile, a title and a quieter second line, and room on the right for a button.</summary>
internal sealed class InfoRow : Control
{
    private readonly string _glyph;
    private string _detail;

    public InfoRow(string title, string detail, string glyph, int width)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Text = title; _detail = detail; _glyph = glyph;
        Size = new Size(width, 56);
        Margin = new Padding(0);
    }

    public string Detail { get => _detail; set { _detail = value; Invalidate(); } }
    /// <summary>Width kept clear on the right for a button.</summary>
    public int RightSpace { get; set; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Look.Ground(this));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Look.Tile(g, new Rectangle(0, (Height - 34) / 2, 34, 34), _glyph, 1);
        TextRenderer.DrawText(g, Text, Look.Body, new Rectangle(48, Height / 2 - 20, Width - 48 - RightSpace, 20), SettingsForm.Ink,
            TextFormatFlags.Bottom | TextFormatFlags.Left);
        TextRenderer.DrawText(g, _detail, Look.Small, new Rectangle(48, Height / 2 + 1, Width - 48 - RightSpace, 20), SettingsForm.Muted,
            TextFormatFlags.Top | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}
