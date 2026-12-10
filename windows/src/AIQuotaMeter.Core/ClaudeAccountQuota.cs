using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace AIQuotaMeter.Core;

public sealed record AccountQuota(QuotaWindow? FiveHour, QuotaWindow? Weekly, DateTimeOffset FetchedAt);

public sealed class ClaudeAccountQuota(ClaudeCredentials credentials, Preferences preferences)
{
    public const string EnabledKey = "claude.accountQuota";
    private const string Endpoint = "https://api.anthropic.com/api/oauth/usage";
    private const string BetaHeader = "oauth-2025-04-20";
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MinimumInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private DateTimeOffset? lastAttempt;

    public bool IsEnabled => preferences.GetBool(EnabledKey, true);
    public AccountQuota? Latest { get; private set; }
    public string? Problem { get; private set; }
    public ClaudeLoginNeed? LoginNeed { get; private set; }

    public async Task RefreshIfDueAsync(DateTimeOffset now, bool force, bool forceRenew = false)
    {
        if (!IsEnabled)
        {
            Latest = null;
            LoginNeed = null;
            return;
        }
        var interval = force ? MinimumInterval : PollInterval;
        if (lastAttempt is { } last && now - last < interval) return;
        lastAttempt = now;
        var result = await credentials.AccessTokenAsync(now, forceRenew);
        if (result.Problem is { } problem)
        {
            Problem = problem.Message();
            LoginNeed = problem.LoginNeed();
            return;
        }
        LoginNeed = null;
        if (await Fetch(result.Token!, now) is { } quota)
        {
            Latest = quota;
            Problem = null;
        }
        else
        {
            Problem = "Anthropic n'a pas renvoyé de quota pour ce compte.";
        }
    }

    public void Reset()
    {
        lastAttempt = null;
        Latest = null;
    }

    private static async Task<AccountQuota?> Fetch(string token, DateTimeOffset now)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("anthropic-beta", BetaHeader);
        using var deadline = Http.Deadline(Timeout);
        try
        {
            using var response = await Http.Client.SendAsync(request, deadline.Token);
            if ((int)response.StatusCode != 200) return null;
            return Parse(await response.Content.ReadAsStringAsync(deadline.Token), now);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            return null;
        }
    }

    internal static AccountQuota? Parse(string payload, DateTimeOffset now)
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
        if (reply is null) return null;
        var quota = new AccountQuota(Window(reply["five_hour"]), Window(reply["seven_day"]), now);
        return quota.FiveHour is null && quota.Weekly is null ? null : quota;
    }

    private static QuotaWindow? Window(JsonNode? raw) =>
        raw is JsonObject dict && Json.Number(dict["utilization"]) is { } percent && Dates.Parse(Json.String(dict["resets_at"])) is { } reset
            ? new QuotaWindow(percent, reset)
            : null;
}
