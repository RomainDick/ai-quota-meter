using System.Globalization;

namespace AIQuotaMeter.Core;

public sealed record Notification(string Id, string Title, string Body);

public sealed class Notifier(Preferences preferences, Action<Notification> post)
{
    private const double ResetBucket = 300;
    private const string Prefix = "notified.";
    private const string LoginExpiredKey = "notified.claudeLoginExpired";
    private static readonly TimeSpan KeepKeys = TimeSpan.FromDays(8);

    public void Evaluate(IEnumerable<ProviderUsage> providers, AppSettings settings, DateTimeOffset now)
    {
        foreach (var provider in providers)
        {
            if (provider.FiveHour is not { } window) continue;
            var key = $"{Prefix}{provider.Id}.{Bucket(window.ResetsAt)}";
            var notifiedLevel = preferences.GetInt(key);

            if (window.IsExpired(now))
            {
                var resetKey = key + ".reset";
                if (notifiedLevel < 1 || preferences.GetBool(resetKey)) continue;
                preferences.Set(resetKey, true);
                post(new Notification(resetKey, $"{provider.Name} : fenêtre 5 h réinitialisée", "Le quota est de nouveau disponible."));
                continue;
            }

            var level = settings.Level(window.UsedPercent);
            if (level <= notifiedLevel) continue;
            preferences.Set(key, level);
            post(new Notification($"{key}.{level}",
                $"{provider.Name} : {Formatting.Percent(window.UsedPercent)} de la fenêtre 5 h",
                $"Quota : {Formatting.Remaining(window.ResetsAt, now)}."));
        }
        Prune(now);
    }

    public void AnnounceUpdate(string version)
    {
        var key = $"{Prefix}update.{version}";
        if (preferences.GetBool(key)) return;
        preferences.Set(key, true);
        post(new Notification(key, $"AI Quota Meter {version} disponible", "Ouvre l'app depuis la zone de notification pour mettre à jour."));
    }

    public void AnnounceLoginExpired()
    {
        if (preferences.GetBool(LoginExpiredKey)) return;
        preferences.Set(LoginExpiredKey, true);
        post(new Notification(LoginExpiredKey, "Connexion Claude expirée", "Ouvre AI Quota Meter et reconnecte-toi pour continuer à suivre le quota."));
    }

    public void ResetLoginExpired() => preferences.Remove(LoginExpiredKey);

    private static long Bucket(DateTimeOffset date) => (long)(Dates.ToEpoch(date) / ResetBucket);

    private void Prune(DateTimeOffset now)
    {
        var oldest = Bucket(now - KeepKeys);
        var stale = preferences.Keys(Prefix).Where(key =>
        {
            var parts = key.Split('.');
            return parts.Length >= 3 && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var bucket) && bucket < oldest;
        });
        preferences.RemoveAll(stale);
    }
}
