using System.Drawing.Drawing2D;
using Microsoft.Win32;
using Synapse.Agent.Act;
using Synapse.Agent.Core;
using Synapse.Agent.Net;

namespace Synapse.Agent.Ui;

/// <summary>
/// The agent's one window: sign-in when signed out; otherwise the recording switches, upload
/// state, start with Windows, chimes, export, delete and sign out. Plain labels only. Soft and
/// quiet, as on the web and the phone: a pale lavender ground, white rounded cards, pill buttons
/// with a navy main action, and a short fade in when it opens.
/// </summary>
public sealed class SettingsForm : Form
{
    internal static readonly Color Ground = Color.FromArgb(0xF3, 0xF3, 0xFA);
    internal static readonly Color Ink = Color.FromArgb(0x17, 0x1A, 0x2B);
    internal static readonly Color Muted = Color.FromArgb(0x8D, 0x91, 0xA7);
    internal static readonly Color Navy = Color.FromArgb(0x1C, 0x20, 0x33);
    internal static readonly Color Soft = Color.FromArgb(0xEC, 0xEB, 0xFD);
    internal static readonly Color Danger = Color.FromArgb(0xC2, 0x41, 0x4B);
    private const int Inner = 348;

    private readonly AgentGraph _g;
    private readonly FlowLayoutPanel _body = new()
    {
        Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
        AutoScroll = true, Padding = new Padding(18), BackColor = Ground,
    };
    private readonly System.Windows.Forms.Timer _fade = new() { Interval = 15 };

    public SettingsForm(AgentGraph g)
    {
        _g = g;
        Text = "Synapse";
        Width = 440;
        Height = 680;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI Variable Text", 10f);
        BackColor = Ground;
        ForeColor = Ink;
        Opacity = 0;
        Controls.Add(_body);
        _fade.Tick += (_, _) =>
        {
            Opacity = Math.Min(1, Opacity + (1 - Opacity) * 0.25 + 0.03);
            if (Opacity >= 1) _fade.Stop();
        };
        Shown += (_, _) => _fade.Start();
        _g.Uploaded += OnUploaded;
        FormClosed += (_, _) => { _g.Uploaded -= OnUploaded; _fade.Dispose(); };
        Build();
    }

