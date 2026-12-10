using System.Text.Json;

namespace AIQuotaMeter.Core;

public sealed record HistorySample(double Time, double Percent, double Reset);

public sealed record HistoryPoint(string Provider, DateTimeOffset Date, double Percent);

public sealed class HistoryStore
{
    private static readonly double Retention = TimeSpan.FromHours(24).TotalSeconds;
    private const double ResetTolerance = 120;
    private const double ProjectionLookback = 3600;
    private const double ProjectionMinSpan = 600;
    private const double DuplicateInterval = 300;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private readonly string path;
    private readonly Lock gate = new();
    private readonly Dictionary<string, List<HistorySample>> samples;

    public HistoryStore(string path)
    {
        this.path = path;
        samples = Load(path);
    }

    public void Record(IEnumerable<ProviderUsage> providers, DateTimeOffset now)
    {
        lock (gate)
        {
            var changed = false;
            foreach (var provider in providers)
            {
                if (provider.FiveHour is not { } window || provider.QuotaUpdatedAt is not { } updated) continue;
                var list = samples.TryGetValue(provider.Id, out var existing) ? existing : [];
                var sample = new HistorySample(Dates.ToEpoch(updated), window.UsedPercent, Dates.ToEpoch(window.ResetsAt));
                if (list.Count > 0)
                {
                    var last = list[^1];
                    if (last.Time >= sample.Time) continue;
                    if (last.Percent == sample.Percent && SameWindow(last, sample) && sample.Time - last.Time < DuplicateInterval) continue;
                }
                list.Add(sample);
                var limit = Dates.ToEpoch(now) - Retention;
                samples[provider.Id] = list.Where(item => item.Time >= limit).ToList();
                changed = true;
            }
            if (changed) Save();
        }
    }

    public DateTimeOffset? Projection(ProviderUsage provider, DateTimeOffset now)
    {
        lock (gate)
        {
            if (provider.FiveHour is not { } window || window.IsExpired(now) || !samples.TryGetValue(provider.Id, out var list)) return null;
            var reset = Dates.ToEpoch(window.ResetsAt);
            var since = Dates.ToEpoch(now) - ProjectionLookback;
            var recent = list.Where(item => Math.Abs(item.Reset - reset) < ResetTolerance && item.Time >= since).ToList();
            if (recent.Count == 0) return null;
            var first = recent[0];
            var last = recent[^1];
            if (last.Time - first.Time < ProjectionMinSpan || last.Percent <= first.Percent || last.Percent >= 100) return null;
            var slope = (last.Percent - first.Percent) / (last.Time - first.Time);
            var eta = Dates.FromEpoch(last.Time + (100 - last.Percent) / slope);
            return eta < window.ResetsAt ? eta : null;
        }
    }

    public IReadOnlyList<HistoryPoint> Points(IEnumerable<ProviderUsage> providers, DateTimeOffset start, DateTimeOffset now)
    {
        lock (gate)
        {
            var result = new List<HistoryPoint>();
            var from = Dates.ToEpoch(start);
            foreach (var provider in providers)
            {
                var list = (samples.TryGetValue(provider.Id, out var existing) ? existing : []).Where(item => item.Time >= from).ToList();
                for (var index = 0; index < list.Count; index++)
                {
                    var sample = list[index];
                    result.Add(new HistoryPoint(provider.Name, Dates.FromEpoch(sample.Time), sample.Percent));
                    var nextTime = index + 1 < list.Count ? list[index + 1].Time : Dates.ToEpoch(now);
                    if (sample.Reset >= nextTime) continue;
                    result.Add(new HistoryPoint(provider.Name, Dates.FromEpoch(sample.Reset), 0));
                    if (index + 1 == list.Count) result.Add(new HistoryPoint(provider.Name, now, 0));
                }
            }
            return result;
        }
    }

    private static bool SameWindow(HistorySample left, HistorySample right) => Math.Abs(left.Reset - right.Reset) < ResetTolerance;

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(samples, Options));
            File.Move(temporary, path, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static Dictionary<string, List<HistorySample>> Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, List<HistorySample>>>(File.ReadAllText(path), Options) ?? [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }
}
