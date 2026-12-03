using System.Security.Cryptography;
using System.Text;
using Synapse.Agent.Net;

namespace Synapse.Agent.Tests;

public class GoogleSignInTests
{
    [Fact]
    public void PkceChallengeIsTheS256OfTheVerifier()
    {
        var (verifier, challenge) = GoogleSignIn.Pkce();
        Assert.InRange(verifier.Length, 43, 128);                     // RFC 7636 bounds
        Assert.Matches("^[A-Za-z0-9_-]+$", verifier);
        var expected = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.Equal(expected, challenge);
        Assert.NotEqual(verifier, GoogleSignIn.Pkce().Verifier);
    }

    [Fact]
    public void AuthorizeUrlAsksForGoogleWithTheChallengeAndLoopbackRedirect()
    {
        var url = GoogleSignIn.AuthorizeUrl("https://abc.supabase.co/", "CHAL");
        Assert.StartsWith("https://abc.supabase.co/auth/v1/authorize?provider=google", url);
        Assert.Contains("redirect_to=http%3A%2F%2F127.0.0.1%3A53682%2Fcallback", url);
        Assert.Contains("code_challenge=CHAL&code_challenge_method=s256", url);
    }

    [Theory]
    [InlineData("GET /callback?code=abc123 HTTP/1.1", "abc123", null)]
    [InlineData("GET /callback?error=access_denied&error_description=Cancelled HTTP/1.1", null, "Cancelled")]
    [InlineData("GET /favicon.ico HTTP/1.1", null, null)]
    [InlineData("POST /callback?code=abc HTTP/1.1", null, null)]
    [InlineData("GET /callbackx?code=abc HTTP/1.1", null, null)]
    [InlineData("", null, null)]
    public void CallbackIsParsedOnlyFromAGetToTheCallbackPath(string line, string? code, string? error)
    {
        var (c, e) = GoogleSignIn.ParseCallback(line);
        Assert.Equal(code, c);
        Assert.Equal(error, e);
    }
}
