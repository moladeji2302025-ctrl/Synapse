using System.Text.Json.Nodes;
using Synapse.Agent.Core;

namespace Synapse.Agent.Net;

/// <summary>
/// Pushes this PC's state in a fixed order: a fresh token, the device row (platform "pc"), the
/// PC consent switches, then queued events oldest first. Consent goes first so the server's
/// consent check sees the same switches the PC recorded under. Only the PC's own categories are
/// written, so the phone's switches are never touched from here.
/// </summary>
public sealed class Sync
{
    private const int Batch = 200;
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private readonly AgentGraph _g;

    public Sync(AgentGraph g) => _g = g;

    public async Task<int> Run()
    {
        if (!await Gate.WaitAsync(0)) return 0;
        try
        {
            var session = await FreshSession();
            if (session is null) return 0;
            await EnsureDevice(session);
            await AdoptConsent(session);
            await PushConsent(session);

            var uploaded = 0;
            while (true)
            {
                var batch = _g.Db.Oldest(Batch);
                if (batch.Count == 0) break;
                try
                {
                    await Send(session, batch);
                    _g.Db.MarkUploaded(batch.Select(e => e.Id));
                    uploaded += batch.Count;
                }
                catch (ApiException e) when (e.IsPermanent)
                {
                    uploaded += await OneByOne(session, batch);
                }
            }
            _g.Session.LastUpload = DateTimeOffset.UtcNow;
            _g.Db.DeleteUploadedBefore(DateTimeOffset.UtcNow.AddDays(-56).ToUnixTimeMilliseconds());
            return uploaded;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>The signed-in session with a token good for at least another minute, or null.</summary>
    public async Task<Session?> FreshSession()
    {
        var s = _g.Session.Current;
        if (s is null || !_g.Api.Configured) return null;
        if (s.ExpiresAt - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() > 60_000) return s;
        try
        {
            var fresh = await _g.Api.Refresh(s.RefreshToken);
            _g.Session.Save(fresh);
            return fresh;
        }
        catch (ApiException e) when (e.IsPermanent)
        {
            // Refresh token revoked or expired: sign in again. The queue stays.
            _g.Session.Save(null);
            return null;
        }
    }

    private async Task EnsureDevice(Session s)
    {
        if (_g.Session.DeviceRegisteredFor == s.UserId) return;
        var row = new JsonObject
        {
            ["id"] = _g.Session.DeviceId,
            ["user_id"] = s.UserId,
            ["platform"] = "pc",
            ["name"] = Environment.MachineName,
        };
        await _g.Api.Upsert(s, "devices", "id", [row], ignoreDuplicates: true);
        _g.Session.DeviceRegisteredFor = s.UserId;
    }

    /// <summary>
    /// A PC switch the user turned off on the web, after its last change here, is turned off here
    /// too (and its queued events removed). Turning a switch on only ever happens on the PC itself.
    /// </summary>
    private async Task AdoptConsent(Session s)
    {
        var keys = string.Join(",", Enum.GetValues<PcCategory>().Select(c => c.Key()));
        var rows = await _g.Api.Select(s, "consent_settings", $"select=category,enabled,updated_at&category=in.({keys})");
        foreach (var row in rows)
        {
            if (row?["enabled"]?.GetValue<bool>() != false) continue;
            var key = row["category"]?.GetValue<string>();
            var match = Enum.GetValues<PcCategory>().Where(x => x.Key() == key).ToList();
            if (match.Count == 0) continue;
            var c = match[0];
            if (!_g.Consent.IsEnabled(c)) continue;
            if (!DateTimeOffset.TryParse(row["updated_at"]?.GetValue<string>(), out var at)) continue;
            if (at.ToUnixTimeMilliseconds() <= _g.Consent.ChangedAt(c)) continue;
            _g.Consent.Set(c, false);
            _g.Db.DeleteCategory(c.Key());
            if (c == PcCategory.ActiveWindow) _g.PauseWindow();
        }
    }

    private async Task PushConsent(Session s)
    {
        var rows = new JsonArray();
        foreach (var c in Enum.GetValues<PcCategory>())
        {
            rows.Add(new JsonObject { ["user_id"] = s.UserId, ["category"] = c.Key(), ["enabled"] = _g.Consent.IsEnabled(c) });
        }
        await _g.Api.Upsert(s, "consent_settings", "user_id,category", rows, ignoreDuplicates: false);
    }

    private Task Send(Session s, IEnumerable<QueuedEvent> batch)
    {
        var rows = new JsonArray();
        foreach (var e in batch)
        {
            rows.Add(new JsonObject
            {
                ["client_event_id"] = e.Id,
                ["user_id"] = s.UserId,
                ["device_id"] = _g.Session.DeviceId,
                ["category"] = e.Category,
                ["type"] = e.Type,
                ["ts"] = DateTimeOffset.FromUnixTimeMilliseconds(e.Ts).ToString("o"),
                ["app"] = e.App,
                ["title"] = e.Title,
                ["payload"] = JsonNode.Parse(e.Payload),
                ["context"] = JsonNode.Parse(e.Context),
            });
        }
        return _g.Api.Upsert(s, "events", "user_id,client_event_id", rows, ignoreDuplicates: true);
    }

    /// <summary>A refused batch: send each event alone so one bad row cannot block the queue.</summary>
    private async Task<int> OneByOne(Session s, List<QueuedEvent> batch)
    {
        var sent = 0;
        foreach (var e in batch)
        {
            try
            {
                await Send(s, [e]);
                _g.Db.MarkUploaded([e.Id]);
                sent++;
            }
            catch (ApiException ex) when (ex.IsPermanent)
            {
                _g.Db.Delete([e.Id]);
            }
        }
        return sent;
    }
}
