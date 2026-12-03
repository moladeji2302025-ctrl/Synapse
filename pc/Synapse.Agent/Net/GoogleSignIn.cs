using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;

namespace Synapse.Agent.Net;

/// <summary>
/// "Continue with Google" for the PC agent, through Supabase Auth's Google provider with PKCE
/// (RFC 7636) and a loopback redirect (RFC 8252): the browser signs in with Google, Supabase
/// sends it back to http://127.0.0.1:53682/callback with a one-time code, and the agent trades
/// that code plus its secret verifier for a session. Google's tokens never reach the agent; the
/// code is useless without the verifier, which never leaves this process.
///
/// The redirect must be on the project's allow list (Authentication → URL Configuration →
/// Redirect URLs): http://127.0.0.1:53682/callback
/// </summary>
public static class GoogleSignIn
{
    public const int Port = 53682;
    public static string RedirectUri => $"http://127.0.0.1:{Port}/callback";
    private static readonly TimeSpan Wait = TimeSpan.FromMinutes(5);

    /// <summary>The PKCE pair: a random verifier and its S256 challenge.</summary>
    public static (string Verifier, string Challenge) Pkce()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(48));
        return (verifier, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    public static string AuthorizeUrl(string baseUrl, string challenge) =>
        $"{baseUrl.TrimEnd('/')}/auth/v1/authorize?provider=google" +
        $"&redirect_to={Uri.EscapeDataString(RedirectUri)}" +
        $"&code_challenge={challenge}&code_challenge_method=s256";

    /// <summary>The code (or the error) from the first request line of the redirect.</summary>
    public static (string? Code, string? Error) ParseCallback(string requestLine)
    {
        var parts = requestLine.Split(' ');
        if (parts.Length < 2 || parts[0] != "GET") return (null, null);
        var target = parts[1];
        var q = target.IndexOf('?');
        if ((q < 0 ? target : target[..q]) != "/callback") return (null, null);
        var query = HttpUtility.ParseQueryString(q < 0 ? "" : target[(q + 1)..]);
        var code = query["code"];
        var error = query["error_description"] ?? query["error"];
        return (string.IsNullOrEmpty(code) ? null : code, error);
    }

    /// <summary>Signs in with Google in the browser. Null when the user closed it or took too long.</summary>
    public static async Task<Session?> Run(SupabaseApi api, CancellationToken cancel = default)
    {
        var (verifier, challenge) = Pkce();
        var listener = new TcpListener(IPAddress.Loopback, Port);
        try { listener.Start(); }
        catch (SocketException) { throw new IOException($"Port {Port} is in use"); }
        try
        {
            Process.Start(new ProcessStartInfo(AuthorizeUrl(api.BaseUrl, challenge)) { UseShellExecute = true });
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(Wait);
            while (true)
            {
                TcpClient client;
                try { client = await listener.AcceptTcpClientAsync(timeout.Token); }
                catch (OperationCanceledException) { return null; }
                using (client)
                {
                    var stream = client.GetStream();
                    stream.ReadTimeout = 5000;
                    var line = await ReadLine(stream);
                    var (code, error) = ParseCallback(line);
                    if (code is null && error is null) { await Reply(stream, 404, ""); continue; } // favicon and the like
                    await Reply(stream, 200, code is not null ? "Signed in. You can close this tab." : "Sign-in was cancelled. You can close this tab.");
                    if (code is null) throw new IOException(error ?? "Google sign-in failed");
                    return await api.ExchangeCode(code, verifier);
                }
            }
        }
        finally { listener.Stop(); }
    }

    private static async Task<string> ReadLine(NetworkStream stream)
    {
        var buf = new byte[8192];
        var sb = new StringBuilder();
        while (sb.Length < 8192)
        {
            var n = await stream.ReadAsync(buf);
            if (n == 0) break;
            sb.Append(Encoding.ASCII.GetString(buf, 0, n));
            var end = sb.ToString().IndexOf("\r\n", StringComparison.Ordinal);
            if (end >= 0) return sb.ToString(0, end);
        }
        return sb.ToString();
    }

    private static async Task Reply(NetworkStream stream, int status, string text)
    {
        var html = $"<!doctype html><meta charset=utf-8><title>Synapse</title><body style=\"font:16px 'Segoe UI',sans-serif;background:#F1F0FB;color:#1E2235;display:grid;place-items:center;height:90vh\">{WebUtility.HtmlEncode(text)}";
        var body = Encoding.UTF8.GetBytes(html);
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\nContent-Type: text/html; charset=utf-8\r\n" +
            $"Content-Length: {body.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head);
        await stream.WriteAsync(body);
    }

    private static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
