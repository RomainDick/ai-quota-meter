using System.Text.Json.Nodes;

namespace AIQuotaMeter.Core;

public enum ClaudeCredentialProblem
{
    NotLoggedIn,
    LoginExpired,
    RenewalFailed,
}

public static class ClaudeCredentialProblems
{
    public static string Message(this ClaudeCredentialProblem problem) => problem switch
    {
        ClaudeCredentialProblem.NotLoggedIn => "Connecte-toi à Claude pour afficher le quota.",
        ClaudeCredentialProblem.LoginExpired => "Connexion Claude expirée : reconnecte-toi.",
        _ => "Connexion Claude non renouvelée : nouvel essai dans quelques minutes.",
    };

    public static ClaudeLoginNeed? LoginNeed(this ClaudeCredentialProblem problem) => problem switch
    {
        ClaudeCredentialProblem.NotLoggedIn => ClaudeLoginNeed.Connect,
        ClaudeCredentialProblem.LoginExpired => ClaudeLoginNeed.Reconnect,
        _ => null,
    };
}

public sealed record TokenResult(string? Token, ClaudeCredentialProblem? Problem)
{
    public static TokenResult Success(string token) => new(token, null);

    public static TokenResult Failure(ClaudeCredentialProblem problem) => new(null, problem);
}

public sealed class ClaudeCredentials(ISecretStore store, Preferences preferences, string claudeCodeCredentialsFile, Func<ClaudeSession, Task<Renewal>> renew)
{
    public const string ExpiredKey = "claude.login.expired";
    private static readonly TimeSpan RenewalMargin = TimeSpan.FromSeconds(60);
    private readonly SemaphoreSlim renewing = new(1, 1);

    public bool IsLoggedIn => Session() is not null;

    public void Save(ClaudeSession session)
    {
        store.Write(session.Serialize());
        preferences.Remove(ExpiredKey);
    }

    public void Logout()
    {
        store.Delete();
        preferences.Remove(ExpiredKey);
    }

    public async Task<TokenResult> AccessTokenAsync(DateTimeOffset now, bool forceRenew = false)
    {
        await renewing.WaitAsync();
        try
        {
            return await Resolve(now, forceRenew);
        }
        finally
        {
            renewing.Release();
        }
    }

    private async Task<TokenResult> Resolve(DateTimeOffset now, bool forceRenew)
    {
        if (Session() is not { } stored)
        {
            if (ClaudeCodeToken(now) is { } token) return TokenResult.Success(token);
            return TokenResult.Failure(preferences.GetBool(ExpiredKey) ? ClaudeCredentialProblem.LoginExpired : ClaudeCredentialProblem.NotLoggedIn);
        }
        if (stored.ExpiresAt > now + RenewalMargin && !forceRenew) return TokenResult.Success(stored.AccessToken);
        switch (await renew(stored))
        {
            case Renewal.Renewed renewed:
                Save(renewed.Session);
                return TokenResult.Success(renewed.Session.AccessToken);
            case Renewal.Rejected:
                if (Session() is { } current && current.RefreshToken != stored.RefreshToken) return TokenResult.Success(current.AccessToken);
                store.Delete();
                preferences.Set(ExpiredKey, true);
                return ClaudeCodeToken(now) is { } fallback ? TokenResult.Success(fallback) : TokenResult.Failure(ClaudeCredentialProblem.LoginExpired);
            default:
                return stored.ExpiresAt > now ? TokenResult.Success(stored.AccessToken) : TokenResult.Failure(ClaudeCredentialProblem.RenewalFailed);
        }
    }

    private ClaudeSession? Session() => store.Read() is { } data ? ClaudeSession.Deserialize(data) : null;

    private string? ClaudeCodeToken(DateTimeOffset now)
    {
        try
        {
            if (JsonNode.Parse(File.ReadAllText(claudeCodeCredentialsFile))?["claudeAiOauth"] is not JsonObject oauth
                || Json.String(oauth["accessToken"]) is not { } token
                || Json.Number(oauth["expiresAt"]) is not { } expires) return null;
            return DateTimeOffset.FromUnixTimeMilliseconds((long)expires) > now + RenewalMargin ? token : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
