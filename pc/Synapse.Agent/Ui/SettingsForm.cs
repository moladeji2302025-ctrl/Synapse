using System.Drawing.Drawing2D;
using Microsoft.Win32;
using Synapse.Agent.Act;
using Synapse.Agent.Core;
using Synapse.Agent.Net;

namespace Synapse.Agent.Ui;

/// <summary>
/// The agent's one window. Signed out: the face beside a sign-in form. Signed in: a wide dashboard
/// (Today, Recording, Devices, Account) under a header with the face, a pill bar and the live
/// status. Plain labels only. Soft and quiet, as on the web and the phone: a pale lavender ground,
/// white rounded cards, pill buttons with a navy main action, and motion everywhere.
/// </summary>
public sealed class SettingsForm : Form
{
    internal static readonly Color Ground = Color.FromArgb(0xF3, 0xF3, 0xFA);
    internal static readonly Color Ink = Color.FromArgb(0x17, 0x1A, 0x2B);
    internal static readonly Color Muted = Color.FromArgb(0x8D, 0x91, 0xA7);
    internal static readonly Color Navy = Color.FromArgb(0x1C, 0x20, 0x33);
    internal static readonly Color Soft = Color.FromArgb(0xEC, 0xEB, 0xFD);
    internal static readonly Color Danger = Color.FromArgb(0xC2, 0x41, 0x4B);

    private readonly AgentGraph _g;
    private readonly System.Windows.Forms.Timer _fade = new() { Interval = 15 };
    private System.Windows.Forms.Timer? _refresh;

    public SettingsForm(AgentGraph g)
    {
        _g = g;
        Text = "Synapse";
        ClientSize = new Size(1280, 840);
        MinimumSize = new Size(1100, 760);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI Variable Text", 10f);
        BackColor = Ground;
        ForeColor = Ink;
        Opacity = 0;
        DoubleBuffered = true;
        _fade.Tick += (_, _) =>
        {
            Opacity = Math.Min(1, Opacity + (1 - Opacity) * 0.25 + 0.03);
            if (Opacity >= 1) _fade.Stop();
        };
        Shown += (_, _) => _fade.Start();
        _g.Uploaded += OnUploaded;
        _g.Consent.Changed += OnConsentChanged;
        _g.Hub.Changed += OnCompanion;
        FormClosed += (_, _) =>
        {
            _g.Uploaded -= OnUploaded;
            _g.Consent.Changed -= OnConsentChanged;
            _g.Hub.Changed -= OnCompanion;
            _fade.Dispose();
            _refresh?.Dispose();
        };
        Build();
    }

    private void Build()
    {
        SuspendLayout();
        _refresh?.Dispose();
        _refresh = null;
        foreach (Control c in Controls.OfType<Control>().ToList()) { Controls.Remove(c); c.Dispose(); }
        AcceptButton = null;
        if (_g.Session.Current is null) BuildSignIn();
        else BuildMain();
        ResumeLayout(true);
    }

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

    /// <summary>A pill button: navy for the main action, soft lavender otherwise.</summary>
    internal static SoftButton Pill(string text, bool main = false, bool danger = false, int width = 0, int height = 36)
    {
        var b = new SoftButton
        {
            Text = text, Height = height,
            BackColor = main ? Navy : Soft, ForeColor = main ? Color.White : danger ? Danger : Ink,
            Margin = new Padding(0, 6, 8, 0),
        };
        b.Width = width > 0 ? width : TextRenderer.MeasureText(text, b.Font).Width + 40;
        return b;
    }

    // ---------------------------------------------------------------------------------------
    // Signed out: the face on an indigo panel, the form beside it.
    // ---------------------------------------------------------------------------------------

    private const int Column = 340;

