using System.Text.Json.Nodes;
using Synapse.Agent.Collect;
using Synapse.Agent.Core;

namespace Synapse.Agent.Tests;

public class FocusTrackerTests
{
    [Fact]
    public void ASwitchEndsTheSession()
    {
        var t = new FocusTracker();
        Assert.Null(t.Sample("code", "main.cs", 0));
        Assert.Null(t.Sample("code", "main.cs", 5_000));                 // unchanged
        var s = t.Sample("chrome", "Docs", 60_000);
        Assert.Equal(new WindowSession("code", "main.cs", 0, 60_000), s);
    }

    [Fact]
    public void AltTabFlicksAreDropped()
    {
        var t = new FocusTracker();
        t.Sample("code", null, 0);
        t.Sample("explorer", null, 10_000);
        Assert.Null(t.Sample("code", null, 11_000));                     // explorer for 1 s
    }

    [Fact]
    public void IdleEndsTheSessionAndNothingIsInFocus()
    {
        var t = new FocusTracker();
        t.Sample("word", "Essay", 0);
        Assert.Equal(30_000, t.Pause(30_000)!.End);
        Assert.Null(t.Pause(40_000));
        Assert.Null(t.Sample("word", "Essay", 50_000));                  // a new session starts
        Assert.Equal(50_000, t.Sample("word", "Essay 2", 90_000)!.Start);
    }
}

public class PresenceTests
{
    [Fact]
    public void IdleIsDatedFromTheLastInput()
    {
        var m = new PresenceMachine();
        Assert.Null(m.Update(60_000, 1_000_000));
        var idle = m.Update(PresenceMachine.IdleAfterMs + 1_000, 2_000_000);
        Assert.Equal((Presence.Idle, 2_000_000 - PresenceMachine.IdleAfterMs - 1_000), idle);
        Assert.Null(m.Update(PresenceMachine.IdleAfterMs * 2, 2_100_000));
        Assert.Equal(Presence.Active, m.Update(500, 3_000_000)!.Value.State);
    }
}

public class AvTests
{
    [Fact]
    public void StartsAndStopsAreDiffed()
    {
        var before = new HashSet<(string, string)> { ("microphone", "Teams") };
        var now = new[]
        {
            new AvUse("microphone", "Teams", 10, 20),        // stopped
            new AvUse("camera", "Zoom", 30, 0),              // in use
            new AvUse("camera", "Old", 0, 0),                // never used
        };
        var changes = AvDiff.Changes(before, now);
        Assert.Contains(("camera", "Zoom", true), changes);
        Assert.Contains(("microphone", "Teams", false), changes);
        Assert.Equal(2, changes.Count);
    }
}

public class PrivacyTests
{
    [Theory]
    [InlineData("Bank - Personal - Microsoft Edge InPrivate", null)]
    [InlineData("New Incognito tab - Google Chrome", null)]
    [InlineData("  ", null)]
    [InlineData(" Essay.docx - Word ", "Essay.docx - Word")]
    public void PrivateTitlesAreNotRecorded(string title, string? expected) =>
        Assert.Equal(expected, Privacy.SafeTitle(title));
}

public class RecorderTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("synapse-test").FullName;

    [Fact]
    public void NothingIsRecordedWhileACategoryIsOffAndForbiddenKeysNeverAre()
    {
        var consent = new ConsentStore(_dir);
        using var db = new LocalDb(Path.Combine(_dir, "t.db"));
        var r = new Recorder(consent, db);
        Assert.False(r.Record(PcCategory.Files, "file", DateTimeOffset.UtcNow, new JsonObject { ["name"] = "a.txt" }));
        Assert.Equal(0, db.PendingCount());

        consent.Set(PcCategory.Files, true);
        Assert.True(r.Record(PcCategory.Files, "file", DateTimeOffset.UtcNow,
            new JsonObject { ["name"] = "a.txt", ["password"] = "x", ["typed_text"] = "y" }));
        var e = Assert.Single(db.Oldest(10));
        Assert.Equal("pc_files", e.Category);
        Assert.DoesNotContain("password", e.Payload);
        Assert.DoesNotContain("typed_text", e.Payload);
        Assert.Contains("\"device_platform\":\"pc\"", e.Context);
    }

    [Fact]
    public void StableIdsMatchJavasNameUuid()
    {
        // java.util.UUID.nameUUIDFromBytes("abc".getBytes()), so PC and phone ids agree in form.
        Assert.Equal("90015098-3cd2-3fb0-9696-3f7d28e17f72", Recorder.StableId("abc"));
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }
}
