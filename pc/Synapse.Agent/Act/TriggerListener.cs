using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using Synapse.Agent.Net;

namespace Synapse.Agent.Act;

/// <summary>
/// Receives cross-device triggers addressed to this PC: inserts on device_triggers through
/// Supabase Realtime (Phoenix channels over a WebSocket), with a poll every minute as the
/// fallback, so a dropped socket only delays a trigger. Each trigger is handled once: marked
/// delivered, run at its level (ask, or announce with Cancel), and closed with its outcome.
/// </summary>
public sealed class TriggerListener : IDisposable
{
    private readonly AgentGraph _g;
    private readonly SynchronizationContext _ui;
    private readonly HashSet<string> _seen = [];
    private readonly CancellationTokenSource _stop = new();
    private int _ref;

    public TriggerListener(AgentGraph g, SynchronizationContext ui)
    {
        _g = g;
        _ui = ui;
    }

    public void Start()
    {
        _ = Task.Run(SocketLoop);
        _ = Task.Run(PollLoop);
    }

    private async Task PollLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            try { await Poll(); }
            catch (Exception e) when (e is IOException or HttpRequestException or TaskCanceledException) { }
            await Task.Delay(TimeSpan.FromMinutes(1), _stop.Token).ContinueWith(_ => { });
        }
    }

    private async Task Poll()
    {
        var s = await _g.Sync.FreshSession();
        if (s is null || _g.Session.DeviceRegisteredFor != s.UserId) return;
        var rows = await _g.Api.Select(s, "device_triggers",
            $"select=*&target_device_id=eq.{_g.Session.DeviceId}&done_at=is.null&order=created_at");
        foreach (var row in rows) if (row is JsonObject o) await Handle(s, o);
    }

    private async Task SocketLoop()
    {
        while (!_stop.IsCancellationRequested)
        {
            try { await RunSocket(); }
            catch (Exception e) when (e is WebSocketException or IOException or HttpRequestException or OperationCanceledException) { }
            await Task.Delay(TimeSpan.FromSeconds(15), _stop.Token).ContinueWith(_ => { });
        }
    }

    private async Task RunSocket()
    {
        var s = await _g.Sync.FreshSession();
        if (s is null || !_g.Api.Configured || _g.Session.DeviceRegisteredFor != s.UserId)
        {
            await Task.Delay(TimeSpan.FromMinutes(1), _stop.Token);
            return;
        }
        var wsUrl = _g.Api.BaseUrl.Replace("https://", "wss://").Replace("http://", "ws://") +
                    $"/realtime/v1/websocket?apikey={_g.Api.AnonKey}&vsn=1.0.0";
        using var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri(wsUrl), _stop.Token);

        var topic = $"realtime:pc-{_g.Session.DeviceId}";
        await SendJson(ws, new JsonObject
        {
            ["topic"] = topic,
            ["event"] = "phx_join",
            ["ref"] = NextRef(),
            ["join_ref"] = "1",
            ["payload"] = new JsonObject
            {
                ["access_token"] = s.AccessToken,
                ["config"] = new JsonObject
                {
                    ["postgres_changes"] = new JsonArray(new JsonObject
                    {
                        ["event"] = "INSERT",
                        ["schema"] = "public",
                        ["table"] = "device_triggers",
                        ["filter"] = $"target_device_id=eq.{_g.Session.DeviceId}",
                    }),
                },
            },
        });

        using var beat = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        _ = Task.Run(async () =>
        {
            while (!beat.IsCancellationRequested && ws.State == WebSocketState.Open)
            {
                await Task.Delay(TimeSpan.FromSeconds(25), beat.Token).ContinueWith(_ => { });
                if (beat.IsCancellationRequested) break;
                await SendJson(ws, new JsonObject { ["topic"] = "phoenix", ["event"] = "heartbeat", ["payload"] = new JsonObject(), ["ref"] = NextRef() });
                // Keep the channel's token fresh; Realtime re-checks RLS with it.
                var fresh = await _g.Sync.FreshSession();
                if (fresh is not null)
                    await SendJson(ws, new JsonObject { ["topic"] = topic, ["event"] = "access_token", ["payload"] = new JsonObject { ["access_token"] = fresh.AccessToken }, ["ref"] = NextRef() });
            }
        });

        try
        {
            var buffer = new byte[64 * 1024];
            while (ws.State == WebSocketState.Open && !_stop.IsCancellationRequested)
            {
                var msg = await Receive(ws, buffer);
                if (msg is null) break;
                var o = JsonNode.Parse(msg)?.AsObject();
                if (o?["event"]?.GetValue<string>() != "postgres_changes") continue;
                if (o["payload"]?["data"]?["record"] is JsonObject record)
                {
                    var session = await _g.Sync.FreshSession();
                    if (session is not null) await Handle(session, record);
                }
            }
        }
        finally
        {
            beat.Cancel();
        }
    }

    private async Task Handle(Session s, JsonObject row)
    {
        var id = row["id"]?.GetValue<string>();
        if (id is null) return;
        lock (_seen) if (!_seen.Add(id)) return;

        var action = row["action"]?.GetValue<string>() ?? "";
        var level = row["level"]?.GetValue<string>() ?? "ask_first";
        var param = PcActuator.ParamOf(row["params"]);
        var filter = $"id=eq.{id}";
        var now = () => DateTimeOffset.UtcNow.ToString("o");

        await _g.Api.Patch(s, "device_triggers", filter, new JsonObject { ["delivered_at"] = now() });

        if (DateTimeOffset.TryParse(row["expires_at"]?.GetValue<string>(), out var expires) && expires < DateTimeOffset.UtcNow)
        {
            await Close(s, filter, "expired");
            return;
        }
        if (!PcActuator.Actions.Contains(action))
        {
            await Close(s, filter, "failed");
            return;
        }

        var title = PcActuator.Describe(action, param);
        var answer = await PromptForm.On(_ui, () => level == "always"
            ? PromptForm.Announce(title)
            : PromptForm.Ask(title, speak: level == "ask_first"));

        var go = level == "always" ? answer == PromptAnswer.Timeout : answer == PromptAnswer.Yes;
        if (!go)
        {
            await Close(s, filter, level == "always" ? "cancelled" : answer == PromptAnswer.No ? "rejected" : "expired");
            return;
        }
        var ok = await PcActuator.Run(action, param);
        Chime.Play(ok ? ChimeKind.Done : ChimeKind.Soft);
        await Close(s, filter, ok ? "executed" : "failed");
    }

    private Task Close(Session s, string filter, string outcome) =>
        _g.Api.Patch(s, "device_triggers", filter, new JsonObject
        {
            ["done_at"] = DateTimeOffset.UtcNow.ToString("o"),
            ["outcome"] = outcome,
        });

    private string NextRef() => Interlocked.Increment(ref _ref).ToString();

    private static async Task SendJson(ClientWebSocket ws, JsonObject o)
    {
        var bytes = Encoding.UTF8.GetBytes(o.ToJsonString());
        await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
    }

    private static async Task<string?> Receive(ClientWebSocket ws, byte[] buffer)
    {
        using var ms = new MemoryStream();
        while (true)
        {
            var r = await ws.ReceiveAsync(buffer, CancellationToken.None);
            if (r.MessageType == WebSocketMessageType.Close) return null;
            ms.Write(buffer, 0, r.Count);
            if (r.EndOfMessage) return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }
}
