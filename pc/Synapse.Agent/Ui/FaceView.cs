using System.Drawing.Drawing2D;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Synapse.Agent.Ui;

/// <summary>
/// The Synapse face on the PC: the same face.js and moods.js as the web, hosted in WebView2 from
/// the app folder (face\face.html), so the face moves the same way on every device. Modes: "tile"
/// (header), "hero" (the dashboard card with the greeting) and "panel" (sign-in). The page is
/// served from a virtual host mapped to that folder only; nothing else is loaded or navigated to.
/// Without the WebView2 runtime it falls back to a drawn card with the breathing orb.
/// </summary>
internal sealed class FaceView : Panel
{
    private const string Host = "face.synapse.example";
    private static readonly HashSet<string> Moods =
        ["idle", "greeting", "listening", "thinking", "speaking", "happy", "suggesting", "concerned", "syncing", "sleeping", "private"];
    private static Task<CoreWebView2Environment>? _env;

    /// <summary>The one browser environment every face on the PC (and the companion window) shares.</summary>
    internal static Task<CoreWebView2Environment> SharedEnvironment() =>
        _env ??= CoreWebView2Environment.CreateAsync(null,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Synapse", "WebView2"));

    /// <summary>The folder the page files are served from (face.js, moods.js, face.html, companion.html).</summary>
    internal const string VirtualHost = Host;

    private readonly string _mode;
    private readonly string? _word;
    private WebView2? _web;
    private bool _ready, _started;
    private string _mood;
    private HeroText? _hero;
    private Mark? _fallback;
    // The face looks at the cursor wherever it is in the window, not only over its own card.
    private readonly System.Windows.Forms.Timer _gaze = new() { Interval = 33 };
    private Point _lastCursor = new(int.MinValue, 0);

    public sealed record Chip(string Value, string Label);
    public sealed record HeroText(string Hello, string Name, string Date, IReadOnlyList<Chip> Chips, string Next = "");

    public FaceView(string mode, Color ground, string mood = "idle", string? word = null)
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        _mode = mode;
        _word = word;
        _mood = Moods.Contains(mood) ? mood : "idle";
        BackColor = ground;
        Margin = new Padding(0);
        _gaze.Tick += (_, _) => FollowCursor();
    }

    private void FollowCursor()
    {
        if (!_ready || _web?.CoreWebView2 is null || !Visible || IsDisposed) return;
        var form = FindForm();
        if (form is null || form.WindowState == FormWindowState.Minimized) return;
        var screen = Cursor.Position;
        if (screen == _lastCursor) return;
        _lastCursor = screen;
        var p = _web.PointToClient(screen);
        var scale = 96.0 / Math.Max(96, _web.DeviceDpi);   // the page works in CSS pixels
        _ = _web.CoreWebView2.ExecuteScriptAsync(
            $"movePointer({(p.X * scale).ToString(System.Globalization.CultureInfo.InvariantCulture)},{(p.Y * scale).ToString(System.Globalization.CultureInfo.InvariantCulture)})");
    }

    public string Mood => _mood;

    public void SetMood(string mood)
    {
        if (!Moods.Contains(mood) || mood == _mood) return;
        _mood = mood;
        Run($"setMood('{mood}')");
    }

    /// <summary>A one-off flourish (hop, wiggle, spin...), e.g. when an upload lands.</summary>
    public void Play(string keepAlive)
    {
        if (keepAlive.All(char.IsLetter)) Run($"play('{keepAlive}')");
    }

    public void SetHero(HeroText hero)
    {
        _hero = hero;
        Push();
        if (_fallback is not null) Invalidate();
    }

    private void Push()
    {
        if (_hero is null) return;
        var json = JsonSerializer.Serialize(new
        {
            hello = _hero.Hello, name = _hero.Name, date = _hero.Date, next = _hero.Next,
            chips = _hero.Chips.Select(c => new { value = c.Value, label = c.Label }),
        });
        Run($"setHero({json})");
    }

    private void Run(string script)
    {
        if (_ready && _web?.CoreWebView2 is not null) _ = _web.CoreWebView2.ExecuteScriptAsync(script);
    }

