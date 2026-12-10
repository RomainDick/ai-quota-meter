using System.Diagnostics;
using AIQuotaMeter.Core;

namespace AIQuotaMeter;

internal sealed class AppServices
{
    private AppServices(AppPaths paths)
    {
        Directory.CreateDirectory(paths.DataDir);
        Paths = paths;
        Preferences = new Preferences(paths.PreferencesFile);
        Credentials = new ClaudeCredentials(new DpapiSecretStore(paths.ClaudeSessionFile), Preferences, paths.ClaudeCodeCredentialsFile, ClaudeOAuth.RenewAsync);
        Account = new ClaudeAccountQuota(Credentials, Preferences);
        Claude = new ClaudeProvider(paths.ClaudeProjectsDir, Account);
        Codex = new CodexProvider(paths.CodexSessionsDir);
        History = new HistoryStore(paths.HistoryFile);
    }

    public AppPaths Paths { get; }
    public Preferences Preferences { get; }
    public ClaudeCredentials Credentials { get; }
    public ClaudeAccountQuota Account { get; }
    public ClaudeProvider Claude { get; }
    public CodexProvider Codex { get; }
    public HistoryStore History { get; }

    public static string Executable => Environment.ProcessPath!;

    public static AppServices Create() => new(AppPaths.Default());

    public static void Open(Uri url) => Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true })?.Dispose();

    public static void Relaunch() => Process.Start(new ProcessStartInfo(Executable, Instance.RelaunchFlag) { UseShellExecute = false })?.Dispose();
}
