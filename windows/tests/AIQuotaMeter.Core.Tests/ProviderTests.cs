using AIQuotaMeter.Core;

namespace AIQuotaMeter.Core.Tests;

public class ProviderTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void CodexReadsLatestQuotaAndBilledTokens()
    {
        using var dir = new TempDir();
        var reset = Now.AddHours(2).ToUnixTimeSeconds();
        var stamp = Now.AddMinutes(-5).ToString("O");
        dir.File("2026/12/10/rollout-a.jsonl", string.Join('\n',
            "{\"timestamp\":\"" + stamp + "\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"total_tokens\":500},\"last_token_usage\":{\"input_tokens\":300,\"cached_input_tokens\":100,\"output_tokens\":50}},\"rate_limits\":{\"primary\":{\"used_percent\":42.5,\"resets_at\":" + reset + "},\"secondary\":{\"used_percent\":10,\"resets_at\":" + (reset + 86400) + "}}}}",
            "{\"timestamp\":\"" + stamp + "\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"info\":{\"total_token_usage\":{\"total_tokens\":500},\"last_token_usage\":{\"input_tokens\":300,\"cached_input_tokens\":100,\"output_tokens\":50}}}}",
            "{\"timestamp\":\"" + stamp + "\",\"type\":\"other\"}"));
        dir.File("2026/12/10/notes.jsonl", "{\"payload\":{\"type\":\"token_count\"}}");

        var usage = new CodexProvider(dir.Path).Load(Now);

        Assert.Equal(42.5, usage.FiveHour!.UsedPercent);
        Assert.Equal(10, usage.Weekly!.UsedPercent);
        Assert.Equal(250, usage.Tokens.Week);
        Assert.Equal(250, usage.Tokens.FiveHours);
        Assert.Null(usage.Detail);
    }

    [Fact]
    public void CodexWithoutSessionsExplainsWhy()
    {
        using var dir = new TempDir();
        var usage = new CodexProvider(Path.Combine(dir.Path, "missing")).Load(Now);
        Assert.Equal("Aucune session Codex sur 7 jours", usage.Detail);
        Assert.Null(usage.FiveHour);
    }

    [Fact]
    public async Task ClaudeCountsTokensOncePerMessage()
    {
        using var dir = new TempDir();
        var stamp = Now.AddMinutes(-3).ToString("O");
        var line = "{\"timestamp\":\"" + stamp + "\",\"uuid\":\"u1\",\"message\":{\"id\":\"msg_1\",\"usage\":{\"input_tokens\":10,\"output_tokens\":20,\"cache_creation_input_tokens\":5,\"cache_read_input_tokens\":1000}}}";
        dir.File("projects/a/session.jsonl", line);
        dir.File("projects/b/session.jsonl", line);
        var preferences = dir.Preferences();
        preferences.Set(ClaudeAccountQuota.EnabledKey, false);
        var credentials = new ClaudeCredentials(new MemorySecretStore(), preferences, Path.Combine(dir.Path, ".credentials.json"), _ => Task.FromResult<Renewal>(new Renewal.Failed()));
        var provider = new ClaudeProvider(Path.Combine(dir.Path, "projects"), new ClaudeAccountQuota(credentials, preferences));

        var usage = await provider.LoadAsync(Now, false);

        Assert.Equal(35, usage.Tokens.Week);
        Assert.Equal("Active « Lire le quota via le compte Claude » dans les réglages.", usage.Detail);
        Assert.Null(usage.LoginNeed);
    }

    [Fact]
    public async Task ClaudeAsksToConnectWithoutCredentials()
    {
        using var dir = new TempDir();
        var preferences = dir.Preferences();
        var credentials = new ClaudeCredentials(new MemorySecretStore(), preferences, Path.Combine(dir.Path, ".credentials.json"), _ => Task.FromResult<Renewal>(new Renewal.Failed()));
        var provider = new ClaudeProvider(Path.Combine(dir.Path, "projects"), new ClaudeAccountQuota(credentials, preferences));

        var usage = await provider.LoadAsync(Now, true);

        Assert.Equal(ClaudeLoginNeed.Connect, usage.LoginNeed);
        Assert.Equal("Connecte-toi à Claude pour afficher le quota.", usage.Detail);
    }

    [Fact]
    public void AccountQuotaParsesUsageReply()
    {
        var quota = ClaudeAccountQuota.Parse("{\"five_hour\":{\"utilization\":37.0,\"resets_at\":\"2026-12-10T15:00:00.000000+00:00\"},\"seven_day\":{\"utilization\":12,\"resets_at\":\"2026-12-14T09:00:00Z\"},\"seven_day_opus\":null}", Now);
        Assert.Equal(37, quota!.FiveHour!.UsedPercent);
        Assert.Equal(new DateTimeOffset(2026, 12, 10, 15, 0, 0, TimeSpan.Zero), quota.FiveHour.ResetsAt);
        Assert.Equal(12, quota.Weekly!.UsedPercent);
        Assert.Null(ClaudeAccountQuota.Parse("{\"five_hour\":null,\"seven_day\":null}", Now));
    }
}
