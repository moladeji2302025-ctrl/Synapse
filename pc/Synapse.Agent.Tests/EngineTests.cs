using System.Text.Json.Nodes;
using Synapse.Agent.Act;
using Synapse.Agent.Core;
using Synapse.Agent.Engine;

namespace Synapse.Agent.Tests;

public class AutonomyTests
{
    [Fact]
    public void ClimbsOneLevelAtATime()
    {
        var a = new Autonomy(Level.Suggest, 0, 0, 0, 0);
        a = a.Accept(0).Accept(0);
        Assert.Equal(Level.Suggest, a.Level);
        a = a.Accept(0);                                    // third occurrence
        Assert.Equal(Level.AskFirst, a.Level);
        a = a.Accept(0).Accept(0);
        Assert.Equal(Level.AskFirst, a.Level);              // 5 answers: not yet
        a = a.Accept(0);                                    // 6 answers, mean 7/8
        Assert.Equal(Level.Always, a.Level);
    }

    [Fact]
    public void ACancelDropsALevelAndLocksForAWeek()
    {
        var a = new Autonomy(Level.Always, 6, 0, 6, 0).CancelOrUndo(1000);
        Assert.Equal(Level.AskFirst, a.Level);
        Assert.Equal(1000 + Autonomy.LockMs, a.LockedUntil);
        Assert.Equal(Level.AskFirst, (a with { Accepted = 50 }).Accept(2000).Level);
    }

    [Fact]
    public void TheCeilingCapsTheLevel()
    {
        var r = Rule() with { Level = "always", MaxLevel = "ask_first" };
        Assert.Equal(Level.AskFirst, r.EffectiveLevel);
    }

    internal static PcRule Rule() => new("r1", "pc_mute", "meeting_start", null, null, null, null, new JsonObject(),
        "suggest", "always", 0, 0, 0, 0, []);
}

public class PcRuleTests
{
    private static QueuedEvent Ev(string cat, string type, string state) =>
        new("id", cat, type, 0, null, null, new JsonObject { ["state"] = state }.ToJsonString(), "{}");

    [Fact]
    public void RecordedEventsMapToPcEvents()
    {
        Assert.Equal("pc_locked", PcRules.EventOf(Ev("pc_power_state", "screen", "locked")));
        Assert.Equal("pc_unlocked", PcRules.EventOf(Ev("pc_power_state", "screen", "unlocked")));
        Assert.Equal("pc_idle", PcRules.EventOf(Ev("pc_presence", "presence", "idle")));
        Assert.Equal("meeting_start", PcRules.EventOf(Ev("pc_av_in_use", "av_in_use", "started")));
        Assert.Null(PcRules.EventOf(Ev("pc_av_in_use", "av_in_use", "stopped")));
        Assert.Null(PcRules.EventOf(Ev("pc_power_state", "power", "sleep")));
    }

    [Fact]
    public void ConditionsMustAllHold()
    {
        var r = AutonomyTests.Rule() with { Bucket = 4, CalendarBusy = true };
        Assert.True(PcRules.Holds(r, "meeting_start", new PcNow(4, true, null)));
        Assert.False(PcRules.Holds(r, "pc_locked", new PcNow(4, true, null)));
        Assert.False(PcRules.Holds(r, "meeting_start", new PcNow(5, true, null)));
        Assert.False(PcRules.Holds(r, "meeting_start", new PcNow(4, null, null)));   // busy unknown
        var placed = AutonomyTests.Rule() with { PlaceId = "lib" };
        Assert.False(PcRules.Holds(placed, "meeting_start", new PcNow(0, null, null)));
        Assert.True(PcRules.Holds(placed, "meeting_start", new PcNow(0, null, "lib")));
    }

    [Fact]
    public void ATaskWaitsForItsPreconditions()
    {
        var r = AutonomyTests.Rule() with { Needs = [new Need("a", 600)] };
        Assert.False(PcRules.NeedsMet(r, new Dictionary<string, long>(), 1_000_000));
        Assert.True(PcRules.NeedsMet(r, new Dictionary<string, long> { ["a"] = 900_000 }, 1_000_000));
        Assert.False(PcRules.NeedsMet(r, new Dictionary<string, long> { ["a"] = 100_000 }, 1_000_000));
    }

    [Fact]
    public void RunsHereOnlyForThisPcOrUnaddressedPcActions()
    {
        var r = AutonomyTests.Rule();
        Assert.True(r.RunsHere("me"));
        Assert.True((r with { TargetDeviceId = "me" }).RunsHere("me"));
        Assert.False((r with { TargetDeviceId = "phone" }).RunsHere("me"));
        Assert.False((r with { Action = "dnd_on" }).RunsHere("me"));
    }
}

