using AIQuotaMeter.Core;

namespace AIQuotaMeter;

internal static class Program
{
    private const string LaunchedKey = "app.launched";

    [STAThread]
    private static int Main(string[] args)
    {
        if (Cli.Handles(args)) return Cli.Run(args);

        using var mutex = Instance.Acquire(args.Contains(Instance.RelaunchFlag));
        if (mutex is null)
        {
            Instance.ShowRunning();
            return 0;
        }

        Updater.RemovePrevious(AppServices.Executable);
        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);
        var services = AppServices.Create();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, error) => Log(services.Paths, error.Exception);

        var firstLaunch = !services.Preferences.GetBool(LaunchedKey);
        services.Preferences.Set(LaunchedKey, true);
        using var show = Instance.ShowEvent();
        using var quit = Instance.QuitEvent();
        using (var context = new TrayContext(services, show, quit, firstLaunch))
        {
            Application.Run(context);
        }
        mutex.ReleaseMutex();
        return 0;
    }

    private static void Log(AppPaths paths, Exception exception)
    {
        try
        {
            File.AppendAllText(Path.Combine(paths.DataDir, "error.log"), $"{DateTimeOffset.Now:O} {exception}{Environment.NewLine}");
        }
        catch (IOException)
        {
        }
    }
}
