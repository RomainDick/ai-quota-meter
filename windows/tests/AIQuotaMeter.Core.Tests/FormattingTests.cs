using AIQuotaMeter.Core;

namespace AIQuotaMeter.Core.Tests;

public class FormattingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(950, "950")]
    [InlineData(12_400, "12 k")]
    [InlineData(1_250_000, "1.3 M")]
    public void Tokens(int value, string expected) => Assert.Equal(expected, Formatting.Tokens(value));

    [Fact]
    public void RemainingCoversEachUnit()
    {
        Assert.Equal("réinitialisé", Formatting.Remaining(Now.AddSeconds(-1), Now));
        Assert.Equal("reset dans 2 j 3 h", Formatting.Remaining(Now.AddDays(2).AddHours(3).AddMinutes(5), Now));
        Assert.Equal("reset dans 1 h 05", Formatting.Remaining(Now.AddHours(1).AddMinutes(5), Now));
        Assert.Equal("reset dans 42 min", Formatting.Remaining(Now.AddMinutes(42), Now));
    }

    [Fact]
    public void AgeCoversEachUnit()
    {
        Assert.Equal("à l'instant", Formatting.Age(Now.AddSeconds(-60), Now));
        Assert.Equal("il y a 12 min", Formatting.Age(Now.AddMinutes(-12), Now));
        Assert.Equal("il y a 3 h", Formatting.Age(Now.AddHours(-3), Now));
        Assert.Equal("il y a 2 j", Formatting.Age(Now.AddDays(-2), Now));
    }

    [Fact]
    public void TimeUsesFrenchClockFormat()
    {
        var local = new DateTimeOffset(2026, 12, 10, 9, 7, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 10, 9, 7, 0)));
        Assert.Equal("9 h 07", Formatting.Time(local));
    }
}
