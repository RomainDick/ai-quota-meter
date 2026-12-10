using System.Text;
using AIQuotaMeter.Core;

namespace AIQuotaMeter;

internal static class Cli
{
    private static readonly string[] Commands = ["--claude-login", "--claude-logout", "--claude-quota", "--update"];

    public static bool Handles(string[] args) => args.Length > 0 && Commands.Contains(args[0]);

    public static int Run(string[] args)
    {
        if (Native.AttachConsole(Native.AttachParentProcess)) Console.WriteLine();
        var previous = Console.OutputEncoding;
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            return Execute(args).GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is ClaudeLoginException or UpdateException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }
        finally
        {
            Console.Out.Flush();
            Console.OutputEncoding = previous;
        }
    }

    private static async Task<int> Execute(string[] args)
    {
        switch (args[0])
        {
            case "--claude-login":
                var services = AppServices.Create();
                Console.WriteLine("Valide la connexion dans le navigateur qui vient de s'ouvrir…");
                services.Credentials.Save(await ClaudeOAuth.LoginAsync(AppServices.Open, CancellationToken.None));
                Console.WriteLine("Connecté à Claude.");
                return 0;
            case "--claude-logout":
                AppServices.Create().Credentials.Logout();
                Console.WriteLine("Déconnecté de Claude.");
                return 0;
            case "--claude-quota":
                var account = AppServices.Create().Account;
                await account.RefreshIfDueAsync(DateTimeOffset.UtcNow, true, args.Contains("--renew"));
                Console.WriteLine(account.Latest is { } quota
                    ? $"Compte Claude : 5 h {Describe(quota.FiveHour)} · semaine {Describe(quota.Weekly)}"
                    : $"Compte Claude : {(account.IsEnabled ? account.Problem ?? "quota indisponible" : "lecture désactivée dans les réglages")}");
                return 0;
            default:
                return await Update();
        }
    }

    private static async Task<int> Update()
    {
        var release = await Updater.LatestReleaseAsync();
        if (!Updater.IsNewer(release, Updater.CurrentVersion))
        {
            Console.WriteLine($"Déjà à jour ({Updater.CurrentVersion})");
            return 0;
        }
        Console.WriteLine($"Mise à jour {Updater.CurrentVersion} → {release.Version}");
        await Updater.InstallAsync(release, AppServices.Executable);
        if (Instance.QuitRunning()) AppServices.Relaunch();
        Console.WriteLine($"Version {release.Version} installée dans {AppServices.Executable}");
        return 0;
    }

    private static string Describe(QuotaWindow? window) =>
        window is null ? "—" : $"{Formatting.Percent(window.UsedPercent)} (reset {Formatting.Time(window.ResetsAt)})";
}
