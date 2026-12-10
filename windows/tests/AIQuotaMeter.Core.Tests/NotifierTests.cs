using AIQuotaMeter.Core;

namespace AIQuotaMeter.Core.Tests;

public class NotifierTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static ProviderUsage Usage(double percent, DateTimeOffset reset) =>
        new("codex", "Codex", "X") { FiveHour = new QuotaWindow(percent, reset) };

    [Fact]
    public void NotifiesEachThresholdOnceThenTheReset()
    {
        using var dir = new TempDir();
        var posted = new List<Notification>();
        var notifier = new Notifier(dir.Preferences(), posted.Add);
        var settings = new AppSettings();
        var reset = Now.AddHours(1);

        notifier.Evaluate([Usage(50, reset)], settings, Now);
        notifier.Evaluate([Usage(72, reset)], settings, Now);
        notifier.Evaluate([Usage(75, reset)], settings, Now);
        notifier.Evaluate([Usage(91, reset)], settings, Now);
        notifier.Evaluate([Usage(91, reset)], settings, reset.AddMinutes(1));
        notifier.Evaluate([Usage(91, reset)], settings, reset.AddMinutes(2));

        Assert.Equal(
            ["Codex : 72 % de la fenêtre 5 h", "Codex : 91 % de la fenêtre 5 h", "Codex : fenêtre 5 h réinitialisée"],
            posted.Select(notification => notification.Title));
    }

    [Fact]
    public void LoginExpiryIsAnnouncedOnceUntilReset()
    {
        using var dir = new TempDir();
        var posted = new List<Notification>();
        var notifier = new Notifier(dir.Preferences(), posted.Add);

        notifier.AnnounceLoginExpired();
        notifier.AnnounceLoginExpired();
        notifier.ResetLoginExpired();
        notifier.AnnounceLoginExpired();
        notifier.AnnounceUpdate("0.5.0");
        notifier.AnnounceUpdate("0.5.0");

        Assert.Equal(3, posted.Count);
    }

    [Fact]
    public void OldNotificationKeysArePruned()
    {
        using var dir = new TempDir();
        var preferences = dir.Preferences();
        var notifier = new Notifier(preferences, _ => { });
        notifier.Evaluate([Usage(80, Now.AddHours(1))], new AppSettings(), Now);
        Assert.NotEmpty(preferences.Keys("notified.codex."));
        notifier.Evaluate([], new AppSettings(), Now.AddDays(10));
        Assert.Empty(preferences.Keys("notified.codex."));
    }
}
