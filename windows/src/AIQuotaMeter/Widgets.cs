namespace AIQuotaMeter;

internal static class Widgets
{
    public static Label Label(string text, Font font, Color color, int maxWidth) => new()
    {
        Text = text,
        Font = font,
        ForeColor = color,
        AutoSize = true,
        MaximumSize = new Size(maxWidth, 0),
        Margin = Padding.Empty,
        Padding = Padding.Empty,
        BackColor = Color.Transparent,
        UseMnemonic = false,
    };

    public static Button Button(string text, Font font, Action click, bool enabled = true)
    {
        var button = new Button
        {
            Text = text,
            Font = font,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            UseVisualStyleBackColor = true,
            Enabled = enabled,
            Margin = Padding.Empty,
            UseMnemonic = false,
        };
        button.Click += (_, _) => click();
        return button;
    }

    public static Panel Split(int width, Control left, Control? right, Color background)
    {
        var height = Math.Max(left.PreferredSize.Height, right?.PreferredSize.Height ?? 0);
        var panel = new Panel { Width = width, Height = height, Margin = Padding.Empty, BackColor = background };
        left.Location = new Point(0, (height - left.PreferredSize.Height) / 2);
        panel.Controls.Add(left);
        if (right is not null)
        {
            right.Size = right.PreferredSize;
            right.Location = new Point(width - right.Width, (height - right.Height) / 2);
            panel.Controls.Add(right);
        }
        return panel;
    }

    public static FlowLayoutPanel Stack(FlowDirection direction, Color background, params Control[] children)
    {
        var stack = new FlowLayoutPanel
        {
            FlowDirection = direction,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = background,
        };
        stack.Controls.AddRange(children);
        return stack;
    }
}
