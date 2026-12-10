using AIQuotaMeter.Core;
using Microsoft.Win32;

namespace AIQuotaMeter;

internal sealed class TrayContext : ApplicationContext
{
    private const int TooltipLimit = 127;
    private const int BalloonTimeout = 5000;
    private static readonly TimeSpan ReopenGuard = TimeSpan.FromMilliseconds(300);

    private readonly Control invoker = new();
    private readonly NotifyIcon icon;
    private readonly TrayIconRenderer renderer = new();
    private readonly UsageStore store;
    private readonly PopupForm popup;
    private readonly RegisteredWaitHandle showWait;
    private readonly RegisteredWaitHandle quitWait;
    private SettingsForm? settings;

    public TrayContext(AppServices services, EventWaitHandle show, EventWaitHandle quit, bool firstLaunch)
    {
        invoker.CreateControl();
        store = new UsageStore(services, Post);
        popup = new PopupForm(store);
        popup.SettingsRequested += ShowSettings;

        var menu = new ContextMenuStrip();
        menu.Items.Add("Ouvrir", null, (_, _) => ShowPopup(DefaultAnchor()));
        menu.Items.Add("Actualiser", null, (_, _) => store.Refresh(true));
        menu.Items.Add("Réglages…", null, (_, _) => ShowSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quitter", null, (_, _) => ExitThread());

        icon = new NotifyIcon { ContextMenuStrip = menu, Text = "AI Quota Meter" };
        icon.MouseUp += OnIconMouseUp;
        icon.BalloonTipClicked += (_, _) => ShowPopup(DefaultAnchor());
        UpdateIcon();
        icon.Visible = true;

        store.Changed += UpdateIcon;
        store.ExitRequested += ExitThread;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        showWait = ThreadPool.RegisterWaitForSingleObject(show, (_, _) => invoker.BeginInvoke(() => ShowPopup(DefaultAnchor())), null, Timeout.Infinite, false);
        quitWait = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => invoker.BeginInvoke(ExitThread), null, Timeout.Infinite, false);

        store.Start();
        if (firstLaunch) invoker.BeginInvoke(() => ShowPopup(DefaultAnchor()));
    }

    protected override void ExitThreadCore()
    {
        showWait.Unregister(null);
        quitWait.Unregister(null);
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        icon.Visible = false;
        settings?.Close();
        store.Dispose();
        base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            icon.ContextMenuStrip?.Dispose();
            icon.Dispose();
            renderer.Dispose();
            popup.Dispose();
            settings?.Dispose();
            invoker.Dispose();
        }
        base.Dispose(disposing);
    }

    private static Point DefaultAnchor()
    {
        var area = Screen.PrimaryScreen!.WorkingArea;
        return new Point(area.Right, area.Bottom);
    }

    private void OnIconMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (popup.Visible)
        {
            popup.Hide();
            return;
        }
        if (DateTime.UtcNow - popup.HiddenAt < ReopenGuard) return;
        ShowPopup(Cursor.Position);
    }

    private void ShowPopup(Point anchor)
    {
        popup.ShowAt(anchor);
        store.Refresh();
    }

    private void ShowSettings()
    {
        if (settings is { IsDisposed: false })
        {
            settings.Activate();
            return;
        }
        settings = new SettingsForm(store);
        settings.FormClosed += (_, _) => settings = null;
        settings.Show();
        settings.Activate();
    }

    private void Post(Notification notification)
    {
        if (!icon.Visible) return;
        icon.ShowBalloonTip(BalloonTimeout, notification.Title, notification.Body, ToolTipIcon.None);
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)
        {
            invoker.BeginInvoke(UpdateIcon);
        }
    }

    private void UpdateIcon()
    {
        var now = DateTimeOffset.UtcNow;
        var active = store.VisibleProviders.Where(provider => provider.IsActive(now)).ToList();
        var items = active.Select(provider =>
        {
            var percent = provider.FiveHour!.EffectivePercent(now);
            return new GaugeItem(provider.ShortName, percent, Theme.For(store.Settings.SeverityFor(percent)), provider.IsStale(now));
        }).ToList();
        icon.Icon = renderer.Render(items, store.Settings.DisplayMode == DisplayMode.Text);
        renderer.ReleasePrevious();
        var tooltip = items.Count == 0
            ? "AI Quota Meter"
            : string.Join(" · ", active.Zip(items, (provider, item) => $"{provider.Name} {Formatting.Percent(item.Percent)}"));
        icon.Text = tooltip.Length > TooltipLimit ? tooltip[..TooltipLimit] : tooltip;
    }
}
