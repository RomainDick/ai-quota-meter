using AIQuotaMeter.Core;
using Microsoft.Win32;

namespace AIQuotaMeter;

internal sealed record Theme(Color Background, Color Text, Color Secondary, Color Track, Color Divider, Color Accent, Color Pill)
{
    private static readonly Theme Dark = new(Hex(0x202020), Hex(0xFFFFFF), Hex(0xA8A8A8), Hex(0x3C3C3C), Hex(0x3A3A3A), Hex(0x4CC2FF), Hex(0x333333));
    private static readonly Theme Light = new(Hex(0xF9F9F9), Hex(0x1B1B1B), Hex(0x616161), Hex(0xE1E1E1), Hex(0xE3E3E3), Hex(0x005FB8), Hex(0xEAEAEA));

    public static readonly Color Green = Hex(0x30C452);
    public static readonly Color Orange = Hex(0xFF9F0A);
    public static readonly Color Red = Hex(0xFF453A);
    public static readonly Color[] Series = [Hex(0x0A84FF), Hex(0x30C452), Hex(0xBF5AF2), Hex(0xFF9F0A)];

    public static Theme Current => Application.IsDarkModeEnabled ? Dark : Light;

    public static Color For(Severity severity) => severity switch
    {
        Severity.Critical => Red,
        Severity.Warning => Orange,
        _ => Green,
    };

    public static bool TaskbarIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int value && value != 0;
    }

    private static Color Hex(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
}

internal sealed class Ui : IDisposable
{
    private readonly Func<int, int> scale;

    public Ui(Control owner)
    {
        scale = owner.LogicalToDeviceUnits;
        Theme = Theme.Current;
        using var screen = Graphics.FromHwnd(IntPtr.Zero);
        var factor = owner.DeviceDpi / screen.DpiY;
        var family = SystemFonts.MessageBoxFont!.FontFamily;
        Headline = new Font(family, 10.5f * factor, FontStyle.Bold);
        Body = new Font(family, 9.5f * factor);
        Strong = new Font(family, 9.5f * factor, FontStyle.Bold);
        Caption = new Font(family, 8.5f * factor);
        Small = new Font(family, 7.5f * factor);
    }

    public Theme Theme { get; }
    public Font Headline { get; }
    public Font Body { get; }
    public Font Strong { get; }
    public Font Caption { get; }
    public Font Small { get; }

    public int S(int value) => scale(value);

    public void Dispose()
    {
        Headline.Dispose();
        Body.Dispose();
        Strong.Dispose();
        Caption.Dispose();
        Small.Dispose();
    }
}

internal static class Metrics
{
    public static int LineHeight(Font font) => TextRenderer.MeasureText("Hg", font, Size.Empty, TextFormatFlags.NoPadding).Height;

    public static int TextWidth(string text, Font font) => TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding).Width;
}
