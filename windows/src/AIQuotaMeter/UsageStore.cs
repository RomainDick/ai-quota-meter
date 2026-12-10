using System.Diagnostics;
using AIQuotaMeter.Core;
using Timer = System.Windows.Forms.Timer;

namespace AIQuotaMeter;

internal enum UpdateStatus
{
    Idle,
    Checking,
    UpToDate,
    Installing,
    Failed,
}

internal sealed class UsageStore : IDisposable
{
    private const string AutoUpdateKey = "updates.automatic";
    private const string LastCheckKey = "updates.lastCheck";
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan UpdateTimerInterval = TimeSpan.FromHours(1);
    private static readonly TimeSpan UpdateCheckInterval = TimeSpan.FromHours(24);
    private static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MinimumSpinner = TimeSpan.FromSeconds(0.6);

    private readonly AppServices services;
    private readonly Notifier notifier;
    private readonly SynchronizationContext context;
    private readonly Timer refreshTimer = new() { Interval = (int)RefreshInterval.TotalMilliseconds };
    private readonly Timer updateTimer = new() { Interval = (int)UpdateTimerInterval.TotalMilliseconds };
    private CancellationTokenSource? login;
    private bool notifyPending;

    public UsageStore(AppServices services, Action<Notification> post)
    {
        this.services = services;
        notifier = new Notifier(services.Preferences, post);
        context = SynchronizationContext.Current!;
        Settings = AppSettings.Load(services.Preferences);
        ClaudeLoggedIn = services.Credentials.IsLoggedIn;
        refreshTimer.Tick += (_, _) => Refresh();
        updateTimer.Tick += (_, _) => CheckForUpdatesIfDue();
    }

    public event Action? Changed;
    public event Action? ExitRequested;

    public IReadOnlyList<ProviderUsage> Providers { get; private set; } = [];
    public AppSettings Settings { get; private set; }
    public bool IsRefreshing { get; private set; }
    public ReleaseInfo? Update { get; private set; }
    public UpdateStatus UpdateStatus { get; private set; }
    public string? UpdateError { get; private set; }
    public bool ClaudeLoggedIn { get; private set; }
    public bool ClaudeLoginInProgress => login is not null;
    public string? ClaudeLoginError { get; private set; }
    public bool CanSelfUpdate => Updater.CanSelfUpdate(AppServices.Executable);

    public IEnumerable<ProviderUsage> VisibleProviders => Providers.Where(provider => !Settings.IsHidden(provider.Id));

    public bool AutomaticUpdateCheck
    {
        get => services.Preferences.GetBool(AutoUpdateKey, true);
        set
        {
            services.Preferences.Set(AutoUpdateKey, value);
            Notify();
        }
    }

    public bool AccountQuota
    {
        get => services.Account.IsEnabled;
        set
        {
            if (value == AccountQuota) return;
            services.Preferences.Set(ClaudeAccountQuota.EnabledKey, value);
            services.Claude.ResetAccount();
            Refresh(true);
        }
    }

    public bool LaunchAtLogin
    {
        get => AutoStart.IsEnabled;
        set
        {
            AutoStart.Set(value);
            Notify();
        }
    }

    public async void Start()
    {
        Refresh();
        refreshTimer.Start();
        updateTimer.Start();
        await Task.Delay(FirstCheckDelay);
        CheckForUpdatesIfDue();
    }

    public void ApplySettings(AppSettings settings)
    {
        if (settings.Equals(Settings)) return;
        Settings = settings;
        settings.Save(services.Preferences);
        Notify();
    }

    public DateTimeOffset? Projection(ProviderUsage provider) => services.History.Projection(provider, DateTimeOffset.UtcNow);

    public IReadOnlyList<HistoryPoint> HistoryPoints(DateTimeOffset now) =>
        services.History.Points(VisibleProviders, TimeBounds.StartOfDay(now), now);

    public async void Refresh(bool force = false)
    {
        if (IsRefreshing) return;
        IsRefreshing = true;
        var started = Stopwatch.StartNew();
        Notify();
        try
        {
            var now = DateTimeOffset.UtcNow;
            var claude = services.Claude;
            var codex = services.Codex;
            Apply(await Task.Run(async () => new[] { await claude.LoadAsync(now, force), codex.Load(now) }), now);
            if (started.Elapsed < MinimumSpinner) await Task.Delay(MinimumSpinner - started.Elapsed);
        }
        finally
        {
            IsRefreshing = false;
            Notify();
        }
    }

