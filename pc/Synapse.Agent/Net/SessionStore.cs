using System.Text.Json;
using Synapse.Agent.Core;

namespace Synapse.Agent.Net;

/// <summary>The signed-in session (DPAPI-encrypted), this PC's device id and upload marks.</summary>
public sealed class SessionStore
{
    private readonly SecureStore _secure;
    private readonly LocalDb _db;

    public event Action? Changed;

    public SessionStore(SecureStore secure, LocalDb db)
    {
        _secure = secure;
        _db = db;
    }

    public Session? Current
    {
        get
        {
            var text = _secure.Get("session");
            if (text is null) return null;
            try { return JsonSerializer.Deserialize<Session>(text); }
            catch (JsonException) { return null; }
        }
    }

    public void Save(Session? s)
    {
        _secure.Put("session", s is null ? null : JsonSerializer.Serialize(s));
        if (s is not null) _db.Put("last_user", s.UserId);
        Changed?.Invoke();
    }

    public string? LastUserId => _db.Get("last_user");

    /// <summary>Chosen once per install (and again for a new user), so the server sees one device.</summary>
    public string DeviceId
    {
        get
        {
            var id = _db.Get("device_id");
            if (id is not null) return id;
            id = Guid.NewGuid().ToString();
            _db.Put("device_id", id);
            return id;
        }
    }

    public void ResetDeviceId()
    {
        _db.Put("device_id", null);
        _db.Put("device_registered_for", null);
    }

    public string? DeviceRegisteredFor
    {
        get => _db.Get("device_registered_for");
        set => _db.Put("device_registered_for", value);
    }

    public DateTimeOffset? LastUpload
    {
        get => long.TryParse(_db.Get("last_upload"), out var ms) ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
        set => _db.Put("last_upload", value?.ToUnixTimeMilliseconds().ToString());
    }
}
