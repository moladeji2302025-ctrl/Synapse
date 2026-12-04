using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Synapse.Agent.Act;
using Synapse.Agent.Core;
using Synapse.Agent.Net;
using Synapse.Agent.Ui;

namespace Synapse.Agent.Companion;

/// <summary>
/// The screen companion: the Synapse face in a small window at the side of the screen, always
/// moving and looking at the cursor. It works out what the user is doing in the window they were
/// last in (read as text through UI Automation, plus one small picture of that window when the user presses Look or asks), shows what is coming up on their
/// plan, next steps and places to look, answers questions about their day, and, when asked, shows
/// a plan and runs it only on Run, with Stop always at hand. The face shows its state: listening
/// while it reads, thinking while it works, suggesting when it has something, private when it is
/// off or paused. It works without the online model (from the title, the plan and the tasks); the
/// model adds the deeper help when it is set up. Only while the Screen companion switch is on;
/// Private stops all reading at once. Every run is logged.
/// </summary>
public sealed class CompanionForm : Form
{
    private readonly AgentGraph _g;
    private readonly System.Windows.Forms.Timer _watch = new() { Interval = 2000 };
    private readonly System.Windows.Forms.Timer _gaze = new() { Interval = 33 };
    private readonly System.Windows.Forms.Timer _calm = new() { Interval = 7000 };
    private WebView2? _web;
    private bool _ready, _started, _private, _busy;
    private IntPtr _work;
    private DateTimeOffset _dataAt = DateTimeOffset.MinValue;
    private Point _lastCursor = new(int.MinValue, 0);
    private CancellationTokenSource? _run;
    private List<PlanStep> _plan = [];
    // The window's see-through colour (#010201); nothing on the page uses it.
    private static readonly Color Key = Color.FromArgb(1, 2, 1);
    private readonly System.Windows.Forms.Timer _themeTick = new() { Interval = 1000 };
    private bool _summoned;
    private string _theme = "";
    private WindowText? _planWindow;
    private Session? _planSession;
    private List<DayItem> _day = [];
    private List<TaskItem> _tasks = [];
    private string _brief = "";

    public CompanionForm(AgentGraph g)
    {
        _g = g;
        Text = "Companion";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;   // painted black, which the glass below shows as clear
        Size = new Size(256, 188);
        var area = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(area.Right - Width - 24, area.Bottom - Height - 24);

        _watch.Tick += (_, _) => Watch();
        _gaze.Tick += (_, _) => FollowCursor();
        _themeTick.Tick += (_, _) => UpdateTheme();
        _calm.Tick += (_, _) => { _calm.Stop(); if (!_busy && _mood is "suggesting" or "happy" or "concerned") Mood(Idle); };
        _g.Consent.Changed += OnConsent;
        VisibleChanged += (_, _) => OnVisible();
        FormClosed += (_, _) =>
        {
            _g.Consent.Changed -= OnConsent;
            _watch.Dispose(); _gaze.Dispose(); _calm.Dispose(); _themeTick.Dispose();
            _run?.Cancel();
        };
    }

    private bool On => _g.Consent.IsEnabled(PcCategory.ScreenCompanion);
    private string Idle => !On || _private ? "private" : "idle";
    private string _mood = "idle";

    /// <summary>Brings the window up (from the tray, the hotkey or the dashboard).</summary>
    public void Summon()
    {
        _summoned = true;
        if (Visible) { Activate(); Js("companion.openAsk()"); }
        else { Show(); Activate(); }
    }

    /// <summary>Shows just the face, hovering on the screen, without taking focus or opening anything.</summary>
    public void Rest()
    {
        _summoned = false;
        if (!Visible) Show();
    }

    /// <summary>Raised when the user closes it with the button, so the tray does not bring it back by itself.</summary>
    public event Action? Dismissed;

    protected override bool ShowWithoutActivation => true;

