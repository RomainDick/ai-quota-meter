using AIQuotaMeter.Core;

namespace AIQuotaMeter.Core.Tests;

public class HistoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Reset = Now.AddHours(3);

    private static ProviderUsage Usage(double percent, DateTimeOffset at, DateTimeOffset? reset = null) =>
        new("claude", "Claude", "C") { FiveHour = new QuotaWindow(percent, reset ?? Reset), QuotaUpdatedAt = at };

    [Fact]
    public void ProjectsWhenQuotaWillBeReachedBeforeReset()
    {
        using var dir = new TempDir();
        var history = new HistoryStore(Path.Combine(dir.Path, "history.json"));
        history.Record([Usage(40, Now.AddMinutes(-30))], Now.AddMinutes(-30));
        history.Record([Usage(60, Now)], Now);
        var eta = history.Projection(Usage(60, Now), Now);
        Assert.Equal(Now.AddMinutes(60), eta!.Value, TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void NoProjectionWhenResetComesFirst()
    {
        using var dir = new TempDir();
        var history = new HistoryStore(Path.Combine(dir.Path, "history.json"));
        history.Record([Usage(10, Now.AddMinutes(-30))], Now);
        history.Record([Usage(11, Now)], Now);
        Assert.Null(history.Projection(Usage(11, Now), Now));
    }

    [Fact]
    public void SkipsDuplicatesAndPersists()
    {
        using var dir = new TempDir();
        var file = Path.Combine(dir.Path, "history.json");
        var history = new HistoryStore(file);
        history.Record([Usage(20, Now.AddMinutes(-2))], Now);
        history.Record([Usage(20, Now)], Now);
        var points = new HistoryStore(file).Points([Usage(20, Now)], Now.AddHours(-1), Now);
        Assert.Single(points);
    }

    [Fact]
    public void PointsDropToZeroAfterReset()
    {
        using var dir = new TempDir();
        var history = new HistoryStore(Path.Combine(dir.Path, "history.json"));
        history.Record([Usage(70, Now.AddHours(-2), Now.AddHours(-1))], Now);
        var points = history.Points([Usage(0, Now)], Now.AddHours(-3), Now);
        Assert.Equal([70, 0, 0], points.Select(point => point.Percent));
        Assert.Equal(Now, points[^1].Date);
    }
}