    private void BuildSignIn()
    {
        var creating = false;
        var face = new FaceView("panel", Ground, "greeting", "Synapse") { Dock = DockStyle.Left };
        var right = new Panel { Dock = DockStyle.Fill, BackColor = Ground };

        var email = new SoftField("Email") { Width = Column, Margin = new Padding(0, 0, 0, 10) };
        var password = new SoftField("Password", secret: true) { Width = Column, Margin = new Padding(0, 0, 0, 4) };
        var message = new Label
        {
            AutoSize = false, Width = Column, Height = 24, ForeColor = Danger, TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(4, 0, 0, 4), BackColor = Ground,
        };
        var google = Pill("Continue with Google", width: Column, height: 48);
        google.BackColor = Color.White;
        google.BorderColor = Color.FromArgb(0xE2, 0xE2, 0xEE);
        google.Icon = GoogleMark.Draw;
        google.Margin = new Padding(0);
        var main = Pill("Sign in", main: true, width: Column, height: 48);
        main.Margin = new Padding(0);
        var toggle = new LinkLabel
        {
            Text = "Create account", AutoSize = false, Width = Column, Height = 40, TextAlign = ContentAlignment.MiddleCenter,
            LinkColor = Look.Accent, ActiveLinkColor = Navy, LinkBehavior = LinkBehavior.HoverUnderline,
            Margin = new Padding(0, 8, 0, 0), Font = new Font("Segoe UI Variable Text", 9.5f), BackColor = Ground,
        };
        var title = new Label
        {
            Text = "Welcome", AutoSize = false, Width = Column, Height = 52, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI Variable Display", 24f, FontStyle.Bold), ForeColor = Ink, BackColor = Ground,
            Margin = new Padding(0, 0, 0, 18),
        };
        toggle.LinkClicked += (_, _) =>
        {
            creating = !creating;
            title.Text = creating ? "Create account" : "Welcome";
            main.Text = creating ? "Create account" : "Sign in";
            toggle.Text = creating ? "I have an account" : "Create account";
            message.Text = "";
            Chime.Play(ChimeKind.Tap);
        };

        async Task Submit(bool withGoogle)
        {
            if (!_g.Api.Configured)
            {
                message.Text = "Not configured";
                face.SetMood("concerned");
                return;
            }
            main.Enabled = google.Enabled = toggle.Enabled = false;
            message.Text = "";
            face.SetMood("thinking");
            try
            {
                Session? s;
                if (withGoogle)
                {
                    if (!await _g.Api.ProviderEnabled("google"))
                    {
                        message.Text = "Google sign-in isn't turned on yet";
                        face.SetMood("concerned");
                        Chime.Play(ChimeKind.Soft);
                        return;
                    }
                    s = await GoogleSignIn.Run(_g.Api);
                    if (s is null) { face.SetMood("idle"); return; } // closed or timed out
                    Activate();
                }
                else
                {
                    s = creating
                        ? await _g.Api.SignUp(email.Text.Trim(), password.Text)
                        : await _g.Api.SignIn(email.Text.Trim(), password.Text);
                }
                if (s is null)
                {
                    message.Text = "Check your email";
                    face.SetMood("idle");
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
                face.SetMood("concerned");
                Chime.Play(ChimeKind.Soft);
            }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException)
            {
                message.Text = e.Message;
                face.SetMood("concerned");
                Chime.Play(ChimeKind.Soft);
            }
            finally
            {
                if (!main.IsDisposed) main.Enabled = google.Enabled = toggle.Enabled = true;
            }
        }

        main.Click += async (_, _) => await Submit(false);
        google.Click += async (_, _) => await Submit(true);
        AcceptButton = main;

        var column = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, BackColor = Ground,
            Margin = new Padding(0), Padding = new Padding(0),
        };
        column.Controls.AddRange([title, google, new Divider("or", Column) { Margin = new Padding(0, 8, 0, 8) },
            email, password, message, main, toggle]);
        right.Controls.Add(column);

