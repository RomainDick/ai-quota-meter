using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace AIQuotaMeter.Core;

public sealed record QuotaWindow(double UsedPercent, DateTimeOffset ResetsAt)
{
    public bool IsExpired(DateTimeOffset now) => ResetsAt <= now;

    public double EffectivePercent(DateTimeOffset now) => IsExpired(now) ? 0 : UsedPercent;
}

public sealed class TokenTotals
{
    public int FiveHours { get; private set; }
    public int Today { get; private set; }
    public int Week { get; private set; }

    public void Add(int value, DateTimeOffset date, TimeBounds bounds)
    {
        if (date < bounds.WeekStart) return;
        Week += value;
        if (date >= bounds.DayStart) Today += value;
        if (date >= bounds.FiveHoursStart) FiveHours += value;
    }
}

public sealed record TimeBounds(DateTimeOffset WeekStart, DateTimeOffset DayStart, DateTimeOffset FiveHoursStart)
{
    public static TimeBounds At(DateTimeOffset now) => new(
        now - Periods.Week,
        StartOfDay(now),
        now - Periods.FiveHours);

    public static DateTimeOffset StartOfDay(DateTimeOffset now)
    {
        var local = now.ToLocalTime();
        return new DateTimeOffset(local.Date, local.Offset);
    }
}

public enum ClaudeLoginNeed
{
    Connect,
    Reconnect,
}

public sealed class ProviderUsage(string id, string name, string shortName)
{
    public string Id { get; } = id;
    public string Name { get; } = name;
    public string ShortName { get; } = shortName;
    public QuotaWindow? FiveHour { get; set; }
    public QuotaWindow? Weekly { get; set; }
    public TokenTotals Tokens { get; set; } = new();
    public DateTimeOffset? QuotaUpdatedAt { get; set; }
    public string? Detail { get; set; }
    public ClaudeLoginNeed? LoginNeed { get; set; }

    public bool IsActive(DateTimeOffset now) => FiveHour is { } window && !window.IsExpired(now);

    public bool IsStale(DateTimeOffset now) => QuotaUpdatedAt is not { } updated || now - updated > Periods.StaleAfter;
}

public static class Periods
{
    public static readonly TimeSpan FiveHours = TimeSpan.FromHours(5);
    public static readonly TimeSpan Week = TimeSpan.FromDays(7);
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(15);
}

public static class Dates
{
    public static DateTimeOffset? Parse(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date) ? date : null;

    public static DateTimeOffset FromEpoch(double seconds) =>
        DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Round(seconds * 1000));

    public static double ToEpoch(DateTimeOffset date) => date.ToUnixTimeMilliseconds() / 1000.0;
}

public static class Jsonl
{
    public static IReadOnlyList<(string Path, DateTimeOffset Modified)> RecentFiles(string root, DateTimeOffset since, Func<string, bool> matching)
    {
        if (!Directory.Exists(root)) return [];
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var result = new List<(string, DateTimeOffset)>();
        foreach (var path in Directory.EnumerateFiles(root, "*.jsonl", options))
        {
            if (!matching(Path.GetFileName(path))) continue;
            var modified = new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
            if (modified >= since) result.Add((path, modified));
        }
        return result;
    }

    public static IEnumerable<JsonObject> Objects(string path, string marker)
    {
        string[] lines;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }
        catch (IOException)
        {
            yield break;
        }
        catch (UnauthorizedAccessException)
        {
            yield break;
        }
        foreach (var line in lines)
        {
            if (!line.Contains(marker, StringComparison.Ordinal)) continue;
            JsonObject? parsed;
            try
            {
                parsed = JsonNode.Parse(line) as JsonObject;
            }
            catch (System.Text.Json.JsonException)
            {
                continue;
            }
            if (parsed is not null) yield return parsed;
        }
    }
}

public static class Json
{
    public static double? Number(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<double>(out var number) ? number : null;

    public static int Int(JsonNode? node) => (int)(Number(node) ?? 0);

    public static string? String(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public static QuotaWindow? EpochWindow(JsonNode? raw, string percentKey) =>
        raw is JsonObject dict && Number(dict[percentKey]) is { } percent && Number(dict["resets_at"]) is { } reset
            ? new QuotaWindow(percent, Dates.FromEpoch(reset))
            : null;
}