    private void OnUploaded()
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(Build);
    }

    private void Build()
    {
        _body.SuspendLayout();
        _body.Controls.Clear();
        if (_g.Session.Current is null) BuildSignIn();
        else BuildMain();
        _body.ResumeLayout();
    }

    private static Label Title(string text) => new()
    {
        Text = text, AutoSize = true, Font = new Font("Segoe UI Variable Display", 17f, FontStyle.Bold),
        ForeColor = Ink, Margin = new Padding(4, 0, 0, 12),
    };

    private static Label Section(string text) => new()
    {
        Text = text.ToUpperInvariant(), AutoSize = true, Font = new Font("Segoe UI Variable Text", 8.5f, FontStyle.Bold),
        ForeColor = Muted, Margin = new Padding(0, 0, 0, 8),
    };

    internal static GraphicsPath Round(Rectangle r, int radius)
    {
        var d = Math.Max(1, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    /// <summary>A white rounded card holding a column of controls.</summary>
    private static FlowLayoutPanel Card(params Control[] children)
    {
        var card = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            BackColor = Color.White, Padding = new Padding(16, 14, 16, 14), Margin = new Padding(0, 0, 0, 12),
            MinimumSize = new Size(Inner + 32, 0),
        };
        card.Controls.AddRange(children);
        card.SizeChanged += (_, _) => card.Region = new Region(Round(new Rectangle(Point.Empty, card.Size), 18));
        return card;
    }

    /// <summary>A pill button: navy for the main action, soft lavender otherwise.</summary>
    internal static Button Pill(string text, bool main = false, bool danger = false, int width = 0)
    {
        var font = new Font("Segoe UI Variable Text", 10f, FontStyle.Bold);
        var b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Height = 36, Font = font,
            Width = width > 0 ? width : TextRenderer.MeasureText(text, font).Width + 40,
            BackColor = main ? Navy : Soft, ForeColor = main ? Color.White : danger ? Danger : Ink,
            Margin = new Padding(0, 6, 8, 0),
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = main ? Color.FromArgb(0x2C, 0x31, 0x4A) : Color.FromArgb(0xE0, 0xDF, 0xFB);
        b.Region = new Region(Round(new Rectangle(Point.Empty, b.Size), b.Height / 2));
        b.SizeChanged += (_, _) => b.Region = new Region(Round(new Rectangle(Point.Empty, b.Size), b.Height / 2));
        b.Click += (_, _) => Chime.Play(ChimeKind.Tap);
        return b;
    }

    private static CheckBox Switch(string text, bool on) => new()
    {
        Text = text, Checked = on, AutoSize = true, Margin = new Padding(0, 5, 0, 5), ForeColor = Ink, Cursor = Cursors.Hand,
    };

    private static TextBox Field(string placeholder, bool secret = false) => new()
    {
        Width = Inner, PlaceholderText = placeholder, UseSystemPasswordChar = secret, BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(0, 4, 0, 6), Font = new Font("Segoe UI Variable Text", 11f),
    };

    private void BuildSignIn()
    {
        var email = Field("Email");
        var password = Field("Password", secret: true);
        var message = new Label { AutoSize = true, ForeColor = Danger, MaximumSize = new Size(Inner, 0) };
        var signIn = Pill("Sign in", main: true, width: Inner);
        var create = Pill("Create account", width: Inner);
        var google = Pill("Continue with Google", width: Inner);

        async Task Submit(bool newAccount, bool withGoogle = false)
        {
            if (!_g.Api.Configured)
            {
                message.Text = "Not configured";
                return;
            }
            signIn.Enabled = create.Enabled = google.Enabled = false;
            message.Text = "";
            try
            {
                Session? s;
                if (withGoogle)
                {
                    s = await GoogleSignIn.Run(_g.Api);
                    if (s is null) return; // closed or timed out
                    Activate();
                }
                else
                {
                    s = newAccount
                        ? await _g.Api.SignUp(email.Text.Trim(), password.Text)
                        : await _g.Api.SignIn(email.Text.Trim(), password.Text);
                }
                if (s is null)
                {
                    message.Text = "Check your email";
                    return;
                }
                password.Text = "";
                await AgentActions.OnSignedIn(_g, s);
                Chime.Play(ChimeKind.Done);
                Build();
            }
            catch (ApiException e)
            {
                message.Text = SupabaseApi.AuthError(e);
                Chime.Play(ChimeKind.Soft);
            }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException)
            {
                message.Text = e.Message;
                Chime.Play(ChimeKind.Soft);
            }
            finally
            {
                signIn.Enabled = create.Enabled = google.Enabled = true;
            }
        }

        signIn.Click += async (_, _) => await Submit(false);
        create.Click += async (_, _) => await Submit(true);
        google.Click += async (_, _) => await Submit(false, withGoogle: true);
        AcceptButton = signIn;
        _body.Controls.AddRange([Title("Synapse"), Card(email, password, message, signIn, create, google)]);
    }

    private void BuildMain()
    {
        _body.Controls.Add(Title("Synapse"));
        var recording = new List<Control> { Section("Recording") };
        foreach (var c in Enum.GetValues<PcCategory>())
        {
            var box = Switch(c.Label(), _g.Consent.IsEnabled(c));
            box.CheckedChanged += async (_, _) =>
            {
                Chime.Play(box.Checked ? ChimeKind.Tap : ChimeKind.Soft);
                await AgentActions.SetConsent(_g, c, box.Checked);
            };
            recording.Add(box);
        }
        _body.Controls.Add(Card([.. recording]));
        if (!_g.Consent.Onboarded) _g.Consent.Onboarded = true;

        var upload = Pill("Upload now");
        upload.Click += async (_, _) => await _g.UploadNow();
        _body.Controls.Add(Card(Section("Upload"),
            Row("Waiting", _g.Db.PendingCount().ToString()),
            Row("Last upload", _g.Session.LastUpload?.ToLocalTime().ToString("g") ?? "Never"),
            upload));

        var startup = Switch("Start with Windows", StartsWithWindows);
        startup.CheckedChanged += (_, _) => StartsWithWindows = startup.Checked;
        var chimes = Switch("Chimes", Chime.Enabled);
        chimes.CheckedChanged += (_, _) =>
        {
            Chime.Enabled = chimes.Checked;
            _g.Db.Put("chimes", chimes.Checked ? "on" : "off");
            if (chimes.Checked) Chime.Play(ChimeKind.Done);
        };
        _body.Controls.Add(Card(Section("This PC"), startup, chimes));
        BuildDevices();

        var error = new Label { AutoSize = true, ForeColor = Danger, MaximumSize = new Size(Inner, 0) };
        var export = Pill("Export my data");
        export.Click += async (_, _) =>
        {
            using var dlg = new System.Windows.Forms.SaveFileDialog { FileName = $"my-data-{DateTime.Now:yyyy-MM-dd}.json", Filter = "JSON|*.json" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            try { await AgentActions.Export(_g, dlg.FileName); error.Text = ""; Chime.Play(ChimeKind.Done); }
            catch (Exception ex) when (ex is IOException or HttpRequestException) { error.Text = ex.Message; }
        };
        var delete = Pill("Delete my data", danger: true);
        delete.Click += async (_, _) =>
        {
            var ok = MessageBox.Show(this,
                "Delete the account and everything recorded, on this PC and on the server?",
                "Synapse", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (ok != DialogResult.OK) return;
            try { await AgentActions.DeleteEverything(_g); Build(); }
            catch (Exception ex) when (ex is IOException or HttpRequestException) { error.Text = ex.Message; }
        };
        var signOut = Pill("Sign out");
        signOut.Click += (_, _) => { AgentActions.SignOut(_g); Build(); };
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = true, MaximumSize = new Size(Inner, 0), Margin = new Padding(0), BackColor = Color.White,
        };
        buttons.Controls.AddRange([export, delete, signOut]);
        _body.Controls.Add(Card(Section("My data"), buttons, error));
    }

    // The user's devices and whether each is online (Presence), refreshed every 30 seconds
    // while this window is open.
    private void BuildDevices()
    {
        var list = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Margin = new Padding(0), BackColor = Color.White };
        var card = Card(Section("Devices"), list);
        _body.Controls.Add(card);
        var good = Color.FromArgb(0x2F, 0x9E, 0x6E);
        var off = Color.FromArgb(0xC9, 0xCB, 0xD8);

        async Task Refresh()
        {
            List<DeviceStatus> devices;
            try { devices = await _g.Presence.Devices(); }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { return; }
            if (IsDisposed) return;
            var now = DateTimeOffset.UtcNow;
            list.SuspendLayout();
            list.Controls.Clear();
            foreach (var d in devices)
            {
                var me = d.Id == _g.Session.DeviceId;
                var p = new TableLayoutPanel { ColumnCount = 3, Width = Inner, Height = 28, Margin = new Padding(0), BackColor = Color.White };
                p.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 18));
                p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
                p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
                p.Controls.Add(new Label { Text = "●", AutoSize = true, ForeColor = me || d.Online(now) ? good : off, Margin = new Padding(0, 4, 0, 0) });
                p.Controls.Add(new Label { Text = (d.Name.Length > 0 ? d.Name : d.Kind) + (me ? " · This PC" : ""), AutoSize = true, ForeColor = Ink, Margin = new Padding(0, 4, 0, 0) });
                p.Controls.Add(new Label { Text = me ? "Online" : DevicePresence.Label(d, now), AutoSize = true, ForeColor = Muted, Margin = new Padding(0, 4, 0, 0) });
                list.Controls.Add(p);
            }
            list.ResumeLayout();
        }

        var timer = new System.Windows.Forms.Timer { Interval = 30_000 };
        timer.Tick += async (_, _) => await Refresh();
        timer.Start();
        FormClosed += (_, _) => timer.Dispose();
        _ = Refresh();
    }

    private static Control Row(string label, string value)
    {
        var p = new TableLayoutPanel { ColumnCount = 2, Width = Inner, Height = 26, Margin = new Padding(0), BackColor = Color.White };
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        p.Controls.Add(new Label { Text = label, AutoSize = true });
        p.Controls.Add(new Label { Text = value, AutoSize = true, ForeColor = Muted });
        return p;
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static bool StartsWithWindows
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue("Synapse") is string;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue("Synapse", $"\"{Environment.ProcessPath}\"");
            else k.DeleteValue("Synapse", throwOnMissingValue: false);
        }
    }
}
