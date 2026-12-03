using System.Runtime.InteropServices;
using System.Text;

namespace Synapse.Agent.Collect;

/// <summary>The few Win32 calls the collectors need.</summary>
internal static partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInputInfo
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInputInfo info);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int count);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    /// <summary>Milliseconds since the last keyboard or mouse input (the time only, never the input).</summary>
    public static long MsSinceInput()
    {
        var info = new LastInputInfo { cbSize = (uint)Marshal.SizeOf<LastInputInfo>() };
        if (!GetLastInputInfo(ref info)) return 0;
        return (uint)Environment.TickCount - info.dwTime;
    }

    /// <summary>The foreground window's process name and title, or nulls.</summary>
    public static (string? App, string? Title) Foreground()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return (null, null);
        GetWindowThreadProcessId(hwnd, out var pid);
        string? app;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)pid);
            app = p.ProcessName;
        }
        catch (ArgumentException)
        {
            return (null, null);
        }
        var sb = new StringBuilder(512);
        GetWindowText(hwnd, sb, sb.Capacity);
        return (app, sb.ToString());
    }
}
