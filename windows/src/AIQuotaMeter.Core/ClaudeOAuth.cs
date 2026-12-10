using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace AIQuotaMeter.Core;

public abstract record Renewal
{
    public sealed record Renewed(ClaudeSession Session) : Renewal;

    public sealed record Rejected : Renewal;

    public sealed record Failed : Renewal;
}

public static class ClaudeOAuth
{
    private const string AuthorizeUrl = "https://claude.com/cai/oauth/authorize";
    private const string TokenUrl = "https://platform.claude.com/v1/oauth/token";
    private const string ClientId = "9d1c250a-e61b-44d9-88ed-5944d1962f5e";
    private const string Scopes = "user:profile";
    private const string CallbackPath = "/callback";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan LoginTimeout = TimeSpan.FromMinutes(5);

    public static async Task<ClaudeSession> LoginAsync(Action<Uri> openBrowser, CancellationToken cancellation)
    {
        var verifier = RandomToken();
        var state = RandomToken();
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        using var server = new CallbackServer(CallbackPath, state);
        var port = server.Start();
        var redirect = $"http://localhost:{port}{CallbackPath}";
        var query = string.Join("&", new (string, string)[]
        {
            ("code", "true"),
            ("client_id", ClientId),
            ("response_type", "code"),
            ("redirect_uri", redirect),
            ("scope", Scopes),
            ("code_challenge", challenge),
            ("code_challenge_method", "S256"),
            ("state", state),
        }.Select(item => $"{item.Item1}={Uri.EscapeDataString(item.Item2)}"));
        openBrowser(new Uri($"{AuthorizeUrl}?{query}"));

        using var timeout = new CancellationTokenSource(LoginTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, timeout.Token);
        using (linked.Token.Register(() => server.Fail(new ClaudeLoginException(cancellation.IsCancellationRequested ? ClaudeLoginFailure.Cancelled : ClaudeLoginFailure.Timeout))))
        {
            var code = await server.Code;
            return await Exchange(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = redirect,
                ["client_id"] = ClientId,
                ["code_verifier"] = verifier,
                ["state"] = state,
            }, null, cancellation);
        }
    }

    public static async Task<Renewal> RenewAsync(ClaudeSession session)
    {
        try
        {
            return new Renewal.Renewed(await Exchange(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = session.RefreshToken,
                ["client_id"] = ClientId,
                ["scope"] = Scopes,
            }, session, CancellationToken.None));
        }
        catch (ClaudeLoginException exception) when (exception.Status is 400 or 401)
        {
            return new Renewal.Rejected();
        }
        catch (ClaudeLoginException)
        {
            return new Renewal.Failed();
        }
    }

    private static async Task<ClaudeSession> Exchange(Dictionary<string, string> body, ClaudeSession? previous, CancellationToken cancellation)
    {
        using var deadline = Http.Deadline(Timeout, cancellation);
        HttpResponseMessage response;
        string payload;
        try
        {
            response = await Http.Client.PostAsJsonAsync(TokenUrl, body, deadline.Token);
            payload = await response.Content.ReadAsStringAsync(deadline.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            if (cancellation.IsCancellationRequested) throw new ClaudeLoginException(ClaudeLoginFailure.Cancelled);
            throw new ClaudeLoginException(ClaudeLoginFailure.Exchange);
        }
        using (response)
        {
            var status = (int)response.StatusCode;
            return status == 200 && ParseSession(payload, previous, DateTimeOffset.UtcNow) is { } session
                ? session
                : throw new ClaudeLoginException(ClaudeLoginFailure.Exchange, status: status);
        }
    }

    internal static ClaudeSession? ParseSession(string payload, ClaudeSession? previous, DateTimeOffset now)
    {
        JsonObject? reply;
        try
        {
            reply = JsonNode.Parse(payload) as JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
        if (reply is null
            || Json.String(reply["access_token"]) is not { } accessToken
            || Json.Number(reply["expires_in"]) is not { } expiresIn
            || (Json.String(reply["refresh_token"]) ?? previous?.RefreshToken) is not { } refreshToken) return null;
        DateTimeOffset? refreshExpiresAt = Json.Number(reply["refresh_token_expires_in"]) is { } seconds ? now.AddSeconds(seconds) : null;
        var candidates = new[] { previous?.RefreshExpiresAt, refreshExpiresAt }.Where(date => date.HasValue).Select(date => date!.Value).ToList();
        return new ClaudeSession(accessToken, refreshToken, now.AddSeconds(expiresIn), candidates.Count == 0 ? null : candidates.Min());
    }

    private static string RandomToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_').TrimEnd('=');
}
