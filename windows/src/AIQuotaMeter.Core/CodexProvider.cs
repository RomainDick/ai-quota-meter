using System.Text.Json.Nodes;

namespace AIQuotaMeter.Core;

public sealed class CodexProvider(string sessionsDir)
{
    private sealed record TokenEvent(DateTimeOffset Date, int Tokens);

    private sealed record QuotaEvent(DateTimeOffset Date, QuotaWindow? FiveHour, QuotaWindow? Weekly);

    private sealed record ParsedFile(DateTimeOffset Modified, IReadOnlyList<TokenEvent> Tokens, QuotaEvent? Quota);

    private Dictionary<string, ParsedFile> cache = [];

    public ProviderUsage Load(DateTimeOffset now)
    {
        var usage = new ProviderUsage("codex", "Codex", "X");
        var bounds = TimeBounds.At(now);
        var files = Jsonl.RecentFiles(sessionsDir, bounds.WeekStart, name => name.StartsWith("rollout-", StringComparison.Ordinal));
        var fresh = new Dictionary<string, ParsedFile>();
        QuotaEvent? latest = null;

        foreach (var (path, modified) in files)
        {
            var parsed = cache.TryGetValue(path, out var cached) && cached.Modified == modified ? cached : Parse(path, modified);
            fresh[path] = parsed;
            foreach (var token in parsed.Tokens) usage.Tokens.Add(token.Tokens, token.Date, bounds);
            if (parsed.Quota is { } quota && (latest is null || quota.Date > latest.Date)) latest = quota;
        }
        cache = fresh;

        usage.FiveHour = latest?.FiveHour;
        usage.Weekly = latest?.Weekly;
        usage.QuotaUpdatedAt = latest?.Date;
        if (files.Count == 0) usage.Detail = "Aucune session Codex sur 7 jours";
        return usage;
    }

    private static ParsedFile Parse(string path, DateTimeOffset modified)
    {
        var tokens = new List<TokenEvent>();
        QuotaEvent? quota = null;
        int? previousTotal = null;

        foreach (var entry in Jsonl.Objects(path, "\"token_count\""))
        {
            if (entry["payload"] is not JsonObject payload
                || Json.String(payload["type"]) != "token_count"
                || Dates.Parse(Json.String(entry["timestamp"])) is not { } date) continue;

            if (payload["info"] is JsonObject info
                && Json.Number(info["total_token_usage"]?["total_tokens"]) is { } totalValue
                && (int)totalValue != previousTotal
                && info["last_token_usage"] is JsonObject last)
            {
                previousTotal = (int)totalValue;
                tokens.Add(new TokenEvent(date, BilledTokens(last)));
            }

            var limits = payload["rate_limits"] as JsonObject;
            var fiveHour = Json.EpochWindow(limits?["primary"], "used_percent");
            var weekly = Json.EpochWindow(limits?["secondary"], "used_percent");
            if (fiveHour is not null || weekly is not null) quota = new QuotaEvent(date, fiveHour, weekly);
        }
        return new ParsedFile(modified, tokens, quota);
    }

    private static int BilledTokens(JsonObject usage) =>
        Math.Max(0, Json.Int(usage["input_tokens"]) - Json.Int(usage["cached_input_tokens"])) + Json.Int(usage["output_tokens"]);
}