public class PcMinerTests
{
    [Fact]
    public void AnAppUsedMostMondaysAtNineIsARoutine()
    {
        var zone = TimeZoneInfo.Utc;
        var today = new DateOnly(2026, 12, 2);            // a Wednesday
        var mondays = Enumerable.Range(1, 4).Select(w => today.AddDays(-2 - 7 * (w - 1))).ToList();
        var observed = new HashSet<DateOnly>(mondays);
        var stretches = mondays.Take(3).Select(d =>
        {
            var start = new DateTimeOffset(d.ToDateTime(new TimeOnly(9, 10)), TimeSpan.Zero).ToUnixTimeMilliseconds();
            return new AppStretch("code", start, start + 40 * 60_000);
        });
        var r = Assert.Single(PcMiner.Mine(stretches, observed, today, zone));
        Assert.Equal("pc_app:code", r.Activity);
        Assert.Equal(1, r.Weekday);
        Assert.Equal(9, r.Hour);
        Assert.Equal(3, r.Count);
        Assert.Equal(10, r.MedianMinute);
        Assert.Equal(40, r.MedianDurationMin);
        Assert.True(r.Support >= PcMiner.MinSupport);
    }

    [Fact]
    public void ShortGlancesAndRareUseAreNot()
    {
        var zone = TimeZoneInfo.Utc;
        var today = new DateOnly(2026, 12, 2);
        var mondays = Enumerable.Range(0, 6).Select(w => today.AddDays(-2 - 7 * w)).ToList();
        var start = (DateOnly d) => new DateTimeOffset(d.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero).ToUnixTimeMilliseconds();
        var glances = mondays.Select(d => new AppStretch("chat", start(d), start(d) + 20_000));
        var rare = mondays.Take(2).Select(d => new AppStretch("game", start(d), start(d) + 3_600_000));
        Assert.Empty(PcMiner.Mine(glances.Concat(rare), new HashSet<DateOnly>(mondays), today, zone));
    }
}

public class ActionSafetyTests
{
    [Fact]
    public void OnlyWebLinksOpen()
    {
        Assert.NotNull(PcActuator.SafeUrl("https://example.org/a"));
        Assert.Null(PcActuator.SafeUrl("file:///C:/Windows/System32/cmd.exe"));
        Assert.Null(PcActuator.SafeUrl("javascript:alert(1)"));
        Assert.Null(PcActuator.SafeUrl("not a url"));
    }

    [Fact]
    public void OnlyDocumentsInsideTheUsersFoldersOpen()
    {
        var root = Directory.CreateTempSubdirectory().FullName + Path.DirectorySeparatorChar;
        File.WriteAllText(Path.Combine(root, "notes.pdf"), "x");
        File.WriteAllText(Path.Combine(root, "tool.exe"), "x");
        var roots = new[] { root };
        Assert.Equal(Path.Combine(root, "notes.pdf"), PcActuator.ResolveFile("notes.pdf", roots));
        Assert.Null(PcActuator.ResolveFile("tool.exe", roots));
        Assert.Null(PcActuator.ResolveFile(@"C:\Windows\win.ini", roots));
        Assert.Null(PcActuator.ResolveFile(@"..\notes.pdf", roots));
    }

    [Fact]
    public void TheParameterIsReadFromAnyKnownKey()
    {
        Assert.Equal("40", PcActuator.ParamOf(new JsonObject { ["value"] = 40 }));
        Assert.Equal("https://x.org", PcActuator.ParamOf(new JsonObject { ["url"] = "https://x.org" }));
        Assert.Null(PcActuator.ParamOf(new JsonObject()));
    }
}

public class ChimeTests
{
    [Fact]
    public void ChimesAreSoftAndShort()
    {
        foreach (var kind in Enum.GetValues<ChimeKind>())
        {
            var pcm = Chime.Pcm(kind);
            Assert.InRange(pcm.Length, 44_100 / 10, 44_100 * 2);
            Assert.True(pcm.Max(s => Math.Abs((int)s)) < short.MaxValue * 0.5);   // never loud
            Assert.True(Math.Abs((int)pcm[^1]) < 50);                               // fades to silence
        }
    }
}

public class CompanionTests
{
    [Theory]
    [InlineData("WINWORD", "Essay draft - Word", true)]
    [InlineData("chrome", "Stack Overflow - Google Chrome", true)]
    [InlineData("chrome", "PayPal: Checkout - Google Chrome", false)]
    [InlineData("chrome", "GTBank Internet Banking", false)]
    [InlineData("msedge", "New InPrivate tab - Microsoft Edge", false)]
    [InlineData("KeePassXC", "Passwords.kdbx", false)]
    [InlineData("LockApp", "", false)]
    [InlineData("HopeWatch", "", false)]
    [InlineData("HopeGuard", "Anything", false)]
    [InlineData("chrome", "Sign in - Google Accounts", false)]
    [InlineData(null, "Untitled", false)]
    public void SomeWindowsAreNeverRead(string? app, string title, bool allowed) =>
        Assert.Equal(allowed, Synapse.Agent.Companion.WindowReader.Allowed(app, title));
}
