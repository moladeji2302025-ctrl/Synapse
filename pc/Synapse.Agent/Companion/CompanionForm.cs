using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Synapse.Agent.Act;
using Synapse.Agent.Core;
using Synapse.Agent.Net;
using Synapse.Agent.Ui;

namespace Synapse.Agent.Companion;

/// <summary>
/// The screen companion: a small card at the side of the screen, with an orb that is always
/// moving (it breathes at rest, looks while reading, swirls while thinking, and greys out when
/// Private). Look reads the window the user was last working in (as text) and shows what they
/// are doing, next steps and searches; Ask sends a question with it; Do it asks for a plan,
/// shows it, and runs it only on Run, with Stop always at hand. Works only while the Screen
/// companion switch is on; Private stops all reading at once. Every run is logged.
/// </summary>
public sealed class CompanionForm : Form
{
    private enum Mood { Idle, Looking, Thinking, Private }

    private readonly AgentGraph _g;
    private readonly System.Windows.Forms.Timer _frame = new() { Interval = 30 };
    private readonly System.Windows.Forms.Timer _watch = new() { Interval = 2000 };
    private readonly Panel _orb = new() { Size = new Size(44, 44), Margin = new Padding(0) };
    private readonly FlowLayoutPanel _body = new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
        Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(16, 4, 12, 8),
    };
    private readonly TextBox _ask = new()
    {
        PlaceholderText = "Ask", BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI Variable Text", 10.5f),
        Dock = DockStyle.Fill,
    };
    private readonly SoftButton _private;
    private Mood _mood = Mood.Idle;
    private double _t;
    private double _squash;             // follow-through after a mood change
    private IntPtr _work;               // the last window the user worked in that is not ours
    private IntPtr _seen;
    private DateTimeOffset _seenAt = DateTimeOffset.MinValue;
    private DateTimeOffset _lastLook = DateTimeOffset.MinValue;
    private CancellationTokenSource? _run;
    private bool _busy;

    public CompanionForm(AgentGraph g)
    {
        _g = g;
        Text = "Companion";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.White;
        Font = new Font("Segoe UI Variable Text", 10f);
        Size = new Size(340, 480);
        var area = Screen.PrimaryScreen!.WorkingArea;
        Location = new Point(area.Right - Width - 16, area.Top + (area.Height - Height) / 2);

        var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 64, Padding = new Padding(14, 10, 10, 0), BackColor = Color.White, WrapContents = false };
        _orb.Paint += PaintOrb;
        var look = SettingsForm.Pill("Look", main: true);
        look.Click += async (_, _) => await Look(null, doIt: false);
        var doIt = SettingsForm.Pill("Do it");
        doIt.Click += async (_, _) => await Look(_ask.Text.Trim().Length > 0 ? _ask.Text.Trim() : null, doIt: true);
        _private = SettingsForm.Pill("Private");
        _private.Click += (_, _) => SetPrivate(_mood != Mood.Private);
        var close = SettingsForm.Pill("×");
        close.Width = 36;
        close.Click += (_, _) => Hide();
        foreach (var b in new[] { look, doIt, _private, close }) b.Margin = new Padding(6, 4, 0, 0);
        top.Controls.AddRange([_orb, look, doIt, _private, close]);

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(14, 6, 14, 10), BackColor = Color.White };
        bottom.Controls.Add(_ask);
        _ask.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || _ask.Text.Trim().Length == 0) return;
            e.SuppressKeyPress = true;
            var q = _ask.Text.Trim();
            _ask.Clear();
            await Look(q, doIt: false);
        };

        Controls.Add(_body);
        Controls.Add(bottom);
        Controls.Add(top);

        _frame.Tick += (_, _) => { _t += 0.03; _squash *= 0.86; _orb.Invalidate(); };
        _frame.Start();
        _watch.Tick += async (_, _) => await Watch();
        _watch.Start();
        _g.Consent.Changed += OnConsent;
        FormClosed += (_, _) => { _g.Consent.Changed -= OnConsent; _frame.Dispose(); _watch.Dispose(); _run?.Cancel(); };
    }

    private bool On => _g.Consent.IsEnabled(PcCategory.ScreenCompanion);

    private void OnConsent()
    {
        if (IsHandleCreated && !On) BeginInvoke(() => { Stop(); Hide(); });
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var round = 2;
        try { DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int)); } catch (DllNotFoundException) { }
    }

    private void SetMood(Mood m)
    {
        if (m == _mood) return;
        _mood = m;
        _squash = 1;    // anticipation: a quick squash that settles
    }

    private void SetPrivate(bool on)
    {
        Stop();
        SetMood(on ? Mood.Private : Mood.Idle);
        _private.BackColor = on ? SettingsForm.Navy : SettingsForm.Soft;
        _private.ForeColor = on ? Color.White : SettingsForm.Ink;
        if (on) _body.Controls.Clear();
        Chime.Play(on ? ChimeKind.Soft : ChimeKind.Tap);
    }

    /// <summary>Keeps track of the window the user works in, and looks again when they settle in a new one.</summary>
    private async Task Watch()
    {
        if (!Visible || _mood == Mood.Private || !On) return;
        var fg = WindowReader.Foreground();
        if (fg == Handle || fg == IntPtr.Zero) return;
        if (fg != _seen) { _seen = fg; _seenAt = DateTimeOffset.UtcNow; return; }
        _work = fg;
        if (!_busy && fg != _lastLookedAt && DateTimeOffset.UtcNow - _seenAt > TimeSpan.FromSeconds(4) &&
            DateTimeOffset.UtcNow - _lastLook > TimeSpan.FromSeconds(45))
            await Look(null, doIt: false);
    }

    private IntPtr _lastLookedAt;

    private async Task Look(string? question, bool doIt)
    {
        if (_busy || _mood == Mood.Private || !On) return;
        var hwnd = _work != IntPtr.Zero ? _work : _seen;
        _busy = true;
        _lastLook = DateTimeOffset.UtcNow;
        _lastLookedAt = hwnd;
        SetMood(Mood.Looking);
        try
        {
            var w = await Task.Run(() => WindowReader.Read(hwnd));
            if (w is null) { ShowItems(Line("Not this window", muted: true)); return; }
            var s = await _g.Sync.FreshSession();
            if (s is null) return;
            SetMood(Mood.Thinking);
            var body = new JsonObject { ["app"] = w.App, ["title"] = w.Title, ["text"] = w.Text, ["mode"] = doIt ? "do" : "look" };
            if (question is not null) body["ask"] = question;
            var reply = await _g.Api.CallFunction(s, "companion", body);
            Render(reply, w, s, doIt);
            Chime.Play(doIt ? ChimeKind.Prompt : ChimeKind.Tap);
        }
        catch (ApiException e) { ShowItems(Line(e.Code == 403 ? "Off" : "Try again", muted: true)); }
        catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException) { ShowItems(Line("Offline", muted: true)); }
        finally
        {
            _busy = false;
            if (_mood != Mood.Private) SetMood(Mood.Idle);
        }
    }

    private void Render(JsonNode? r, WindowText w, Session s, bool doIt)
    {
        var items = new List<Control>();
        var doing = r?["doing"]?.ToString();
        if (!string.IsNullOrWhiteSpace(doing)) items.Add(Line(doing, bold: true));
        foreach (var step in r?["steps"]?.AsArray() ?? []) items.Add(Line("•  " + step));
        var searches = r?["searches"]?.AsArray() ?? [];
        foreach (var q in searches)
        {
            var text = q?.ToString() ?? "";
            var link = new LinkLabel
            {
                Text = text, AutoSize = true, MaximumSize = new Size(290, 0), Margin = new Padding(0, 6, 0, 0),
                LinkColor = Color.FromArgb(0x6D, 0x6F, 0xE0), ActiveLinkColor = SettingsForm.Navy, LinkBehavior = LinkBehavior.HoverUnderline,
            };
            link.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                "https://www.bing.com/search?q=" + Uri.EscapeDataString(text)) { UseShellExecute = true });
            items.Add(link);
        }
        var plan = (r?["plan"]?.AsArray() ?? [])
            .Select(p => new PlanStep(p?["kind"]?.ToString() ?? "", p?["target"]?.ToString() ?? "", p?["value"]?.ToString()))
            .Where(p => StepRunner.Kinds.Contains(p.Kind) && p.Target.Length > 0).ToList();
        if (doIt && plan.Count > 0)
        {
            items.Add(Line("", muted: true));
            for (var i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                var what = p.Kind switch
                {
                    "invoke" => $"Press {p.Target}",
                    "set_value" => $"{p.Target}: {p.Value}",
                    "focus" => $"Go to {p.Target}",
                    _ => $"Open {(Uri.TryCreate(p.Target, UriKind.Absolute, out var u) ? u.Host : p.Target)}",
                };
                items.Add(Line($"{i + 1}.  {what}"));
            }
            var run = SettingsForm.Pill("Run", main: true);
            var stop = SettingsForm.Pill("Stop");
            stop.Enabled = false;
            run.Click += async (_, _) =>
            {
                run.Enabled = false;
                stop.Enabled = true;
                await RunPlan(w, plan, s);
                stop.Enabled = false;
            };
            stop.Click += (_, _) => Stop();
            var row = new FlowLayoutPanel { AutoSize = true, BackColor = Color.White, Margin = new Padding(0, 8, 0, 0) };
            row.Controls.AddRange([run, stop]);
            items.Add(row);
        }
        ShowItems([.. items]);
    }

    private async Task RunPlan(WindowText w, List<PlanStep> plan, Session s)
    {
        _run = new CancellationTokenSource();
        SetMood(Mood.Thinking);
        var done = await StepRunner.Run(w.Handle, plan, _run.Token);
        var outcome = done == plan.Count ? "executed" : _run.IsCancellationRequested ? "cancelled" : "failed";
        Chime.Play(outcome == "executed" ? ChimeKind.Done : ChimeKind.Soft);
        SetMood(Mood.Idle);
        _body.Controls.Add(Line(outcome == "executed" ? "Done" : outcome == "cancelled" ? "Stopped" : $"Stopped at step {done + 1}", muted: true));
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

    private void Stop() => _run?.Cancel();

    private void ShowItems(params Control[] items)
    {
        _body.SuspendLayout();
        _body.Controls.Clear();
        _body.Controls.AddRange(items);
        _body.ResumeLayout();
    }

    private static Label Line(string text, bool bold = false, bool muted = false) => new()
    {
        Text = text, AutoSize = true, MaximumSize = new Size(296, 0), Margin = new Padding(0, bold ? 2 : 6, 0, 0),
        Font = new Font("Segoe UI Variable Text", bold ? 11f : 10f, bold ? FontStyle.Bold : FontStyle.Regular),
        ForeColor = muted ? SettingsForm.Muted : SettingsForm.Ink,
    };

    /// <summary>
    /// The orb: one restrained palette per mood. Breathes with a slow in-and-out (sine) at rest;
    /// a highlight travels an arc while looking; a faster swirl while thinking; grey and still-ish
    /// when Private. A mood change squashes it and lets it settle (anticipation, follow-through).
    /// </summary>
    private void PaintOrb(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);
        var (a, b) = _mood switch
        {
            Mood.Looking => (Color.FromArgb(0x5E, 0xB8, 0xB0), Color.FromArgb(0xD6, 0xF1, 0xEE)),
            Mood.Thinking => (Color.FromArgb(0x4B, 0x4D, 0xC8), Color.FromArgb(0xC9, 0xCA, 0xF7)),
            Mood.Private => (Color.FromArgb(0x9A, 0x9D, 0xAE), Color.FromArgb(0xE6, 0xE7, 0xEE)),
            _ => (Color.FromArgb(0x6D, 0x6F, 0xE0), Color.FromArgb(0xE3, 0xE2, 0xFC)),
        };
        var speed = _mood switch { Mood.Thinking => 3.2, Mood.Looking => 1.8, Mood.Private => 0.4, _ => 1.0 };
        var breath = 1 + 0.05 * Math.Sin(_t * speed * 2);
        var sx = breath * (1 + 0.14 * _squash);
        var sy = breath * (1 - 0.12 * _squash);
        var r = 16.0;
        var cx = _orb.Width / 2.0;
        var cy = _orb.Height / 2.0;
        var rect = new RectangleF((float)(cx - r * sx), (float)(cy - r * sy), (float)(2 * r * sx), (float)(2 * r * sy));
        using var path = new GraphicsPath();
        path.AddEllipse(rect);
        using var brush = new PathGradientBrush(path)
        {
            CenterColor = b,
            SurroundColors = [a],
            CenterPoint = new PointF(
                (float)(cx + r * 0.45 * Math.Cos(_t * speed)),
                (float)(cy - r * 0.35 + r * 0.25 * Math.Sin(_t * speed))),
        };
        g.FillPath(brush, path);
    }
}