        void Arrange()
        {
            face.Width = Math.Clamp((int)(ClientSize.Width * 0.44), 420, 640);
            column.Location = new Point(Math.Max(0, (right.ClientSize.Width - column.Width) / 2),
                Math.Max(0, (right.ClientSize.Height - column.Height) / 2 - 10));
        }
        right.Resize += (_, _) => Arrange();
        column.SizeChanged += (_, _) => Arrange();
        Resize += (_, _) => Arrange();
        Controls.Add(right);
        Controls.Add(face);
        Arrange();
    }

    // ---------------------------------------------------------------------------------------
    // Signed in: header, pill bar, and four pages that share one stage.
    // ---------------------------------------------------------------------------------------

    private enum Page { Today, Tasks, Recording, Devices, Account }
    private Page _page = Page.Today;
    private readonly Panel[] _pages = new Panel[5];
    private Panel _stage = null!;
    private FaceView _tile = null!, _hero = null!;
    private StatusPill _status = null!;
    private Avatar _avatar = null!;
    private SoftButton _companionButton = null!;
    private StatCard[] _stats = [];
    private HourChart _hours = null!;
    private TopAppsCard _apps = null!;
    private DayCard _day = null!;
    private BriefCard _briefCard = null!;
    private TasksCard _tasksCard = null!;
    private DevicesCard _devPage = null!;
    private readonly List<(PcCategory Category, SwitchRow Row)> _switches = [];
    private InfoRow _upload = null!;
    private ActivityStats _activity = new();
    private List<DayItem> _items = [];
    private List<TaskItem> _tasks = [];
    private List<DeviceStatus> _devices = [];
    private int _done;
    private string _first = "";
    private bool _uploading;

    private static string Glyph(PcCategory c) => c switch
    {
        PcCategory.ActiveWindow => "",
        PcCategory.PowerState => "",
        PcCategory.Presence => "",
        PcCategory.Programs => "",
        PcCategory.Files => "",
        PcCategory.NetworkDevices => "",
        PcCategory.Media => "",
        PcCategory.AvInUse => "",
        PcCategory.ScreenCompanion => "",
        _ => "",
    };

    private void BuildMain()
    {
        if (!_g.Consent.Onboarded) _g.Consent.Onboarded = true;
        _switches.Clear();

        var header = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = Ground };
        _tile = new FaceView("tile", Ground) { Size = new Size(60, 60), Location = new Point(20, 8) };
        var brand = new Label
        {
            Text = "Synapse", AutoSize = true, Font = Look.Heading, ForeColor = Ink, BackColor = Ground,
            Location = new Point(86, 24),
        };
        var nav = new PillNav(["Today", "Tasks", "Recording", "Devices", "Account"], 640, (int)_page) { Location = new Point(0, 6) };
        nav.Selected += i => ShowPage((Page)i);
        _status = new StatusPill();
        _avatar = new Avatar();
        _companionButton = Pill("Companion", main: true, height: 38);
        _companionButton.Margin = new Padding(0);
        _companionButton.Click += (_, _) => _g.Hub.Open();
        header.Controls.AddRange([_tile, brand, nav, _companionButton, _status, _avatar]);
        void ArrangeHeader()
        {
            nav.Left = (header.ClientSize.Width - nav.Width) / 2;
            _avatar.Location = new Point(header.ClientSize.Width - 28 - _avatar.Width, 19);
            _status.Location = new Point(_avatar.Left - 14 - _status.Width, 21);
            _companionButton.Location = new Point(_status.Left - 14 - _companionButton.Width, 19);
        }
        header.Resize += (_, _) => ArrangeHeader();
        _status.SizeChanged += (_, _) => ArrangeHeader();

        _stage = new Panel { Dock = DockStyle.Fill, BackColor = Ground };
        for (var i = 0; i < _pages.Length; i++)
        {
            _pages[i] = new Panel { Dock = DockStyle.Fill, BackColor = Ground, Visible = i == (int)_page };
            _stage.Controls.Add(_pages[i]);
        }
        BuildToday(_pages[(int)Page.Today]);
        BuildTasks(_pages[(int)Page.Tasks]);
        BuildRecording(_pages[(int)Page.Recording]);
        BuildDevicesPage(_pages[(int)Page.Devices]);
        BuildAccount(_pages[(int)Page.Account]);
        _stage.Resize += (_, _) => LayoutPages();

        Controls.Add(_stage);
        Controls.Add(header);
        ArrangeHeader();
        RefreshStatus();
        LayoutPages();
        UpdateHero();
        UpdateStats();
        _hero.SetMood("greeting");

        _refresh = new System.Windows.Forms.Timer { Interval = 30_000 };
        _refresh.Tick += async (_, _) => await LoadData();
        _refresh.Start();
        _ = LoadData();
    }

    private void ShowPage(Page page)
    {
        if (page == _page) return;
        _page = page;
        for (var i = 0; i < _pages.Length; i++) _pages[i].Visible = i == (int)page;
        // Cards play their entrance again as the page arrives.
        foreach (var c in _pages[(int)page].Controls.OfType<DashCard>()) c.Replay();
        if (page == Page.Devices) _devPage.Replay();
        _ = LoadData();
    }

    // ---- Today ----

    private void BuildToday(Panel p)
    {
        _hero = new FaceView("hero", Ground, "idle");
        _stats =
        [
            new StatCard { Filled = true },
            new StatCard(), new StatCard(), new StatCard(),
        ];
        _hours = new HourChart();
        _apps = new TopAppsCard();
        _day = new DayCard();
        _briefCard = new BriefCard();
        p.Controls.AddRange([_hero, .. _stats, _hours, _apps, _day, _briefCard]);
    }

    private void BuildTasks(Panel p)
    {
        _tasksCard = new TasksCard();
        _tasksCard.Verdict += async (t, keep) =>
        {
            if (keep) _tasksCard.Apply(t, t with { Verdict = "confirmed" }); else { _tasksCard.Drop(t); _tasks.RemoveAll(x => x.Id == t.Id); }
            Chime.Play(ChimeKind.Tap);
            try { await DashboardData.SetVerdict(_g, t.Id, keep); }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { await LoadData(); }
            if (!IsDisposed) UpdateHero();
        };
        _tasksCard.Max += async (t, max) =>
        {
            var level = Array.IndexOf(["suggest", "ask_first", "always"], t.Level) > Array.IndexOf(["suggest", "ask_first", "always"], max) ? max : t.Level;
            _tasksCard.Apply(t, t with { MaxLevel = max, Level = level });
            Chime.Play(ChimeKind.Tap);
            try { await DashboardData.SetMax(_g, t, max); }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { await LoadData(); }
        };
        p.Controls.Add(_tasksCard);
    }

    private void LayoutTasks(Panel p)
    {
        const int edge = 24, s = SoftCard.Shade;
        var w = p.ClientSize.Width - edge * 2;
        var h = p.ClientSize.Height - s - edge;
        _tasksCard.SetBounds(edge - s, 0, w + s * 2, h + s * 2);
    }

    private void LayoutToday(Panel p)
    {
        const int gap = 16, edge = 24, s = SoftCard.Shade;
        var x0 = edge;
        var y0 = s;
        var w = p.ClientSize.Width - edge * 2;
        var h = p.ClientSize.Height - s - edge;
        void Place(Control c, int x, int y, int cw, int ch) => c.SetBounds(x - s, y - s, cw + s * 2, ch + s * 2);

        var hw = Math.Clamp((int)(w * 0.24), 270, 330);
        Place(_hero, x0, y0, hw, h);
        var rx = x0 + hw + gap;
        var rw = w - hw - gap;
        const int h1 = 136;
        var cw = (rw - gap * 3) / 4;
        for (var i = 0; i < 4; i++) Place(_stats[i], rx + i * (cw + gap), y0, cw, h1);

        var h2 = Math.Clamp((int)((h - h1 - gap * 2) * 0.47), 230, 300);
        var y2 = y0 + h1 + gap;
        var wa = (int)((rw - gap) * 0.6);
        Place(_hours, rx, y2, wa, h2);
        Place(_apps, rx + wa + gap, y2, rw - wa - gap, h2);

        var y3 = y2 + h2 + gap;
        var h3 = Math.Max(200, y0 + h - y3);
        Place(_day, rx, y3, wa, h3);
        Place(_briefCard, rx + wa + gap, y3, rw - wa - gap, h3);
    }

    private static string Greeting() => DateTime.Now.Hour switch
    {
        < 5 => "Good evening",
        < 12 => "Good morning",
        < 18 => "Good afternoon",
        _ => "Good evening",
    };

    private void UpdateHero()
    {
        var on = Enum.GetValues<PcCategory>().Count(_g.Consent.IsEnabled);
        _hero.SetHero(new FaceView.HeroText(Greeting(), _first, DateTime.Now.ToString("dddd, d MMMM"),
        [
            new FaceView.Chip(Remaining().Count.ToString(), "Planned"),
            new FaceView.Chip(_tasks.Count.ToString(), "Tasks"),
            new FaceView.Chip(_done.ToString(), "Done"),
        ], Companion.Insight.Heads(_items, DateTime.Now)));
        var initials = string.Concat(_first.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));
        _avatar.Text = initials.Length > 0 ? initials : "S";
        _avatar.Invalidate();
    }

    private void UpdateStats()
    {
        var a = _activity;
        var change = ActivityStats.Change(a.TodayMinutes, a.YesterdayMinutes);
        _stats[0].Set("Screen time", ActivityStats.Duration(a.TodayMinutes),
            change is null ? "Today" : $"{(change >= 0 ? "+" : "")}{change}% vs yesterday", StatCard.Tone.Neutral, a.Week);
        _stats[1].Set("Longest focus", ActivityStats.Duration(a.LongestFocusMinutes),
            a.LongestFocusApp is { } app ? ActivityStats.AppName(app) : "None yet", StatCard.Tone.Neutral, []);
        _stats[2].Set("Apps used", a.AppCount.ToString(), "Today", StatCard.Tone.Neutral, []);
        var left = Remaining();
        _stats[3].Set("Planned", left.Count.ToString(),
            left.Count > 0 ? $"Next {left[0].Start:HH:mm}" : "Nothing left", StatCard.Tone.Neutral, []);
        _hours.Set(a.Hours);
        _apps.Set(a.TopApps);
    }

    /// <summary>The blocks of today that have not finished and were not skipped.</summary>
    private List<DayItem> Remaining() => _items.Where(i => i.End > DateTime.Now && i.State != "skipped").ToList();

    /// <summary>Reads this PC's own app-use sessions, the plan and the device list; paints what arrives.</summary>
    private async Task LoadData()
    {
        try
        {
            var since = new DateTimeOffset(DateTime.Today.AddDays(-6)).ToUnixTimeMilliseconds();
            var activity = await Task.Run(() =>
            {
                var spans = ActivityStats.Spans(_g.Db.Since(PcCategory.ActiveWindow.Key(), since));
                return ActivityStats.From(spans, DateTime.Now);
            });
            if (IsDisposed) return;
            _activity = activity;
            UpdateStats();
            if (_first.Length == 0)
            {
                var (f, _) = await DashboardData.Name(_g);
                if (IsDisposed) return;
                _first = f ?? "";
            }
            var items = DashboardData.Today(_g);
            var tasks = DashboardData.Tasks(_g);
            var done = DashboardData.DoneToday(_g);
            var devices = _g.Presence.Devices();
            try { _items = await items; _day.Set(_items); }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { }
            try { _briefCard.Set(await DashboardData.Brief(_g, _items)); }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { }
            try { _tasks = await tasks; _tasksCard.Set(_tasks); }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { }
            try { _done = await done; }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { }
            try { _devices = await devices; }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException or ApiException) { }
            if (IsDisposed) return;
            if (_devices.Count == 0) _devices = [new DeviceStatus(_g.Session.DeviceId ?? "", "This PC", "pc", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddMinutes(2))];
            var me = _g.Session.DeviceId ?? "";
            _devPage.Set(_devices, me);
            UpdateStats();
            UpdateHero();
            LayoutPages();
            UpdateFaceMood();
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException) { }
    }

    private void UpdateFaceMood()
    {
        // The companion's state shows here too, so the face that watches and the face on the
        // dashboard are one character; otherwise the face reflects uploads and the time of day.
        var companion = _g.Hub.Mood;
        var mood = companion is "listening" or "thinking" or "suggesting" or "happy" or "concerned" ? companion
            : !_g.Recording ? "private"
            : _uploading ? "syncing"
            : DateTime.Now.Hour is >= 23 or < 5 ? "sleeping"
            : "idle";
        _hero.SetMood(mood);
        _tile.SetMood(mood == "sleeping" ? "idle" : mood);
    }

    private void OnCompanion()
    {
        if (!IsHandleCreated || IsDisposed || _g.Session.Current is null || _stats.Length == 0) return;
        BeginInvoke(UpdateFaceMood);
    }

    // ---- Recording ----

    private SoftCard[] _switchCards = [];
    private SoftCard _uploadCard = null!;
    private SoftButton _uploadNow = null!;

    private void BuildRecording(Panel p)
    {
        var all = Enum.GetValues<PcCategory>();
        _switchCards = new SoftCard[all.Length];
        for (var i = 0; i < all.Length; i++)
        {
            var c = all[i];
            var card = new SoftCard(300, new Padding(18, 0, 18, 0)) { Margin = new Padding(0) };
            var row = new SwitchRow(c.Label(), Glyph(c), _g.Consent.IsEnabled(c), 260) { Separator = false };
            row.Toggled += async on => { await AgentActions.SetConsent(_g, c, on); UpdateStats(); UpdateHero(); UpdateFaceMood(); };
            card.Body.Controls.Add(row);
            _switches.Add((c, row));
            _switchCards[i] = card;
            p.Controls.Add(card);
        }
        _uploadCard = new SoftCard(900, new Padding(18, 0, 14, 0)) { Margin = new Padding(0) };
        _upload = new InfoRow("Upload", UploadDetail(), "", 800) { RightSpace = 150 };
        _uploadNow = Pill("Upload now");
        _uploadNow.Margin = new Padding(0);
        _uploadNow.Click += async (_, _) =>
        {
            _uploading = true;
            UpdateFaceMood();
            try { await _g.UploadNow(); }
            finally
            {
                _uploading = false;
                if (!IsDisposed) { UpdateFaceMood(); _hero.Play("hop"); _tile.Play("hop"); }
            }
        };
        _upload.Controls.Add(_uploadNow);
        _uploadCard.Body.Controls.Add(_upload);
        p.Controls.Add(_uploadCard);
    }

    private void LayoutRecording(Panel p)
    {
        const int gap = 16, edge = 24, s = SoftCard.Shade;
        var w = p.ClientSize.Width - edge * 2;
        var cols = 3;
        var cw = (w - gap * (cols - 1)) / cols;
        var rowH = Math.Clamp((p.ClientSize.Height - 120 - gap * 3 - s - edge) / 3, 84, 132);
        for (var i = 0; i < _switchCards.Length; i++)
        {
            var card = _switchCards[i];
            var x = edge + i % cols * (cw + gap);
            var y = s + i / cols * (rowH + gap);
            card.SetBounds(x - s, y - s, cw + s * 2, rowH + s * 2);
            card.Body.Padding = new Padding(0, (rowH - 52) / 2, 0, 0);
            var row = _switches[i].Row;
            row.Width = card.InnerWidth;
        }
        var uy = s + 3 * (rowH + gap);
        _uploadCard.SetBounds(edge - s, uy - s, w + s * 2, 88 + s * 2);
        _uploadCard.Body.Padding = new Padding(0, (88 - 56) / 2, 0, 0);
        _upload.Width = _uploadCard.InnerWidth;
        _uploadNow.Location = new Point(_upload.Width - _uploadNow.Width, (_upload.Height - _uploadNow.Height) / 2);
    }

    private string UploadDetail()
    {
        var waiting = _g.Db.PendingCount();
        var last = _g.Session.LastUpload?.ToLocalTime();
        var when = last is null ? "never" : last.Value.Date == DateTime.Today ? last.Value.ToString("HH:mm") : last.Value.ToString("d MMM, HH:mm");
        return $"{waiting} waiting · last {when}";
    }

    private void OnUploaded()
    {
        if (!IsHandleCreated || IsDisposed) return;
        BeginInvoke(async () =>
        {
            if (_g.Session.Current is null || _stats.Length == 0) return;
            _upload.Detail = UploadDetail();
            RefreshStatus();
            await LoadData();
            _hero.Play("hop");
        });
    }

    // ---- Devices ----

    private void BuildDevicesPage(Panel p)
    {
        _devPage = new DevicesCard { Title = "Devices" };
        p.Controls.Add(_devPage);
    }

    private void LayoutDevices(Panel p)
    {
        const int edge = 24, s = SoftCard.Shade;
        var w = p.ClientSize.Width - edge * 2;
        var h = Math.Min(p.ClientSize.Height - s - edge, 90 + Math.Max(3, _devices.Count) * 52);
        _devPage.SetBounds(edge - s, 0, w + s * 2, h + s * 2);
    }

    // ---- Account ----

    private SoftCard _pcCard = null!, _dataCard = null!;
    private Label _pcHeading = null!, _dataHeading = null!, _dataError = null!;
    private SoftButton _export = null!, _signOut = null!, _delete = null!;
    private SwitchRow _startup = null!, _chimes = null!;

    private Label Heading(string text) => new()
    {
        Text = text.ToUpperInvariant(), AutoSize = true, Font = Look.Label, ForeColor = Muted, BackColor = Ground,
    };

    private void BuildAccount(Panel p)
    {
        _pcHeading = Heading("This PC");
        _pcCard = new SoftCard(400, new Padding(18, 4, 18, 4));
        _startup = new SwitchRow("Start with Windows", "", StartsWithWindows, 360);
        _startup.Toggled += on => StartsWithWindows = on;
        _chimes = new SwitchRow("Chimes", "", Chime.Enabled, 360) { Separator = false };
        _chimes.Toggled += on =>
        {
            Chime.Enabled = on;
            _g.Db.Put("chimes", on ? "on" : "off");
            if (on) Chime.Play(ChimeKind.Done);
        };
        _pcCard.Body.Controls.AddRange([_startup, _chimes]);
        _pcCard.Fit();

        _dataHeading = Heading("My data");
        _dataCard = new SoftCard(400, new Padding(18, 14, 18, 14));
        _dataError = new Label { AutoSize = false, Height = 0, ForeColor = Danger, BackColor = Color.White, Margin = new Padding(0) };
        void Fail(string text)
        {
            _dataError.Text = text;
            _dataError.Height = text.Length > 0 ? 26 : 0;
            _dataCard.Fit();
            Chime.Play(ChimeKind.Soft);
        }
        _export = Pill("Export", height: 44);
        _export.Click += async (_, _) =>
        {
            using var dlg = new System.Windows.Forms.SaveFileDialog { FileName = $"my-data-{DateTime.Now:yyyy-MM-dd}.json", Filter = "JSON|*.json" };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            try { await AgentActions.Export(_g, dlg.FileName); Chime.Play(ChimeKind.Done); _hero.Play("hop"); }
            catch (Exception ex) when (ex is IOException or HttpRequestException) { Fail(ex.Message); }
        };
        _signOut = Pill("Sign out", height: 44);
        _signOut.Click += (_, _) => { AgentActions.SignOut(_g); _page = Page.Today; Build(); };
        _delete = Pill("Delete everything", danger: true, height: 44);
        _delete.BackColor = Color.FromArgb(0xFD, 0xE9, 0xEC);
        _delete.Click += async (_, _) =>
        {
            var ok = MessageBox.Show(this,
                "Delete the account and everything recorded, on this PC and on the server?",
                "Synapse", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (ok != DialogResult.OK) return;
            try { await AgentActions.DeleteEverything(_g); _page = Page.Today; Build(); }
            catch (Exception ex) when (ex is IOException or HttpRequestException) { Fail(ex.Message); }
        };
        foreach (var b in new[] { _export, _signOut, _delete }) b.Margin = new Padding(0, 0, 0, 10);
        _dataCard.Body.Controls.AddRange([_export, _signOut, _delete, _dataError]);
        _dataCard.Fit();
        p.Controls.AddRange([_pcHeading, _pcCard, _dataHeading, _dataCard]);
    }

    private void LayoutAccount(Panel p)
    {
        const int gap = 16, edge = 24, s = SoftCard.Shade;
        var w = p.ClientSize.Width - edge * 2;
        var cw = (w - gap) / 2;
        _pcHeading.Location = new Point(edge + 6, 10);
        _dataHeading.Location = new Point(edge + cw + gap + 6, 10);
        _pcCard.Width = cw + s * 2;
        _pcCard.Left = edge - s;
        _pcCard.Top = 34 - s;
        foreach (var r in new[] { _startup, _chimes }) r.Width = _pcCard.InnerWidth;
        _pcCard.Fit();
        _dataCard.Width = cw + s * 2;
        _dataCard.Left = edge + cw + gap - s;
        _dataCard.Top = 34 - s;
        foreach (var b in new Control[] { _export, _signOut, _delete }) b.Width = _dataCard.InnerWidth;
        _dataError.Width = _dataCard.InnerWidth;
        _dataCard.Fit();
    }

    private void LayoutPages()
    {
        if (_stage is null || _stage.IsDisposed || _pages[0] is null) return;
        _stage.SuspendLayout();
        LayoutToday(_pages[(int)Page.Today]);
        LayoutTasks(_pages[(int)Page.Tasks]);
        LayoutRecording(_pages[(int)Page.Recording]);
        LayoutDevices(_pages[(int)Page.Devices]);
        LayoutAccount(_pages[(int)Page.Account]);
        _stage.ResumeLayout();
    }

    // ---- Shared ----

    private void RefreshStatus()
    {
        if (_status is null || _status.IsDisposed) return;
        _status.Set(_g.Recording, _g.Recording ? "Recording" : "Paused");
    }

    private void OnConsentChanged()
    {
        if (!IsHandleCreated || IsDisposed) return;
        BeginInvoke(() =>
        {
            if (_g.Session.Current is null || _stats.Length == 0) return;
            RefreshStatus();
            foreach (var (c, row) in _switches) row.On = _g.Consent.IsEnabled(c);
            UpdateHero();
            UpdateFaceMood();
        });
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
