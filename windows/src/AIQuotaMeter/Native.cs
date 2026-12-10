using System.Runtime.InteropServices;

namespace AIQuotaMeter;

internal static partial class Native
{
    public const int AttachParentProcess = -1;
    public const int AllowAnyProcess = -1;
    public const int ClassDropShadow = 0x20000;
    public const int ToolWindow = 0x80;
    private const int WindowCornerPreference = 33;
    private const int RoundCorners = 2;

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AttachConsole(int processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(int processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyIcon(IntPtr icon);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static void RoundWindowCorners(IntPtr window)
    {
        var preference = RoundCorners;
        DwmSetWindowAttribute(window, WindowCornerPreference, ref preference, sizeof(int));
    }
}