    public async void LoginToClaude()
    {
        if (login is not null) return;
        ClaudeLoginError = null;
        login = new CancellationTokenSource();
        Notify();
        try
        {
            services.Credentials.Save(await ClaudeOAuth.LoginAsync(AppServices.Open, login.Token));
            ClaudeLoggedIn = true;
            notifier.ResetLoginExpired();
            services.Claude.ResetAccount();
        }
        catch (ClaudeLoginException exception) when (exception.Failure == ClaudeLoginFailure.Cancelled)
        {
        }
        catch (ClaudeLoginException exception)
        {
            ClaudeLoginError = exception.Message;
        }
        finally
        {
            login.Dispose();
            login = null;
            Notify();
        }
        if (ClaudeLoggedIn) Refresh(true);
    }

    public void CancelClaudeLogin() => login?.Cancel();

    public void LogoutFromClaude()
    {
        services.Credentials.Logout();
        ClaudeLoggedIn = false;
        services.Claude.ResetAccount();
        Refresh(true);
    }

    public async void CheckForUpdates(bool manual)
    {
        if (UpdateStatus is UpdateStatus.Checking or UpdateStatus.Installing) return;
        UpdateStatus = manual ? UpdateStatus.Checking : UpdateStatus.Idle;
        Notify();
        try
        {
            var release = await Updater.LatestReleaseAsync();
            services.Preferences.Set(LastCheckKey, Dates.ToEpoch(DateTimeOffset.UtcNow));
            if (Updater.IsNewer(release, Updater.CurrentVersion))
            {
                Update = release;
                UpdateStatus = UpdateStatus.Idle;
                if (Settings.Notifications) notifier.AnnounceUpdate(release.Version);
            }
            else
            {
                Update = null;
                UpdateStatus = manual ? UpdateStatus.UpToDate : UpdateStatus.Idle;
            }
        }
        catch (UpdateException exception)
        {
            UpdateError = exception.Message;
            UpdateStatus = manual ? UpdateStatus.Failed : UpdateStatus.Idle;
        }
        Notify();
    }

    public async void InstallUpdate()
    {
        if (Update is not { } release) return;
        if (!CanSelfUpdate)
        {
            AppServices.Open(release.PageUrl);
            return;
        }
        UpdateStatus = UpdateStatus.Installing;
        Notify();
        try
        {
            await Task.Run(() => Updater.InstallAsync(release, AppServices.Executable));
            AppServices.Relaunch();
            ExitRequested?.Invoke();
        }
        catch (Exception exception) when (exception is UpdateException or IOException or UnauthorizedAccessException)
        {
            UpdateError = exception.Message;
            UpdateStatus = UpdateStatus.Failed;
            Notify();
        }
    }

    public void Uninstall()
    {
        var answer = MessageBox.Show(
            "Le démarrage automatique sera retiré, la connexion Claude, l'historique et les réglages seront supprimés, puis l'application sera effacée.",
            "Désinstaller AI Quota Meter ?",
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.OK) return;
        refreshTimer.Stop();
        updateTimer.Stop();
        AutoStart.Set(false);
        services.Credentials.Logout();
        Uninstaller.Run(services.Paths.DataDir, AppServices.Executable);
        ExitRequested?.Invoke();
    }

    public void Quit() => ExitRequested?.Invoke();

    public void Dispose()
    {
        refreshTimer.Dispose();
        updateTimer.Dispose();
        login?.Cancel();
    }

    private void CheckForUpdatesIfDue()
    {
        if (!AutomaticUpdateCheck) return;
        var last = Dates.FromEpoch(services.Preferences.GetDouble(LastCheckKey));
        if (DateTimeOffset.UtcNow - last < UpdateCheckInterval && Update is null) return;
        CheckForUpdates(false);
    }

    private void Apply(ProviderUsage[] loaded, DateTimeOffset now)
    {
        Providers = loaded;
        services.History.Record(loaded, now);
        if (loaded.Any(provider => provider.LoginNeed == ClaudeLoginNeed.Reconnect))
        {
            ClaudeLoggedIn = false;
            if (Settings.Notifications) notifier.AnnounceLoginExpired();
        }
        if (Settings.Notifications) notifier.Evaluate(loaded, Settings, now);
        Notify();
    }

    private void Notify()
    {
        if (notifyPending) return;
        notifyPending = true;
        context.Post(_ =>
        {
            notifyPending = false;
            Changed?.Invoke();
        }, null);
    }
}