    [StructLayout(LayoutKind.Sequential)] private struct Margins { public int L, R, T, B; }
    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins m);
    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Glass over the whole window: what the page leaves empty is see-through but, unlike a colour key,
        // still takes clicks, so the face and the question box can be clicked and dragged.
        var m = new Margins { L = -1, R = -1, T = -1, B = -1 };
        DwmExtendFrameIntoClientArea(Handle, ref m);
        _ = StartWeb();
    }

    // ---- The page ----

    private async Task StartWeb()
    {
        if (_started) return;
        _started = true;
        try
        {
            var folder = Path.Combine(AppContext.BaseDirectory, "face");
            if (!File.Exists(Path.Combine(folder, "companion.html"))) throw new FileNotFoundException("companion.html");
            var env = await FaceView.SharedEnvironment();
            if (IsDisposed) return;
            var web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Transparent };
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
            core.SetVirtualHostNameToFolderMapping(FaceView.VirtualHost, folder, CoreWebView2HostResourceAccessKind.Deny);
            core.NewWindowRequested += (_, a) => a.Handled = true;
            core.NavigationStarting += (_, a) =>
            {
                if (!a.Uri.StartsWith($"https://{FaceView.VirtualHost}/", StringComparison.OrdinalIgnoreCase)) a.Cancel = true;
            };
            core.WebMessageReceived += async (_, a) =>
            {
                try { await OnMessage(a.TryGetWebMessageAsString()); }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
            };
            _web = web;
            core.Navigate($"https://{FaceView.VirtualHost}/companion.html");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // No WebView2 runtime: nothing to show; the window stays closed.
            if (!IsDisposed) BeginInvoke(Hide);
        }
    }

    private void Js(string script)
    {
        if (_ready && _web?.CoreWebView2 is not null && !IsDisposed) _ = _web.CoreWebView2.ExecuteScriptAsync(script);
    }

    private static string Q(string s) => JsonSerializer.Serialize(s);

    private void Mood(string mood)
    {
        if (_mood != mood)
        {
            _mood = mood;
            Js($"setMood({Q(mood)})");
        }
        _g.Hub.Set(mood);
    }

    private void ApplyMode()
    {
        Js($"companion.mode({Q(!On ? "off" : _private ? "private" : "on")})");
        if (!On || _private) Js("companion.heads('')");
        Mood(Idle);
    }

    // When only the face is showing, the window is shaped to an ellipse around it, so clicks on the
    // empty part of the window reach what is under it. CSS pixels from the page, in device pixels here.
    private (double X, double W, double H, double Below)? _hit;

    private void ShapeToHit()
    {
        if (_hit is not { } r || _web is null) { Region = null; return; }
        var k = Math.Max(96, DeviceDpi) / 96.0;
        var w = (int)(r.W * k);
        var h = (int)(r.H * k);
        var x = (int)(r.X * k);
        var y = Height - (int)(r.Below * k) - h;
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        path.AddEllipse(x, y, w, h);
        Region = new Region(path);
    }

    private async Task OnMessage(string? raw)
    {
        if (raw is null) return;
        var m = JsonNode.Parse(raw);
        switch ((string?)m?["t"])
        {
            case "ready":
                _ready = true;
                _gaze.Start();
                _themeTick.Start();
                _watch.Start();
                ApplyMode();
                if (Visible && _summoned) Js("companion.openAsk()");
                break;
            case "drag":
                ReleaseCapture();
                SendMessage(Handle, 0xA1, 2, 0);   // WM_NCLBUTTONDOWN, HTCAPTION: the window follows the pointer
                break;
            case "close": Hide(); Dismissed?.Invoke(); break;
            case "focus": Activate(); break;
            case "hit":
                _hit = (bool?)m?["all"] == true ? null : ((double?)m?["x"] ?? 0, (double?)m?["w"] ?? 0, (double?)m?["h"] ?? 0, (double?)m?["below"] ?? 0);
                ShapeToHit();
                break;
            case "size":
                // The window is exactly as tall as the page needs; it grows upward from the face.
                if ((int?)m?["h"] is { } h)
                {
                    h = Math.Clamp(h, 120, 700);
                    var bottom = Bottom;
                    Height = h;
                    Top = bottom - h;
                    ShapeToHit();
                    var area = Screen.FromControl(this).WorkingArea;
                    if (Top < area.Top) Top = area.Top;
                }
                break;
            case "private": SetPrivate(!_private); break;
            case "turnon":
                await AgentActions.SetConsent(_g, PcCategory.ScreenCompanion, true);
                break;
            case "look": await Look(null, false); break;
            case "ask": await Look(((string?)m?["q"])?.Trim(), false); break;
            case "do":
                var q = ((string?)m?["q"])?.Trim();
                await Look(string.IsNullOrEmpty(q) ? null : q, true);
                break;
            case "run": await RunPlan(); break;
            case "stop": _run?.Cancel(); break;
            case "open":
                // Only the search links this window made.
                if (((string?)m?["url"]) is { } url && url.StartsWith("https://www.bing.com/search?q=", StringComparison.Ordinal))
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
                break;
        }
    }

    // ---- State ----

    private void OnVisible()
    {
        if (!Visible)
        {
            _run?.Cancel();
            _g.Hub.Set("idle");
            return;
        }
        if (_ready) { ApplyMode(); if (_summoned) Js("companion.openAsk()"); }
    }

    private void OnConsent()
    {
        if (!IsHandleCreated || IsDisposed) return;
        BeginInvoke(() =>
        {
            if (!On) { _run?.Cancel(); if (!_summoned) Hide(); }
            ApplyMode();
        });
    }

    private void SetPrivate(bool on)
    {
        _run?.Cancel();
        _private = on;
        ApplyMode();
        Chime.Play(on ? ChimeKind.Soft : ChimeKind.Tap);
    }

    private void FollowCursor()
    {
        if (!_ready || _web?.CoreWebView2 is null || !Visible || IsDisposed) return;
        var screen = Cursor.Position;
        if (screen == _lastCursor) return;
        _lastCursor = screen;
        var p = _web.PointToClient(screen);
        var scale = 96.0 / Math.Max(96, _web.DeviceDpi);   // the page works in CSS pixels
        var inv = CultureInfo.InvariantCulture;
        _ = _web.CoreWebView2.ExecuteScriptAsync($"movePointer({(p.X * scale).ToString(inv)},{(p.Y * scale).ToString(inv)})");
    }

    /// <summary>
    /// Only remembers which window the user was last working in, so Look and Ask know what "this"
    /// is. It reads nothing and says nothing by itself: the companion speaks up unasked only when a
    /// plan item is about to start (the line above the face).
    /// </summary>
    private void Watch()
    {
        if (!Visible || !On || _private) return;
        RefreshHeads();
        var fg = WindowReader.Foreground();
        if (fg != Handle && fg != IntPtr.Zero) _work = fg;
    }

    private string _lastHeads = "\0";

    /// <summary>The plan's next thing, under the face; it counts down as the time gets near.</summary>
    private void RefreshHeads()
    {
        var h = Insight.Heads(_day, DateTime.Now);
        var key = h + (Insight.Soon(_day, DateTime.Now) ? "!" : "");
        if (key == _lastHeads) return;
        PushHeads(h);
        SpeakNudge(h);
    }

    private string _spokenFor = "";

    /// <summary>The one unprompted thing: when a plan item is about to start, say so once, aloud.</summary>
    private void SpeakNudge(string heads)
    {
        if (heads.Length == 0 || !On || _private || !Insight.Soon(_day, DateTime.Now)) return;
        var next = _day.Where(i => i.End > DateTime.Now && i.State != "skipped").OrderBy(i => i.Start).FirstOrDefault();
        if (next is null) return;
        var id = $"{next.Start:O}|{next.Label}";
        if (id == _spokenFor) return;
        _spokenFor = id;
        Speaker.Say(heads);
    }

    private void PushHeads(string h)
    {
        _lastHeads = h + (Insight.Soon(_day, DateTime.Now) ? "!" : "");
        Js($"companion.heads({Q(h)},{(Insight.Soon(_day, DateTime.Now) ? "true" : "false")})");
    }

    /// <summary>
    /// Looks at what is on screen around the window and tells the page whether it is light or dark,
    /// so the face and its lines are drawn in a colour that shows against it on any window or monitor.
    /// It changes only past a margin, so it does not flicker on a mid-grey.
    /// </summary>
    private void UpdateTheme()
    {
        if (!_ready || !Visible || _private || IsDisposed) return;
        try
        {
            var area = Screen.FromControl(this).Bounds;
            var strips = new List<Rectangle>
            {
                new(Left - 36, Top, 32, Height), new(Right + 4, Top, 32, Height),
                new(Left, Top - 36, Width, 32), new(Left, Bottom + 4, Width, 32),
            };
            double sum = 0;
            var n = 0;
            foreach (var r in strips)
            {
                var c = Rectangle.Intersect(r, area);
                if (c.Width < 8 || c.Height < 8) continue;
                using var bmp = new Bitmap(c.Width, c.Height);
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(c.Location, Point.Empty, c.Size);
                for (var y = 0; y < bmp.Height; y += 7)
                    for (var x = 0; x < bmp.Width; x += 7) { var p = bmp.GetPixel(x, y); sum += 0.299 * p.R + 0.587 * p.G + 0.114 * p.B; n++; }
            }
            if (n == 0) return;
            var lum = sum / n;
            var theme = _theme == "light" ? (lum < 120 ? "dark" : "light") : (lum > 165 ? "light" : "dark");
            if (theme == _theme) return;
            _theme = theme;
            Js($"companion.theme({Q(theme)})");
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException or InvalidOperationException) { }
    }

    private async Task EnsureData()
    {
        if (DateTimeOffset.UtcNow - _dataAt < TimeSpan.FromSeconds(90)) return;
        _dataAt = DateTimeOffset.UtcNow;
        try
        {
            var day = DashboardData.Today(_g);
            var tasks = DashboardData.Tasks(_g);
            _day = await day;
            _tasks = await tasks;
            _brief = (await DashboardData.Brief(_g, _day)).Morning;
        }
        catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { }
    }

    // ---- Looking and answering ----

    /// <summary>Only ever started by the user (Look, Ask or Do it): nothing here runs by itself.</summary>
    private async Task Look(string? question, bool doIt)
    {
        if (_busy || _private || !On || !_ready) return;
        var hwnd = _work;
        _busy = true;
        _calm.Stop();
        Mood("listening");
        try
        {
            var w = hwnd == IntPtr.Zero ? null : await Task.Run(() => WindowReader.Read(hwnd));
            await EnsureData();
            RefreshHeads();
            // What they have just been doing and usually do next, from the app use kept on this PC.
            var habits = _g.Consent.IsEnabled(PcCategory.ActiveWindow)
                ? await Task.Run(() => Habits.Compute(Habits.Load(_g.Db, DateTimeOffset.UtcNow), DateTimeOffset.UtcNow, w?.App, TimeZoneInfo.Local))
                : HabitView.Empty;
            Mood("thinking");

            CompanionReply reply;
            Session? session = null;
            if (question is not null && !doIt && Insight.Intent(question, _day, _tasks, _brief) is { } intent)
                reply = intent;
            else
            {
                CompanionReply? online = null;
                var failure = "";
                if (w is not null)
                {
                    try
                    {
                        session = await _g.Sync.FreshSession();
                        if (session is not null)
                        {
                            // One small picture of this one window, for the vision model: only because the user asked,
                            // and never of a window with a password field showing.
                            var picture = w.HasPassword ? null : await Task.Run(() => WindowShot.Capture(w.Handle));
                            online = await Online(session, w, question, doIt, picture, habits);
                        }
                    }
                    catch (ApiException e) when (e.Code == 403) { failure = "Off"; }
                    catch (ApiException) { failure = "Not set up"; }
                    catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException) { failure = "Offline"; }
                }
                reply = online
                    ?? (doIt ? new CompanionReply(w is null ? "Not this window" : failure.Length > 0 ? failure : "Not available", Insight.Heads(_day, DateTime.Now), [], [], [], false)
                    : question is not null ? Insight.Searches(question, w, _day)
                    : w is not null ? WithHabits(Insight.Read(w, _day), habits)
                    : new CompanionReply("", Insight.Heads(_day, DateTime.Now), [], [], [], false));
            }
            Present(reply, w, session);
            Chime.Play(reply.Plan.Count > 0 ? ChimeKind.Prompt : ChimeKind.Tap);
        }
        finally
        {
            _busy = false;
            if (_mood is "listening" or "thinking") Mood(Idle);
        }
    }

    /// <summary>The online model's help for this window, or null when it has nothing.</summary>
    private async Task<CompanionReply?> Online(Session s, WindowText w, string? question, bool doIt, string? picture, HabitView habits)
    {
        var body = new JsonObject
        {
            ["app"] = w.App, ["title"] = w.Title, ["text"] = w.Text, ["mode"] = doIt ? "do" : "look",
            ["today"] = string.Join("\n", _day.Where(i => i.End > DateTime.Now && i.State != "skipped").Take(6).Select(i => $"{i.Start:HH:mm}-{i.End:HH:mm} {i.Label}")),
        };
        if (question is not null) body["ask"] = question;
        if (picture is not null) body["image"] = picture;
        if (Habits.Prompt(habits) is { Length: > 0 } hp) body["habits"] = hp;
        var r = await _g.Api.CallFunction(s, "companion", body);
        if (r is null) return null;
        var plan = (r["plan"]?.AsArray() ?? [])
            .Select(p => new PlanStep(p?["kind"]?.ToString() ?? "", p?["target"]?.ToString() ?? "", p?["value"]?.ToString()))
            .Where(p => StepRunner.Kinds.Contains(p.Kind) && p.Target.Length > 0).ToList();
        return new CompanionReply(
            r["doing"]?.ToString() ?? "",
            Insight.Heads(_day, DateTime.Now),
            (r["steps"]?.AsArray() ?? []).Select(x => x?.ToString() ?? "").Where(x => x.Length > 0).ToList(),
            (r["searches"]?.AsArray() ?? []).Select(x => x?.ToString() ?? "").Where(x => x.Length > 0).Select(Insight.Search).ToList(),
            doIt ? plan : [], true);
    }

    private static CompanionReply WithHabits(CompanionReply r, HabitView h) =>
        Habits.Lines(h) is { Count: > 0 } extra ? r with { Steps = [.. r.Steps, .. extra] } : r;

    private static string Describe(PlanStep p) => p.Kind switch
    {
        "invoke" => $"Press {p.Target}",
        "set_value" => $"{p.Target}: {p.Value}",
        "focus" => $"Go to {p.Target}",
        _ => $"Open {(Uri.TryCreate(p.Target, UriKind.Absolute, out var u) ? u.Host : p.Target)}",
    };

    private void Present(CompanionReply r, WindowText? w, Session? s)
    {
        _plan = r.Plan;
        _planWindow = w;
        _planSession = s;
        var json = JsonSerializer.Serialize(new
        {
            doing = r.Doing,
            steps = r.Steps,
            links = r.Links.Select(l => new { text = l.Text, url = l.Url }),
            plan = r.Plan.Select(Describe),
            online = r.Online,
        });
        Js($"companion.show({json},true)");
        _lastHeads = r.Heads;
        PushHeads(r.Heads);
        var has = r.Steps.Count > 0 || r.Links.Count > 0 || r.Plan.Count > 0;
        Mood(has ? "suggesting" : Idle);
        if (has) { Js("play('hop')"); _calm.Start(); }
    }

    // ---- Doing ----

    private async Task RunPlan()
    {
        if (_planWindow is null || _planSession is null || _plan.Count == 0 || _run is not null) return;
        var w = _planWindow;
        var s = _planSession;
        var plan = _plan;
        _run = new CancellationTokenSource();
        var token = _run.Token;
        Mood("thinking");
        var done = await StepRunner.Run(w.Handle, plan, token, i => BeginInvoke(() => Js($"companion.progress({i})")));
        var outcome = done == plan.Count ? "executed" : token.IsCancellationRequested ? "cancelled" : "failed";
        Chime.Play(outcome == "executed" ? ChimeKind.Done : ChimeKind.Soft);
        Js($"companion.ended({Q(outcome == "executed" ? "Done" : outcome == "cancelled" ? "Stopped" : $"Stopped at step {done + 1}")})");
        Mood(outcome == "executed" ? "happy" : outcome == "cancelled" ? Idle : "concerned");
        if (outcome == "executed") Js("play('hop')");
        _calm.Start();
        try
        {
            await _g.Api.Upsert(s, "action_log", "id", [new JsonObject
            {
                ["id"] = Guid.NewGuid().ToString(),
                ["user_id"] = s.UserId,
                ["device_id"] = _g.Session.DeviceId,
                ["action"] = "companion_steps",
                ["level"] = "ask_first",
                ["outcome"] = outcome,
                ["at"] = DateTimeOffset.UtcNow.ToString("o"),
            }], ignoreDuplicates: true);
        }
        catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException) { }
        _run = null;
    }
}
