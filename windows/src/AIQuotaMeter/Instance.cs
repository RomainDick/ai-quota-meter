namespace AIQuotaMeter;

internal static class Instance
{
    public const string RelaunchFlag = "--relaunch";
    private const string MutexName = @"Local\AIQuotaMeter";
    private const string ShowName = @"Local\AIQuotaMeter.Show";
    private const string QuitName = @"Local\AIQuotaMeter.Quit";
    private static readonly TimeSpan RelaunchWait = TimeSpan.FromSeconds(15);

    public static Mutex? Acquire(bool relaunch)
    {
        var mutex = new Mutex(false, MutexName);
        try
        {
            if (mutex.WaitOne(relaunch ? RelaunchWait : TimeSpan.Zero)) return mutex;
        }
        catch (AbandonedMutexException)
        {
            return mutex;
        }
        mutex.Dispose();
        return null;
    }

    public static EventWaitHandle ShowEvent() => new(false, EventResetMode.AutoReset, ShowName);

    public static EventWaitHandle QuitEvent() => new(false, EventResetMode.AutoReset, QuitName);

    public static void ShowRunning()
    {
        Native.AllowSetForegroundWindow(Native.AllowAnyProcess);
        using var show = ShowEvent();
        show.Set();
    }

    public static bool QuitRunning()
    {
        if (!EventWaitHandle.TryOpenExisting(QuitName, out var quit)) return false;
        using (quit) quit.Set();
        return true;
    }
}