    protected override async void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_started) return;
        _started = true;
        try
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "face");
            if (!File.Exists(Path.Combine(folder, "face.html"))) throw new FileNotFoundException("face.html");
            var env = await SharedEnvironment();
            if (IsDisposed) return;
            var web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
            Controls.Add(web);
            await web.EnsureCoreWebView2Async(env);
            if (IsDisposed) return;
            var core = web.CoreWebView2;
            var s = core.Settings;
            s.AreDefaultContextMenusEnabled = false;
            s.AreDevToolsEnabled = false;
            s.IsZoomControlEnabled = false;
            s.IsStatusBarEnabled = false;
            s.AreBrowserAcceleratorKeysEnabled = false;
            s.IsSwipeNavigationEnabled = false;
            s.IsPinchZoomEnabled = false;
            s.IsWebMessageEnabled = true;
            core.SetVirtualHostNameToFolderMapping(Host, folder, CoreWebView2HostResourceAccessKind.Deny);
            core.NewWindowRequested += (_, a) => a.Handled = true;
            core.NavigationStarting += (_, a) =>
            {
                if (!a.Uri.StartsWith($"https://{Host}/", StringComparison.OrdinalIgnoreCase)) a.Cancel = true;
            };
            core.WebMessageReceived += (_, a) =>
            {
                if (a.TryGetWebMessageAsString() != "ready") return;
                _ready = true;
                Push();
                _gaze.Start();
            };
            _web = web;
            var bg = $"{BackColor.R:X2}{BackColor.G:X2}{BackColor.B:X2}";
            var word = Uri.EscapeDataString(_word ?? "");
            core.Navigate($"https://{Host}/face.html?mode={_mode}&bg={bg}&mood={_mood}&word={word}");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No WebView2 runtime (or the page is missing): the drawn fallback.
            if (IsDisposed) return;
            Controls.Clear();
            _fallback = new Mark(_mode == "tile" ? Math.Min(Width, Height) : 150) { BackColor = Color.FromArgb(0x3C, 0x3F, 0x86) };
            Controls.Add(_fallback);
            PlaceFallback();
            Invalidate();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _gaze.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        PlaceFallback();
    }

    private Rectangle CardRect => _mode switch
    {
        "panel" => Rectangle.Inflate(ClientRectangle, -16, -16),
        "hero" => Rectangle.Inflate(ClientRectangle, -8, -8),
        _ => Rectangle.Inflate(ClientRectangle, -2, -2),
    };

    private void PlaceFallback()
    {
        if (_fallback is null) return;
        var c = CardRect;
        _fallback.Location = _mode switch
        {
            "hero" => new Point(c.X + (c.Width - _fallback.Width) / 2, c.Y + 30),
            "panel" => new Point(c.X + (c.Width - _fallback.Width) / 2, c.Y + (int)(c.Height * 0.46f) - _fallback.Height / 2),
            _ => new Point(c.X + (c.Width - _fallback.Width) / 2, c.Y + (c.Height - _fallback.Height) / 2),
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        if (_fallback is null) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var c = CardRect;
        using (var path = SettingsForm.Round(c, _mode == "tile" ? 13 : _mode == "hero" ? 22 : 30))
        using (var b = new SolidBrush(Color.FromArgb(0x3C, 0x3F, 0x86))) g.FillPath(b, path);
        if (_mode == "panel" && _word is { Length: > 0 })
            TextRenderer.DrawText(g, _word, new Font("Segoe UI Variable Display", 19f, FontStyle.Bold),
                new Rectangle(c.X, c.Bottom - 90, c.Width, 40), Color.White, TextFormatFlags.HorizontalCenter);
        if (_mode == "hero" && _hero is not null)
        {
            var y = c.Y + 210;
            TextRenderer.DrawText(g, _hero.Hello, Look.Body, new Rectangle(c.X, y, c.Width, 22), Color.FromArgb(190, 255, 255, 255), TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, _hero.Name, Look.Heading, new Rectangle(c.X, y + 22, c.Width, 34), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, _hero.Date, Look.Small, new Rectangle(c.X, y + 58, c.Width, 20), Color.FromArgb(180, 255, 255, 255), TextFormatFlags.HorizontalCenter);
        }
    }
}
