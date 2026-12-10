using AIQuotaMeter.Core;

namespace AIQuotaMeter;

internal sealed class PopupForm : Form
{
    private const int PopupWidth = 330;
    private const int Inset = 14;
    private const int SectionGap = 14;
    private const int ItemGap = 8;

    private readonly UsageStore store;
    private readonly FlowLayoutPanel content;
    private Ui? ui;
    private Point anchor;

    public PopupForm(UsageStore store)
    {
        this.store = store;
        Text = "AI Quota Meter";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        content = Widgets.Stack(FlowDirection.TopDown, Color.Transparent);
        Controls.Add(content);
        store.Changed += OnStoreChanged;
    }

    public event Action? SettingsRequested;

    public DateTime HiddenAt { get; private set; }

    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ClassStyle |= Native.ClassDropShadow;
            parameters.ExStyle |= Native.ToolWindow;
            return parameters;
        }
    }

    public void ShowAt(Point point)
    {
        anchor = point;
        _ = Handle;
        Rebuild();
        Show();
        Activate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.RoundWindowCorners(Handle);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        HiddenAt = DateTime.UtcNow;
        Hide();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) Hide();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        if (Visible) Rebuild();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (ui is null) return;
        using var pen = new Pen(ui.Theme.Divider);
        e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            store.Changed -= OnStoreChanged;
            ui?.Dispose();
        }
        base.Dispose(disposing);
    }

    private void OnStoreChanged()
    {
        if (Visible) Rebuild();
    }

    private void Rebuild()
    {
        SuspendLayout();
        content.SuspendLayout();
        var previous = content.Controls.Cast<Control>().ToList();
        content.Controls.Clear();
        previous.ForEach(control => control.Dispose());
        ui?.Dispose();
        var look = new Ui(this);
        ui = look;
        BackColor = look.Theme.Background;
        var width = look.S(PopupWidth - 2 * Inset);
        var now = DateTimeOffset.UtcNow;

        if (store.Update is { } update)
        {
            AddUpdateBanner(look, width, update);
            AddDivider(look, width);
        }
        foreach (var provider in store.VisibleProviders)
        {
            AddProvider(look, width, provider, now);
            if (provider.LoginNeed is { } need) AddLoginRow(look, width, need);
            AddDivider(look, width);
        }
        var points = store.HistoryPoints(now);
        if (points.Count >= 2)
        {
            Add(look, Widgets.Label("Fenêtre 5 h aujourd'hui", look.Body, look.Theme.Text, width), 6);
            Add(look, new HistoryChart(look, width, points, store.Settings, TimeBounds.StartOfDay(now), now), SectionGap);
            AddDivider(look, width);
        }
        AddButtons(look, width);

        content.ResumeLayout(true);
        var inset = look.S(Inset);
        content.Location = new Point(inset, inset);
        ClientSize = new Size(look.S(PopupWidth), content.PreferredSize.Height + 2 * inset);
        ResumeLayout(true);
        Reposition(look);
        Invalidate(true);
    }

    private void Reposition(Ui look)
    {
        var area = Screen.FromPoint(anchor).WorkingArea;
        var margin = look.S(8);
        var x = Math.Max(area.Left + margin, Math.Min(anchor.X - Width / 2, area.Right - Width - margin));
        var y = Math.Max(area.Top + margin, Math.Min(anchor.Y - Height - margin, area.Bottom - Height - margin));
        Location = new Point(x, y);
    }

    private void Add(Ui look, Control control, int gap = ItemGap)
    {
        control.Margin = new Padding(0, 0, 0, look.S(gap));
        content.Controls.Add(control);
    }

    private void AddDivider(Ui look, int width)
    {
        if (content.Controls.Count > 0)
        {
            var last = content.Controls[^1];
            last.Margin = new Padding(0, 0, 0, look.S(SectionGap));
        }
        Add(look, new Divider(look, width), SectionGap);
    }

    private void AddProvider(Ui look, int width, ProviderUsage provider, DateTimeOffset now)
    {
        var active = provider.IsActive(now);
        var age = provider.QuotaUpdatedAt is { } updated ? Formatting.Age(updated, now) : null;
        Add(look, new ProviderHeader(look, width, provider.Name, active, active && age is not null && provider.IsStale(now), age));
        if (provider.FiveHour is { } window)
        {
            if (active)
            {
                Add(look, Quota(look, width, "Fenêtre 5 h", window, now));
                if (store.Projection(provider) is { } projection)
                {
                    Add(look, Widgets.Label($"↗ Quota atteint vers {Formatting.Time(projection)} au rythme actuel", look.Caption, Theme.Orange, width));
                }
            }
            else
            {
                Add(look, Widgets.Label("Fenêtre 5 h expirée : quota disponible", look.Caption, look.Theme.Secondary, width));
            }
        }
        if (provider.Weekly is { } weekly) Add(look, Quota(look, width, "Semaine", weekly, now));
        if (provider.Detail is { } detail && provider.FiveHour is null)
        {
            Add(look, Widgets.Label(detail, look.Caption, look.Theme.Secondary, width));
        }
        if (provider.Tokens.Week > 0) Add(look, new TokenStats(look, width, provider.Tokens));
    }

    private QuotaRow Quota(Ui look, int width, string title, QuotaWindow window, DateTimeOffset now)
    {
        var percent = window.EffectivePercent(now);
        return new QuotaRow(look, width, title, percent, Theme.For(store.Settings.SeverityFor(percent)), Formatting.Remaining(window.ResetsAt, now));
    }

    private void AddLoginRow(Ui look, int width, ClaudeLoginNeed need)
    {
        if (store.ClaudeLoginInProgress)
        {
            Add(look, Widgets.Split(width,
                Widgets.Label("Valide la connexion dans ton navigateur…", look.Caption, look.Theme.Text, width),
                Widgets.Button("Annuler", look.Caption, store.CancelClaudeLogin),
                look.Theme.Background));
        }
        else
        {
            Add(look, Widgets.Button(need == ClaudeLoginNeed.Reconnect ? "Se reconnecter à Claude" : "Se connecter à Claude", look.Body, store.LoginToClaude));
        }
        if (store.ClaudeLoginError is { } error) Add(look, Widgets.Label(error, look.Caption, Theme.Red, width));
    }

    private void AddUpdateBanner(Ui look, int width, ReleaseInfo update)
    {
        var link = new LinkLabel
        {
            Text = $"Installée : {Updater.CurrentVersion} · voir les nouveautés",
            Font = look.Caption,
            AutoSize = true,
            Margin = Padding.Empty,
            LinkColor = look.Theme.Accent,
            ActiveLinkColor = look.Theme.Accent,
            LinkBehavior = LinkBehavior.HoverUnderline,
            BackColor = Color.Transparent,
        };
        link.LinkClicked += (_, _) => AppServices.Open(update.PageUrl);
        var texts = Widgets.Stack(FlowDirection.TopDown, look.Theme.Background,
            Widgets.Label($"Version {update.Version} disponible", look.Strong, look.Theme.Text, width), link);
        Control action = store.UpdateStatus == UpdateStatus.Installing
            ? Widgets.Label("Installation…", look.Caption, look.Theme.Secondary, width)
            : Widgets.Button(store.CanSelfUpdate ? "Mettre à jour" : "Télécharger", look.Body, store.InstallUpdate);
        Add(look, Widgets.Split(width, texts, action, look.Theme.Background), 6);
        if (store.UpdateStatus == UpdateStatus.Failed && store.UpdateError is { } error)
        {
            Add(look, Widgets.Label(error, look.Caption, Theme.Red, width));
        }
    }

    private void AddButtons(Ui look, int width)
    {
        var left = Widgets.Stack(FlowDirection.LeftToRight, look.Theme.Background,
            Widgets.Button("Réglages", look.Body, () =>
            {
                Hide();
                SettingsRequested?.Invoke();
            }),
            Widgets.Button(store.IsRefreshing ? "Actualisation…" : "Actualiser", look.Body, () => store.Refresh(true), !store.IsRefreshing));
        left.Controls[1].Margin = new Padding(look.S(6), 0, 0, 0);
        Add(look, Widgets.Split(width, left, Widgets.Button("Quitter", look.Body, store.Quit), look.Theme.Background), 0);
    }
}
