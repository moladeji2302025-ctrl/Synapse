using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Synapse.Agent.Net;

public sealed record Session(string UserId, string AccessToken, string RefreshToken, long ExpiresAt);

public sealed class ApiException(int code, string body) : IOException($"HTTP {code}: {body}")
{
    public int Code { get; } = code;
    public string Body { get; } = body;

    /// <summary>A request the server will refuse however often it is retried.</summary>
    public bool IsPermanent => Code is >= 400 and < 500 and not (401 or 408 or 429);
}

/// <summary>
/// Supabase over HTTPS: Auth for sign-in, PostgREST for rows. Every row request carries the
/// user's own token, so row-level security decides what it may touch. Only the public anon key
/// is in the agent; the service key never is.
/// </summary>
public sealed class SupabaseApi
{
    private readonly string _base;
    private readonly string _anonKey;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    public SupabaseApi(string baseUrl, string anonKey)
    {
        _base = baseUrl.TrimEnd('/');
        _anonKey = anonKey;
    }

    public bool Configured => _base.Length > 0 && _anonKey.Length > 0;
    public string BaseUrl => _base;
    public string AnonKey => _anonKey;

    public async Task<Session> SignIn(string email, string password) =>
        SessionFrom(await Send(HttpMethod.Post, "/auth/v1/token?grant_type=password",
            new JsonObject { ["email"] = email, ["password"] = password }.ToJsonString()))
        ?? throw new IOException("No session in sign-in response");

    public async Task<Session?> SignUp(string email, string password) =>
        SessionFrom(await Send(HttpMethod.Post, "/auth/v1/signup",
            new JsonObject { ["email"] = email, ["password"] = password }.ToJsonString()));

    /// <summary>Trades a PKCE code from the Google sign-in redirect for a session (GoogleSignIn).</summary>
    public async Task<Session> ExchangeCode(string code, string verifier) =>
        SessionFrom(await Send(HttpMethod.Post, "/auth/v1/token?grant_type=pkce",
            new JsonObject { ["auth_code"] = code, ["code_verifier"] = verifier }.ToJsonString()))
        ?? throw new IOException("No session in sign-in response");

    /// <summary>Whether the project has a sign-in provider (e.g. "google") switched on.</summary>
    public async Task<bool> ProviderEnabled(string provider)
    {
        var o = JsonNode.Parse(await Send(HttpMethod.Get, "/auth/v1/settings", null))?["external"]?[provider];
        return o is JsonValue v && v.TryGetValue<bool>(out var on) && on;
    }

    public async Task<Session> Refresh(string refreshToken) =>
        SessionFrom(await Send(HttpMethod.Post, "/auth/v1/token?grant_type=refresh_token",
            new JsonObject { ["refresh_token"] = refreshToken }.ToJsonString()))
        ?? throw new IOException("No session in refresh response");

    public Task Upsert(Session s, string table, string onConflict, JsonArray rows, bool ignoreDuplicates) =>
        Send(HttpMethod.Post, $"/rest/v1/{table}?on_conflict={onConflict}", rows.ToJsonString(), s,
            ("Prefer", $"resolution={(ignoreDuplicates ? "ignore-duplicates" : "merge-duplicates")},return=minimal"));

    public async Task<JsonArray> Select(Session s, string table, string query) =>
        JsonNode.Parse(await Send(HttpMethod.Get, $"/rest/v1/{table}?{query}", null, s))!.AsArray();

    public Task Patch(Session s, string table, string filter, JsonObject values) =>
        Send(HttpMethod.Patch, $"/rest/v1/{table}?{filter}", values.ToJsonString(), s, ("Prefer", "return=minimal"));

    /// <summary>Calls a database function (PostgREST RPC) as the user.</summary>
    public Task Rpc(Session s, string name, JsonObject args) =>
        Send(HttpMethod.Post, $"/rest/v1/rpc/{name}", args.ToJsonString(), s);

    /// <summary>Calls an Edge Function as the user and returns its JSON reply.</summary>
    public async Task<JsonNode?> CallFunction(Session s, string name, JsonObject body) =>
        JsonNode.Parse(await Send(HttpMethod.Post, $"/functions/v1/{name}", body.ToJsonString(), s));

    /// <summary>Deletes the account (and by cascade every row) through the delete-account function.</summary>
    public Task DeleteAccount(Session s) => Send(HttpMethod.Post, "/functions/v1/delete-account", "{}", s);

    private async Task<string> Send(HttpMethod method, string path, string? body, Session? s = null,
        params (string, string)[] headers)
    {
        using var req = new HttpRequestMessage(method, _base + path);
        req.Headers.Add("apikey", _anonKey);
        if (s is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.AccessToken);
        foreach (var (k, v) in headers) req.Headers.TryAddWithoutValidation(k, v);
        if (body is not null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var res = await Http.SendAsync(req);
        var text = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode) throw new ApiException((int)res.StatusCode, text);
        return text;
    }

    private static Session? SessionFrom(string text)
    {
        var o = JsonNode.Parse(text)?.AsObject();
        var access = o?["access_token"]?.GetValue<string>();
        var refresh = o?["refresh_token"]?.GetValue<string>();
        var user = o?["user"]?["id"]?.GetValue<string>();
        if (access is null || refresh is null || user is null) return null;
        var expiresIn = o!["expires_in"]?.GetValue<long>() ?? 3600;
        return new Session(user, access, refresh, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + expiresIn * 1000);
    }

    public static string AuthError(ApiException e)
    {
        try
        {
            var o = JsonNode.Parse(e.Body)?.AsObject();
            foreach (var k in new[] { "error_description", "msg", "message" })
                if (o?[k] is JsonValue v) return v.ToString();
        }
        catch (JsonException) { }
        return $"Error {e.Code}";
    }
}
