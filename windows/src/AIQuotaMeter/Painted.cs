using System.Drawing.Drawing2D;
using AIQuotaMeter.Core;

namespace AIQuotaMeter;

internal abstract class Painted : Control
{
    protected Painted(Ui ui, int width, int height)
    {
        Ui = ui;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = ui.Theme.Background;
        Size = new Size(width, height);
        Margin = Padding.Empty;
    }

    protected Ui Ui { get; }

    protected void DrawLabel(Graphics graphics, string text, Font font, Color color, int x, int y, int width, bool right = false)
    {
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | (right ? TextFormatFlags.Right : TextFormatFlags.Left);
        TextRenderer.DrawText(graphics, text, font, new Rectangle(x, y, width, Metrics.LineHeight(font)), color, flags);
    }

    protected static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2, Math.Min(rect.Width, rect.Height));
        if (diameter <= 0)
        {
            path.AddRectangle(rect);
            return path;
        }
        path.AddArc(rect.X, rect.Y, diameter, diameter, 180, 90);
        path.AddArc(rect.Right - diameter, rect.Y, diameter, diameter, 270, 90);
        path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(rect.X, rect.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class ProviderHeader : Painted
{
    private readonly string name;
    private readonly bool active;
    private readonly bool stale;
    private readonly string? age;
    private readonly ToolTip? tip;

    public ProviderHeader(Ui ui, int width, string name, bool active, bool stale, string? age) : base(ui, width, Metrics.LineHeight(ui.Headline))
    {
        this.name = name;
        this.active = active;
        this.stale = stale;
        this.age = age;
        if (stale)
        {
            tip = new ToolTip();
            tip.SetToolTip(this, "Donnée de plus de 15 min : le pourcentage peut avoir augmenté depuis");
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var nameWidth = Metrics.TextWidth(name, Ui.Headline);
        DrawLabel(graphics, name, Ui.Headline, Ui.Theme.Text, 0, 0, nameWidth + Ui.S(2));
        if (!active)
        {
            const string tag = "inactif";
            var tagWidth = Metrics.TextWidth(tag, Ui.Caption) + Ui.S(10);
            var tagHeight = Metrics.LineHeight(Ui.Caption) + Ui.S(2);
            var tagRect = new RectangleF(nameWidth + Ui.S(6), (Height - tagHeight) / 2f, tagWidth, tagHeight);
            using var pill = Rounded(tagRect, tagHeight / 2f);
            using var fill = new SolidBrush(Ui.Theme.Pill);
            graphics.FillPath(fill, pill);
            TextRenderer.DrawText(graphics, tag, Ui.Caption, Rectangle.Round(tagRect), Ui.Theme.Secondary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
        if (age is null) return;
        var ageWidth = Metrics.TextWidth(age, Ui.Caption);
        var ageY = (Height - Metrics.LineHeight(Ui.Caption)) / 2;
        DrawLabel(graphics, age, Ui.Caption, Ui.Theme.Secondary, Width - ageWidth - Ui.S(1), ageY, ageWidth + Ui.S(1));
        if (!stale) return;
        var radius = Ui.S(4);
        var center = new PointF(Width - ageWidth - Ui.S(10), Height / 2f);
        using var pen = new Pen(Theme.Orange, Math.Max(1f, Ui.S(1) * 1.2f));
        graphics.DrawEllipse(pen, center.X - radius, center.Y - radius, radius * 2, radius * 2);
        graphics.DrawLine(pen, center.X, center.Y, center.X, center.Y - radius * 0.6f);
        graphics.DrawLine(pen, center.X, center.Y, center.X + radius * 0.5f, center.Y);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tip?.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class QuotaRow : Painted
{
    private readonly string title;
    private readonly double percent;
    private readonly Color color;
    private readonly string caption;

    public QuotaRow(Ui ui, int width, string title, double percent, Color color, string caption)
        : base(ui, width, Metrics.LineHeight(ui.Body) + ui.S(3) + ui.S(6) + ui.S(3) + Metrics.LineHeight(ui.Caption))
    {
        this.title = title;
        this.percent = percent;
        this.color = color;
        this.caption = caption;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var line = Metrics.LineHeight(Ui.Body);
        DrawLabel(graphics, title, Ui.Body, Ui.Theme.Text, 0, 0, Width / 2);
        DrawLabel(graphics, Formatting.Percent(percent), Ui.Body, Ui.Theme.Text, Width / 2, 0, Width / 2, true);
        var bar = new RectangleF(0, line + Ui.S(3), Width, Ui.S(6));
        using (var track = Rounded(bar, bar.Height / 2))
        using (var trackBrush = new SolidBrush(Ui.Theme.Track))
        {
            graphics.FillPath(trackBrush, track);
        }
        var filled = (float)(Math.Clamp(percent, 0, 100) / 100 * bar.Width);
        if (filled > 0)
        {
            using var fill = Rounded(new RectangleF(bar.X, bar.Y, Math.Max(filled, bar.Height), bar.Height), bar.Height / 2);
            using var brush = new SolidBrush(color);
            graphics.FillPath(brush, fill);
        }
        DrawLabel(graphics, caption, Ui.Caption, Ui.Theme.Secondary, 0, (int)bar.Bottom + Ui.S(3), Width);
    }
}

internal sealed class TokenStats : Painted
{
    private readonly (string Label, string Value)[] stats;

    public TokenStats(Ui ui, int width, TokenTotals tokens)
        : base(ui, width, Metrics.LineHeight(ui.Small) + ui.S(1) + Metrics.LineHeight(ui.Body))
    {
        stats =
        [
            ("5 h", Formatting.Tokens(tokens.FiveHours)),
            ("Aujourd'hui", Formatting.Tokens(tokens.Today)),
            ("7 jours", Formatting.Tokens(tokens.Week)),
        ];
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var x = 0;
        var valueY = Metrics.LineHeight(Ui.Small) + Ui.S(1);
        foreach (var (label, value) in stats)
        {
            var columnWidth = Math.Max(Metrics.TextWidth(label, Ui.Small), Metrics.TextWidth(value, Ui.Body)) + Ui.S(2);
            DrawLabel(e.Graphics, label, Ui.Small, Ui.Theme.Secondary, x, 0, columnWidth);
            DrawLabel(e.Graphics, value, Ui.Body, Ui.Theme.Text, x, valueY, columnWidth);
            x += columnWidth + Ui.S(14);
        }
    }
}

internal sealed class Divider : Painted
{
    public Divider(Ui ui, int width) : base(ui, width, Math.Max(1, ui.S(1)))
    {
    }

    protected override void OnPaint(PaintEventArgs e) => e.Graphics.Clear(Ui.Theme.Divider);
}

internal sealed class HistoryChart : Painted
{
    private readonly IReadOnlyList<HistoryPoint> points;
    private readonly AppSettings settings;
    private readonly DateTimeOffset start;
    private readonly DateTimeOffset end;
    private readonly string[] series;

    public HistoryChart(Ui ui, int width, IReadOnlyList<HistoryPoint> points, AppSettings settings, DateTimeOffset start, DateTimeOffset end)
        : base(ui, width, ui.S(90) + Metrics.LineHeight(ui.Small) * 2 + ui.S(6))
    {
        this.points = points;
        this.settings = settings;
        this.start = start;
        this.end = end;
        series = points.Select(point => point.Provider).Distinct().ToArray();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var small = Metrics.LineHeight(Ui.Small);
        var axisWidth = Metrics.TextWidth("100", Ui.Small) + Ui.S(6);
        var plot = new RectangleF(0, small / 2f, Width - axisWidth, Ui.S(90) - small);
        var span = Math.Max(1, (end - start).TotalSeconds);
        float X(DateTimeOffset date) => plot.X + (float)(Math.Clamp((date - start).TotalSeconds, 0, span) / span) * plot.Width;
        float Y(double percent) => plot.Bottom - (float)(Math.Clamp(percent, 0, 100) / 100) * plot.Height;

        using (var grid = new Pen(Ui.Theme.Divider, 1))
        {
            foreach (var mark in new[] { 0, 50, 100 })
            {
                graphics.DrawLine(grid, plot.X, Y(mark), plot.Right, Y(mark));
                DrawLabel(graphics, mark.ToString(System.Globalization.CultureInfo.InvariantCulture), Ui.Small, Ui.Theme.Secondary, (int)plot.Right + Ui.S(4), (int)(Y(mark) - small / 2f), axisWidth);
            }
        }
        DrawThreshold(graphics, plot, Y(settings.Warn), Theme.Orange);
        DrawThreshold(graphics, plot, Y(settings.Critical), Theme.Red);

        var stepHours = (end - start).TotalHours > 12 ? 6 : 3;
        for (var hour = stepHours; hour < (end - start).TotalHours; hour += stepHours)
        {
            var at = start.AddHours(hour);
            var label = $"{at.ToLocalTime().Hour} h";
            var labelWidth = Metrics.TextWidth(label, Ui.Small);
            DrawLabel(graphics, label, Ui.Small, Ui.Theme.Secondary, (int)(X(at) - labelWidth / 2f), (int)plot.Bottom + Ui.S(3), labelWidth + Ui.S(2));
        }

        for (var index = 0; index < series.Length; index++)
        {
            var color = Theme.Series[index % Theme.Series.Length];
            var line = points.Where(point => point.Provider == series[index]).OrderBy(point => point.Date).ToList();
            if (line.Count == 0) continue;
            var path = new List<PointF> { new(X(line[0].Date), Y(line[0].Percent)) };
            for (var step = 1; step < line.Count; step++)
            {
                path.Add(new PointF(X(line[step].Date), Y(line[step - 1].Percent)));
                path.Add(new PointF(X(line[step].Date), Y(line[step].Percent)));
            }
            using var pen = new Pen(color, Math.Max(1.5f, Ui.S(2) * 0.9f)) { LineJoin = LineJoin.Round };
            if (path.Count > 1) graphics.DrawLines(pen, path.ToArray());
        }

        var legendX = 0;
        var legendY = (int)plot.Bottom + Ui.S(3) + small + Ui.S(3);
        for (var index = 0; index < series.Length; index++)
        {
            var dot = Ui.S(7);
            using var brush = new SolidBrush(Theme.Series[index % Theme.Series.Length]);
            graphics.FillEllipse(brush, legendX, legendY + (small - dot) / 2f, dot, dot);
            var labelWidth = Metrics.TextWidth(series[index], Ui.Small) + Ui.S(2);
            DrawLabel(graphics, series[index], Ui.Small, Ui.Theme.Secondary, legendX + dot + Ui.S(4), legendY, labelWidth);
            legendX += dot + Ui.S(4) + labelWidth + Ui.S(12);
        }
    }

    private void DrawThreshold(Graphics graphics, RectangleF plot, float y, Color color)
    {
        using var pen = new Pen(Color.FromArgb(128, color), 1) { DashPattern = [3, 3] };
        graphics.DrawLine(pen, plot.X, y, plot.Right, y);
    }
}
