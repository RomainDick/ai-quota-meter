using System.Diagnostics;

namespace AIQuotaMeter;

internal static class Uninstaller
{
    private const string InstallFolderName = "AIQuotaMeter";
    private const string ShortcutName = "AI Quota Meter.lnk";

    public static void Run(string dataDir, string executable)
    {
        try
        {
            Directory.Delete(dataDir, true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
        var shortcut = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), ShortcutName);
        File.Delete(shortcut);

        var folder = Path.GetDirectoryName(executable)!;
        var script = $"ping 127.0.0.1 -n 3 > nul & del /f /q \"{executable}\" \"{executable}.old\"";
        if (Path.GetFileName(folder) == InstallFolderName) script += $" & rmdir \"{folder}\"";
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c {script}")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath(),
        })?.Dispose();
    }
}
