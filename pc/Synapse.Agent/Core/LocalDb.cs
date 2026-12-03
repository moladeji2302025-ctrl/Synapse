using Microsoft.Data.Sqlite;

namespace Synapse.Agent.Core;

/// <summary>An event recorded on the PC; <see cref="Id"/> becomes the server's client_event_id.</summary>
public sealed record QueuedEvent(
    string Id,
    string Category,
    string Type,
    long Ts,
    string? App,
    string? Title,
    string Payload,
    string Context);

/// <summary>
/// The agent's local SQLite store: the upload queue (survives restarts and lost connections)
/// and a small key-value table for checkpoints. Lives in %LOCALAPPDATA%\Synapse\agent.db,
/// readable only by the signed-in Windows user.
/// </summary>
public sealed class LocalDb : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly object _lock = new();

    public LocalDb(string path)
    {
        _db = new SqliteConnection($"Data Source={path}");
        _db.Open();
        Exec("""
            pragma journal_mode = wal;
            create table if not exists queued_events (
                id text primary key, category text not null, type text not null, ts integer not null,
                app text, title text, payload text not null, context text not null,
                uploaded integer not null default 0);
            create index if not exists queued_events_pending on queued_events (uploaded, ts);
            create table if not exists kv (key text primary key, value text not null);
            """);
    }

    private void Exec(string sql, params (string, object?)[] args)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = sql;
            foreach (var (k, v) in args) cmd.Parameters.AddWithValue(k, v ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }
    }

    public void Insert(QueuedEvent e) => Exec(
        "insert or ignore into queued_events (id, category, type, ts, app, title, payload, context) " +
        "values ($id, $c, $t, $ts, $app, $title, $p, $ctx)",
        ("$id", e.Id), ("$c", e.Category), ("$t", e.Type), ("$ts", e.Ts), ("$app", e.App),
        ("$title", e.Title), ("$p", e.Payload), ("$ctx", e.Context));

    public List<QueuedEvent> Oldest(int limit)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "select id, category, type, ts, app, title, payload, context from queued_events " +
                              "where uploaded = 0 order by ts limit $n";
            cmd.Parameters.AddWithValue("$n", limit);
            using var r = cmd.ExecuteReader();
            var list = new List<QueuedEvent>();
            while (r.Read())
            {
                list.Add(new QueuedEvent(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt64(3),
                    r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5),
                    r.GetString(6), r.GetString(7)));
            }
            return list;
        }
    }

    /// <summary>Events of one category recorded since <paramref name="ts"/>, sent or not, oldest first (for local learning).</summary>
    public List<QueuedEvent> Since(string category, long ts)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "select id, category, type, ts, app, title, payload, context from queued_events " +
                              "where category = $c and ts >= $ts order by ts";
            cmd.Parameters.AddWithValue("$c", category);
            cmd.Parameters.AddWithValue("$ts", ts);
            using var r = cmd.ExecuteReader();
            var list = new List<QueuedEvent>();
            while (r.Read())
            {
                list.Add(new QueuedEvent(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt64(3),
                    r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5),
                    r.GetString(6), r.GetString(7)));
            }
            return list;
        }
    }

    public void MarkUploaded(IEnumerable<string> ids)
    {
        foreach (var id in ids) Exec("update queued_events set uploaded = 1 where id = $id", ("$id", id));
    }

    public void Delete(IEnumerable<string> ids)
    {
        foreach (var id in ids) Exec("delete from queued_events where id = $id", ("$id", id));
    }

    /// <summary>Sent events are kept a while for local learning, then removed.</summary>
    public void DeleteUploadedBefore(long ts) =>
        Exec("delete from queued_events where uploaded = 1 and ts < $ts", ("$ts", ts));

    public void DeleteCategory(string category) =>
        Exec("delete from queued_events where category = $c", ("$c", category));

    /// <summary>Everything recorded, and all checkpoints; this PC's device id and last user stay.</summary>
    public void DeleteAll() => Exec(
        "delete from queued_events; delete from kv where key not in ('device_id', 'device_registered_for', 'last_user', 'chimes');");

    public int PendingCount()
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "select count(*) from queued_events where uploaded = 0";
            return Convert.ToInt32(cmd.ExecuteScalar());
        }
    }

    public string? Get(string key)
    {
        lock (_lock)
        {
            using var cmd = _db.CreateCommand();
            cmd.CommandText = "select value from kv where key = $k";
            cmd.Parameters.AddWithValue("$k", key);
            return cmd.ExecuteScalar() as string;
        }
    }

    public void Put(string key, string? value)
    {
        if (value is null) Exec("delete from kv where key = $k", ("$k", key));
        else Exec("insert into kv (key, value) values ($k, $v) on conflict (key) do update set value = $v",
            ("$k", key), ("$v", value));
    }

    public void Dispose() => _db.Dispose();
}
