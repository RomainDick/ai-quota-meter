using System.Globalization;

namespace AIQuotaMeter.Core;

public static class Formatting
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static string Tokens(int value) => value switch
    {
        >= 1_000_000 => (value / 1_000_000.0).ToString("0.0", Invariant) + " M",
        >= 1_000 => (value / 1_000.0).ToString("0", Invariant) + " k",
        _ => value.ToString(Invariant),
    };

    public static string Time(DateTimeOffset date)
    {
        var local = date.ToLocalTime();
        return $"{local.Hour} h {local.Minute:00}";
    }

    public static string Remaining(DateTimeOffset until, DateTimeOffset now)
    {
        var seconds = (int)(until - now).TotalSeconds;
        if (seconds <= 0) return "réinitialisé";
        var days = seconds / 86_400;
        var hours = seconds % 86_400 / 3_600;
        var minutes = seconds % 3_600 / 60;
        if (days > 0) return $"reset dans {days} j {hours} h";
        if (hours > 0) return $"reset dans {hours} h {minutes:00}";
        return $"reset dans {minutes} min";
    }

    public static string Age(DateTimeOffset date, DateTimeOffset now)
    {
        var seconds = (int)(now - date).TotalSeconds;
        if (seconds < 90) return "à l'instant";
        if (seconds < 3_600) return $"il y a {seconds / 60} min";
        if (seconds < 86_400) return $"il y a {seconds / 3_600} h";
        return $"il y a {seconds / 86_400} j";
    }

    public static string Percent(double value) => $"{(int)Math.Round(value, MidpointRounding.AwayFromZero)} %";
}
