using System.Text.Json;
using System.Text.Json.Nodes;

namespace Synapse.Agent.Core;

/// <summary>
/// The single way into the queue. Drops anything whose category is off, so a collector that
/// fires a moment after its switch went off records nothing, and adds the shared context
/// (weekday, hour, month, platform) that the learners read.
/// </summary>
public sealed class Recorder
{
    private static readonly string[] NeverRecorded =
        ["password", "pin", "passcode", "cvv", "card_number", "clipboard", "typed_text", "keystrokes"];

    private readonly ConsentStore _consent;
    private readonly LocalDb _db;

    /// <summary>Raised after an event is queued (so only for consented categories); the PC rule engine listens.</summary>
    public event Action<QueuedEvent>? Recorded;

    public Recorder(ConsentStore consent, LocalDb db)
    {
        _consent = consent;
        _db = db;
    }

    public bool Record(PcCategory category, string type, DateTimeOffset ts, JsonObject payload,
        string? app = null, string? title = null, string? id = null)
    {
        if (!_consent.IsEnabled(category)) return false;
        // Defence in depth, matching the server's check: these keys never leave a collector.
        foreach (var k in NeverRecorded) payload.Remove(k);

        var local = ts.ToLocalTime();
        var context = new JsonObject
        {
            ["weekday"] = ((int)local.DayOfWeek + 6) % 7 + 1,   // ISO, Monday = 1
            ["hour"] = local.Hour,
            ["month"] = local.Month,
            ["device_platform"] = "pc",
        };
        var e = new QueuedEvent(
            id ?? Guid.NewGuid().ToString(),
            category.Key(),
            type,
            ts.ToUnixTimeMilliseconds(),
            app,
            title,
            payload.ToJsonString(),
            context.ToJsonString());
        _db.Insert(e);
        Recorded?.Invoke(e);
        return true;
    }

    /// <summary>A stable id from content, so re-reading the same thing never queues it twice.</summary>
    public static string StableId(string text)
    {
        var hash = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(text));
        hash[6] = (byte)((hash[6] & 0x0F) | 0x30);   // version 3 (name-based), as Java's nameUUIDFromBytes
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(ToGuidOrder(hash)).ToString();
    }

    private static byte[] ToGuidOrder(byte[] b) =>
        [b[3], b[2], b[1], b[0], b[5], b[4], b[7], b[6], b[8], b[9], b[10], b[11], b[12], b[13], b[14], b[15]];

    public static JsonObject Obj(object values) =>
        JsonSerializer.SerializeToNode(values)!.AsObject();
}
