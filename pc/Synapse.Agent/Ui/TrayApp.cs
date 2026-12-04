using System.Drawing.Drawing2D;
using Synapse.Agent.Companion;
using Synapse.Agent.Core;

namespace Synapse.Agent.Ui;

/// <summary>
/// The tray icon. Its filled form shows while recording (signed in with any category on), its
/// outline form otherwise, so recording is always visible.
/// </summary>
public sealed class TrayApp : ApplicationContext
{
    private readonly AgentGraph _g;
    private readonly NotifyIcon _icon;
    private readonly Icon _on = Draw(filled: true);
    private readonly Icon _off = Draw(filled: false);
    private SettingsForm? _settings;
    private CompanionForm? _companion;
    private readonly ToolStripMenuItem _companionItem;
    private readonly HotKey _hotKey = new();
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private bool _dismissed;

    public TrayApp(AgentGraph g)
    {
        _g = g;
        var menu = new ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => Open());
        _companionItem = new ToolStripMenuItem("Companion", null, (_, _) => OpenCompanion());
        menu.Items.Add(_companionItem);
        menu.Items.Add("Upload now", null, async (_, _) => await _g.UploadNow());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => Quit());

        _icon = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        _icon.DoubleClick += (_, _) => Open();
        _g.Consent.Changed += Refresh;
        _g.Session.Changed += Refresh;
        _g.Hub.OpenWindow = () => OpenCompanion();
        _hotKey.Pressed += ToggleCompanion;
        Refresh();

        if (_g.Session.Current is null || !_g.Consent.Onboarded) Open();
    }

    private void Refresh()
    {
        var recording = _g.Recording;
        _icon.Icon = recording ? _on : _off;
        _icon.Text = recording ? "Synapse · Recording" : "Synapse";
        _companionItem.Visible = _g.Session.Current is not null;
        _ui?.Post(_ => EnsureCompanion(), null);
    }

    internal void Open()
    {
        if (_settings is { IsDisposed: false })
        {
            _settings.Activate();
            return;
        }
        _settings = new SettingsForm(_g);
        _settings.Show();
    }

    private CompanionForm CompanionWindow()
    {
        if (_companion is not { IsDisposed: false })
        {
            _companion = new CompanionForm(_g);
            _companion.Dismissed += () => _dismissed = true;
        }
        return _companion;
    }

    /// <summary>With the screen companion on, its face hovers on the screen (just the face) until the user closes it.</summary>
    private void EnsureCompanion()
    {
        if (_dismissed || _g.Session.Current is null || !_g.Consent.IsEnabled(PcCategory.ScreenCompanion)) return;
        var c = CompanionWindow();
        if (!c.Visible) c.Rest();
    }

    /// <summary>The user asked for it: the question box comes up (or the Turn on button, if it is off).</summary>
    private void OpenCompanion()
    {
        if (_g.Session.Current is null) return;
        _dismissed = false;
        CompanionWindow().Summon();
    }

    private void ToggleCompanion()
    {
        OpenCompanion();
    }

    private void Quit()
    {
        _icon.Visible = false;
        ExitThread();
    }

    /// <summary>A small round mark, drawn rather than shipped, filled when recording.</summary>
    private static Icon Draw(bool filled)
    {
        using var bmp = new Bitmap(32, 32);
        using (var gr = Graphics.FromImage(bmp))
        {
            gr.SmoothingMode = SmoothingMode.AntiAlias;
            var color = Color.FromArgb(0x5B, 0x6C, 0xF0);
            if (filled)
            {
                using var b = new SolidBrush(color);
                gr.FillEllipse(b, 4, 4, 24, 24);
            }
            else
            {
                using var p = new Pen(color, 3);
                gr.DrawEllipse(p, 5, 5, 22, 22);
            }
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _icon.Dispose();
            _hotKey.Dispose();
            _settings?.Dispose();
            _companion?.Dispose();
        }
        base.Dispose(disposing);
    }
}
