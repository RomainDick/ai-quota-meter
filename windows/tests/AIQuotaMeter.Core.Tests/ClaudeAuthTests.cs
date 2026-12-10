using System.Net.Sockets;
using System.Text;
using AIQuotaMeter.Core;

namespace AIQuotaMeter.Core.Tests;

public class ClaudeAuthTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static ClaudeSession Session(string refresh, DateTimeOffset expires) => new("access-" + refresh, refresh, expires, Now.AddDays(30));

    [Fact]
    public void ParsesTokenReplyAndKeepsEarliestRefreshExpiry()
    {
        var previous = new ClaudeSession("a", "r-old", Now, Now.AddDays(10));
        var session = ClaudeOAuth.ParseSession("{\"access_token\":\"a2\",\"expires_in\":28800,\"refresh_token_expires_in\":2592000}", previous, Now)!;
        Assert.Equal("a2", session.AccessToken);
        Assert.Equal("r-old", session.RefreshToken);
        Assert.Equal(Now.AddHours(8), session.ExpiresAt);
        Assert.Equal(Now.AddDays(10), session.RefreshExpiresAt);
        Assert.Null(ClaudeOAuth.ParseSession("{\"access_token\":\"a2\",\"expires_in\":10}", null, Now));
    }

    [Fact]
    public void SessionSerializationRoundTrips()
    {
        var session = Session("r", Now.AddHours(1));
        Assert.Equal(session, ClaudeSession.Deserialize(session.Serialize()));
    }

    [Fact]
    public async Task ValidTokenIsUsedWithoutRenewal()
    {
        using var dir = new TempDir();
        var store = new MemorySecretStore();
        var renewals = 0;
        var credentials = new ClaudeCredentials(store, dir.Preferences(), Path.Combine(dir.Path, "none"), _ => { renewals++; return Task.FromResult<Renewal>(new Renewal.Failed()); });
        credentials.Save(Session("r1", Now.AddHours(2)));

        var result = await credentials.AccessTokenAsync(Now);

        Assert.Equal("access-r1", result.Token);
        Assert.Equal(0, renewals);
    }

    [Fact]
    public async Task ExpiringTokenIsRenewedAndStored()
    {
        using var dir = new TempDir();
        var store = new MemorySecretStore();
        var credentials = new ClaudeCredentials(store, dir.Preferences(), Path.Combine(dir.Path, "none"), _ => Task.FromResult<Renewal>(new Renewal.Renewed(Session("r2", Now.AddHours(8)))));
        credentials.Save(Session("r1", Now.AddSeconds(30)));

        var result = await credentials.AccessTokenAsync(Now);

        Assert.Equal("access-r2", result.Token);
        Assert.Equal("r2", ClaudeSession.Deserialize(store.Secret!)!.RefreshToken);
    }

    [Fact]
    public async Task RejectedRenewalExpiresTheLogin()
    {
        using var dir = new TempDir();
        var store = new MemorySecretStore();
        var preferences = dir.Preferences();
        var credentials = new ClaudeCredentials(store, preferences, Path.Combine(dir.Path, "none"), _ => Task.FromResult<Renewal>(new Renewal.Rejected()));
        credentials.Save(Session("r1", Now.AddSeconds(-30)));

        var result = await credentials.AccessTokenAsync(Now);

        Assert.Equal(ClaudeCredentialProblem.LoginExpired, result.Problem);
        Assert.Null(store.Secret);
        Assert.Equal(ClaudeCredentialProblem.LoginExpired, (await credentials.AccessTokenAsync(Now)).Problem);
    }

    [Fact]
    public async Task FailedRenewalKeepsTokenWhileStillValid()
    {
        using var dir = new TempDir();
        var store = new MemorySecretStore();
        var credentials = new ClaudeCredentials(store, dir.Preferences(), Path.Combine(dir.Path, "none"), _ => Task.FromResult<Renewal>(new Renewal.Failed()));
        credentials.Save(Session("r1", Now.AddSeconds(30)));

        Assert.Equal("access-r1", (await credentials.AccessTokenAsync(Now)).Token);
        Assert.Equal(ClaudeCredentialProblem.RenewalFailed, (await credentials.AccessTokenAsync(Now.AddMinutes(1))).Problem);
    }

    [Fact]
    public async Task FallsBackToValidClaudeCodeToken()
    {
        using var dir = new TempDir();
        var expires = Now.AddHours(1).ToUnixTimeMilliseconds();
        var file = dir.File(".credentials.json", "{\"claudeAiOauth\":{\"accessToken\":\"cc-token\",\"refreshToken\":\"x\",\"expiresAt\":" + expires + "}}");
        var credentials = new ClaudeCredentials(new MemorySecretStore(), dir.Preferences(), file, _ => Task.FromResult<Renewal>(new Renewal.Failed()));

        Assert.Equal("cc-token", (await credentials.AccessTokenAsync(Now)).Token);
        Assert.Equal(ClaudeCredentialProblem.NotLoggedIn, (await credentials.AccessTokenAsync(Now.AddHours(2))).Problem);
    }

    [Fact]
    public async Task CallbackServerReturnsCodeForMatchingState()
    {
        using var server = new CallbackServer("/callback", "s1");
        var port = server.Start();

        var wrongPath = await Get(port, "/favicon.ico");
        var wrongState = await Get(port, "/callback?code=c&state=bad");
        var accepted = await Get(port, "/callback?code=the-code&state=s1");

        Assert.StartsWith("HTTP/1.1 404", wrongPath);
        Assert.StartsWith("HTTP/1.1 400", wrongState);
        Assert.StartsWith("HTTP/1.1 200", accepted);
        Assert.Contains("connecté à Claude", System.Net.WebUtility.HtmlDecode(accepted));
        Assert.Equal("the-code", await server.Code.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task CallbackServerReportsDenial()
    {
        using var server = new CallbackServer("/callback", "s1");
        var port = server.Start();

        await Get(port, "/callback?error=access_denied&state=s1");

        var failure = await Assert.ThrowsAsync<ClaudeLoginException>(() => server.Code.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(ClaudeLoginFailure.Denied, failure.Failure);
        Assert.Contains("access_denied", failure.Message);
    }

    private static async Task<string> Get(int port, string target)
    {
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", port);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"GET {target} HTTP/1.1\r\nHost: localhost:{port}\r\n\r\n"));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(5));
    }
}
