using System.Text.Json.Nodes;

namespace AIQuotaMeter.Core;

public sealed class ClaudeProvider(string projectsDir, ClaudeAccountQuota account)
{
    private sealed record MessageUsage(string Key, DateTimeOffset Date, int Tokens);

    private sealed record ParsedFile(DateTimeOffset Modified, IReadOnlyList<MessageUsage> Messages);

    private static readonly string[] TokenFields = ["input_tokens", "output_tokens", "cache_creation_input_tokens"];
    private Dictionary<string, ParsedFile> cache = [];

    public ClaudeAccountQuota Account => account;

    public void ResetAccount() => account.Reset();

    public async Task<ProviderUsage> LoadAsync(DateTimeOffset now, bool force)
    {
        var usage = new ProviderUsage("claude", "Claude", "C");
        await account.RefreshIfDueAsync(now, force);
        usage.LoginNeed = account.LoginNeed;
        if (account.Latest is { } quota)
        {
            usage.FiveHour = quota.FiveHour;
            usage.Weekly = quota.Weekly;
            usage.QuotaUpdatedAt = quota.FetchedAt;
        }
        if (usage.FiveHour is null && usage.Weekly is null)
        {
            usage.Detail = account.Problem ?? (account.IsEnabled
                ? "Quota indisponible pour ce type de compte"
                : "Active « Lire le quota via le compte Claude » dans les réglages.");
        }
        usage.Tokens = ScanTokens(now);
        return usage;
    }

    private TokenTotals ScanTokens(DateTimeOffset now)
    {
        var bounds = TimeBounds.At(now);
        var fresh = new Dictionary<string, ParsedFile>();
        var byMessage = new Dictionary<string, MessageUsage>();
        foreach (var (path, modified) in Jsonl.RecentFiles(projectsDir, bounds.WeekStart, _ => true))
        {
            var parsed = cache.TryGetValue(path, out var cached) && cached.Modified == modified ? cached : Parse(path, modified);
            fresh[path] = parsed;
            foreach (var message in parsed.Messages) byMessage[message.Key] = message;
        }
        cache = fresh;
        var totals = new TokenTotals();
        foreach (var message in byMessage.Values) totals.Add(message.Tokens, message.Date, bounds);
        return totals;
    }

    private static ParsedFile Parse(string path, DateTimeOffset modified)
    {
        var messages = new List<MessageUsage>();
        foreach (var entry in Jsonl.Objects(path, "\"usage\""))
        {
            if (entry["message"] is not JsonObject message
                || message["usage"] is not JsonObject usage
                || Dates.Parse(Json.String(entry["timestamp"])) is not { } date) continue;
            var tokens = TokenFields.Sum(field => Json.Int(usage[field]));
            var key = Json.String(message["id"]) ?? Json.String(entry["uuid"]) ?? Guid.NewGuid().ToString();
            messages.Add(new MessageUsage(key, date, tokens));
        }
        return new ParsedFile(modified, messages);
    }
}
