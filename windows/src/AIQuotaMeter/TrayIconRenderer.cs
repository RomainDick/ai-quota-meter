using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace AIQuotaMeter;

internal sealed record GaugeItem(string Letter, double Percent, Color Color, bool Stale);

internal sealed class TrayIconRenderer : IDisposable
{
    private IntPtr handle;
    private IntPtr previous;

    public Icon Render(IReadOnlyList<GaugeItem> items, bool text)
    {
        var size = SystemInformation.SmallIconSize.Width;
        using var bitmap = new Bitmap(size, size);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var foreground = Theme.TaskbarIsLight() ? Color.FromArgb(30, 30, 30) : Color.White;
            if (items.Count == 0)
            {
                DrawBars(graphics, size, [new GaugeItem("", 0, foreground, true), new GaugeItem("", 0, foreground, true)], foreground);
            }
            else if (text)
            {
                DrawText(graphics, size, items.MaxBy(item => item.Percent)!, foreground);
            }
            else
            {
                DrawBars(graphics, size, items, foreground);
            }
        }
        ReleasePrevious();
        previous = handle;
        handle = bitmap.GetHicon();
        return Icon.FromHandle(handle);
    }

    public void ReleasePrevious()
    {
        if (previous != IntPtr.Zero) Native.DestroyIcon(previous);
        previous = IntPtr.Zero;
    }

    public void Dispose()
    {
        ReleasePrevious();
        if (handle != IntPtr.Zero) Native.DestroyIcon(handle);
        handle = IntPtr.Zero;
    }

    private static void DrawBars(Graphics graphics, int size, IReadOnlyList<GaugeItem> items, Color foreground)
    {
        var count = Math.Min(items.Count, 3);
        var margin = Math.Max(1, size / 16);
        var gap = Math.Max(1, size / 8);
        var width = (size - 2 * margin - gap * (count - 1)) / (float)count;
        var stroke = Math.Max(1f, size / 16f);
        for (var index = 0; index < count; index++)
        {
            var item = items[index];
            var alpha = item.Stale ? 128 : 255;
            var frame = new RectangleF(margin + index * (width + gap) + stroke / 2, margin + stroke / 2, width - stroke, size - 2 * margin - stroke);
            using (var outline = new Pen(Color.FromArgb(item.Stale ? 110 : 200, foreground), stroke))
            {
                graphics.DrawRectangle(outline, frame.X, frame.Y, frame.Width, frame.Height);
            }
            var level = (float)Math.Clamp(item.Percent, 0, 100) / 100f;
            if (level <= 0) continue;
            var inner = RectangleF.Inflate(frame, -stroke / 2, -stroke / 2);
            var height = Math.Max(stroke, inner.Height * level);
            using var fill = new SolidBrush(Color.FromArgb(alpha, item.Color));
            graphics.FillRectangle(fill, inner.X, inner.Bottom - height, inner.Width, height);
        }
    }

    private static void DrawText(Graphics graphics, int size, GaugeItem item, Color foreground)
    {
        var value = ((int)Math.Round(item.Percent, MidpointRounding.AwayFromZero)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var bar = Math.Max(2, size / 8);
        var fontSize = size * (value.Length >= 3 ? 0.42f : 0.58f);
        using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(Color.FromArgb(item.Stale ? 150 : 255, foreground));
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        graphics.DrawString(value, font, brush, new RectangleF(-2, -1, size + 4, size - bar), format);
        using var accent = new SolidBrush(Color.FromArgb(item.Stale ? 128 : 255, item.Color));
        graphics.FillRectangle(accent, 1, size - bar, size - 2, bar);
    }
}
