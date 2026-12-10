using AIQuotaMeter.Core;

namespace AIQuotaMeter.Core.Tests;

public class ModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ExpiredWindowCountsAsZero()
    {
        var window = new QuotaWindow(80, Now.AddMinutes(-1));
        Assert.True(window.IsExpired(Now));
        Assert.Equal(0, window.EffectivePercent(Now));
    }

    [Fact]
    public void TokenTotalsSplitByPeriod()
    {
        var totals = new TokenTotals();
        var bounds = TimeBounds.At(Now);
        totals.Add(1, Now.AddMinutes(-10), bounds);
        totals.Add(10, Now.AddHours(-6), bounds);
        totals.Add(100, Now.AddDays(-3), bounds);
        totals.Add(1000, Now.AddDays(-8), bounds);
        Assert.Equal(111, totals.Week);
        Assert.Equal(1, totals.FiveHours);
        Assert.True(totals.Today is 1 or 11);
    }

    [Fact]
    public void ProviderIsStaleAfterFifteenMinutes()
    {
        var usage = new ProviderUsage("claude", "Claude", "C") { QuotaUpdatedAt = Now.AddMinutes(-16) };
        Assert.True(usage.IsStale(Now));
        usage.QuotaUpdatedAt = Now.AddMinutes(-5);
        Assert.False(usage.IsStale(Now));
    }

    [Fact]
    public void CriticalThresholdKeepsAGapAboveWarning()
    {
        var settings = new AppSettings { WarnThreshold = 90, CriticalThreshold = 80 };
        Assert.Equal(95, settings.Critical);
        Assert.Equal(Severity.Warning, settings.SeverityFor(92));
        Assert.Equal(Severity.Critical, settings.SeverityFor(95));
        Assert.Equal(Severity.Normal, settings.SeverityFor(10));
    }

    [Fact]
    public void SettingsRoundTripThroughPreferences()
    {
        using var dir = new TempDir();
        var preferences = dir.Preferences();
        var settings = new AppSettings { DisplayMode = DisplayMode.Text, WarnThreshold = 60 }.WithProvider("codex", false);
        settings.Save(preferences);
        Assert.Equal(settings, AppSettings.Load(new Preferences(Path.Combine(dir.Path, "preferences.json"))));
    }

    [Theory]
    [InlineData("2026-12-10T12:00:00Z")]
    [InlineData("2026-12-10T12:00:00.123456Z")]
    [InlineData("2026-12-10T13:00:00+01:00")]
    public void DatesParseIsoVariants(string value) =>
        Assert.Equal(Now, Dates.Parse(value)!.Value, TimeSpan.FromSeconds(1));
}
