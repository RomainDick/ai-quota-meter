using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIQuotaMeter.Core;

public enum DisplayMode
{
    Gauges,
    Text,
}

public enum Severity
{
    Normal,
    Warning,
    Critical,
}

public sealed record AppSettings
{
    private const string Key = "settings.v1";
    private const double MinimumGap = 5;
    private static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };

    public DisplayMode DisplayMode { get; init; } = DisplayMode.Gauges;
    public double WarnThreshold { get; init; } = 70;
    public double CriticalThreshold { get; init; } = 90;
    public bool Notifications { get; init; } = true;
    public IReadOnlySet<string> HiddenProviders { get; init; } = new HashSet<string>();

    [JsonIgnore]
    public double Warn => WarnThreshold;

    [JsonIgnore]
    public double Critical => Math.Max(CriticalThreshold, WarnThreshold + MinimumGap);

    public Severity SeverityFor(double percent) =>
        percent >= Critical ? Severity.Critical : percent >= Warn ? Severity.Warning : Severity.Normal;

    public int Level(double percent) => (int)SeverityFor(percent);

    public bool IsHidden(string providerId) => HiddenProviders.Contains(providerId);

    public AppSettings WithProvider(string providerId, bool visible)
    {
        var hidden = new HashSet<string>(HiddenProviders);
        if (visible) hidden.Remove(providerId);
        else hidden.Add(providerId);
        return this with { HiddenProviders = hidden };
    }

    public bool Equals(AppSettings? other) =>
        other is not null
        && DisplayMode == other.DisplayMode
        && WarnThreshold.Equals(other.WarnThreshold)
        && CriticalThreshold.Equals(other.CriticalThreshold)
        && Notifications == other.Notifications
        && HiddenProviders.SetEquals(other.HiddenProviders);

    public override int GetHashCode() => HashCode.Combine(DisplayMode, WarnThreshold, CriticalThreshold, Notifications, HiddenProviders.Count);

    public static AppSettings Load(Preferences preferences)
    {
        try
        {
            return preferences.GetString(Key) is { } raw ? JsonSerializer.Deserialize<AppSettings>(raw, Options) ?? new() : new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public void Save(Preferences preferences) => preferences.Set(Key, JsonSerializer.Serialize(this, Options));
}
