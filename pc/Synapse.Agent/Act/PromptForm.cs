using System.Runtime.InteropServices;
using System.Speech.Synthesis;

namespace Synapse.Agent.Act;

public enum PromptAnswer { Yes, No, Timeout }

/// <summary>
/// The small corner card shown before a PC action: "Mute this PC?" with Yes / Not now (suggest,
/// ask first), or "Mute this PC" / "In 30 seconds" with Cancel (always). Soft and quiet: white
/// with Windows 11 rounded corners, a navy pill for the main button. It rises a few pixels and
/// fades in (slow out), and fades away when answered. A soft chime marks it, and it is spoken
/// with the PC's own speech engine, except quiet suggestions.
/// </summary>
public sealed class PromptForm : Form
{
    private static readonly Color Ink = Color.FromArgb(0x17, 0x1A, 0x2B);
    private static readonly Color Muted = Color.FromArgb(0x8D, 0x91, 0xA7);
    private static readonly Color Navy = Color.FromArgb(0x1C, 0x20, 0x33);
    private static readonly Color Soft = Color.FromArgb(0xF1, 0xF1, 0xF8);

    private readonly TaskCompletionSource<PromptAnswer> _done = new();
    private readonly System.Windows.Forms.Timer _timer = new();
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private int _restY;
    private bool _closing;

    private PromptForm(string title, string? subtitle, (string Text, PromptAnswer Answer)[] buttons,
        int timeoutMs, PromptAnswer onTimeout)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.White;
        Font = new Font("Segoe UI Variable Text", 10f, GraphicsUnit.Point);
        Size = new Size(360, subtitle is null ? 112 : 132);
        Padding = new Padding(20);
        Opacity = 0;
        var area = Screen.PrimaryScreen!.WorkingArea;
        _restY = area.Bottom - Height - 20;
        Location = new Point(area.Right - Width - 20, _restY + 14);

        Controls.Add(new Label { Text = title, Font = new Font("Segoe UI Variable Display", 12f, FontStyle.Bold), ForeColor = Ink, AutoSize = true, Location = new Point(20, 16), BackColor = Color.Transparent });
        if (subtitle is not null)
            Controls.Add(new Label { Text = subtitle, AutoSize = true, ForeColor = Muted, Location = new Point(20, 44), BackColor = Color.Transparent });

        var x = 20;
        var y = Height - 52;
        var first = true;
        foreach (var (text, answer) in buttons)
        {
            var b = new Button
            {
                Text = text, AutoSize = false, Size = new Size(Math.Max(92, TextRenderer.MeasureText(text, Font).Width + 36), 34),
                Location = new Point(x, y), FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                BackColor = first ? Navy : Soft, ForeColor = first ? Color.White : Ink,
                Font = new Font(Font, FontStyle.Bold),
            };
            b.FlatAppearance.BorderSize = 0;
            b.Region = Pill(b.Size);
            b.Click += (_, _) => Finish(answer);
            Controls.Add(b);
            x += b.Width + 8;
            first = false;
        }

        _timer.Interval = timeoutMs;
        _timer.Tick += (_, _) => Finish(onTimeout);
        _anim.Tick += (_, _) => Step();
    }

    private static Region Pill(Size s)
    {
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        var d = s.Height;
        path.AddArc(0, 0, d, d, 90, 180);
        path.AddArc(s.Width - d, 0, d, d, 270, 180);
        path.CloseFigure();
        return new Region(path);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        // Windows 11 rounded corners and its soft window shadow.
        var round = 2; // DWMWCP_ROUND
        try { DwmSetWindowAttribute(Handle, 33, ref round, sizeof(int)); } catch (DllNotFoundException) { }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _anim.Start();
        _timer.Start();
    }

    // Slow-out ease: each frame closes a fraction of the remaining distance.
    private void Step()
    {
        if (_closing)
        {
            Opacity = Math.Max(0, Opacity - 0.12);
            Top += 1;
            if (Opacity <= 0) { _anim.Stop(); Close(); }
            return;
        }
        Opacity = Math.Min(1, Opacity + (1 - Opacity) * 0.22 + 0.02);
        Top -= Math.Max(1, (Top - _restY) / 5);
        if (Top <= _restY && Opacity >= 1) { Top = _restY; _anim.Stop(); }
    }

    private void Finish(PromptAnswer a)
    {
        if (!_done.TrySetResult(a)) return;
        _timer.Stop();
        if (a == PromptAnswer.No) Chime.Play(ChimeKind.Soft);
        _closing = true;
        _anim.Start();
    }

    /// <summary>Suggest or ask first: Yes acts; Not now, or no answer in 2 minutes, does not.</summary>
    public static Task<PromptAnswer> Ask(string title, bool speak) =>
        Show(new PromptForm(title + "?", null, [("Yes", PromptAnswer.Yes), ("Not now", PromptAnswer.No)], 120_000, PromptAnswer.Timeout),
            speak ? title + "?" : null, speak ? ChimeKind.Prompt : ChimeKind.Tap);

    /// <summary>Always: announced; acts after 30 seconds (Timeout) unless cancelled (No).</summary>
    public static Task<PromptAnswer> Announce(string title) =>
        Show(new PromptForm(title, "In 30 seconds", [("Cancel", PromptAnswer.No)], 30_000, PromptAnswer.Timeout),
            title + " in 30 seconds", ChimeKind.Prompt);

    private static Task<PromptAnswer> Show(PromptForm f, string? speech, ChimeKind chime)
    {
        f.Show();
        Chime.Play(chime);
        if (speech is not null) Speak(speech);
        return f._done.Task;
    }

    /// <summary>Prompts are windows, so they are created on the UI thread.</summary>
    public static Task<PromptAnswer> On(SynchronizationContext ui, Func<Task<PromptAnswer>> show)
    {
        var tcs = new TaskCompletionSource<PromptAnswer>();
        ui.Post(async _ =>
        {
            try { tcs.SetResult(await show()); }
            catch (Exception e) { tcs.SetException(e); }
        }, null);
        return tcs.Task;
    }

    private static readonly Lazy<SpeechSynthesizer> Voice = new(() => new SpeechSynthesizer());

    private static void Speak(string text)
    {
        try { Voice.Value.SpeakAsync(text); }
        catch (Exception e) when (e is InvalidOperationException or PlatformNotSupportedException) { }
    }
}
