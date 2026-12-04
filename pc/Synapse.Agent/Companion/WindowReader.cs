using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using Synapse.Agent.Collect;

namespace Synapse.Agent.Companion;

/// <summary>
/// What the companion read of one window: its app, title and control text. <paramref name="HasPassword"/>
/// is true when a password field is showing in it, which also rules out taking a picture of it.
/// </summary>
public sealed record WindowText(IntPtr Handle, string App, string Title, string Text, bool HasPassword = false);

/// <summary>
/// Reads the window the user is working in through Windows UI Automation: the names of visible
/// controls and the values of plain text fields, as text, never as pixels. Never read: password
/// fields (their name is left out too), the lock screen and secure desktop, private browsing
/// windows, money apps and password managers, the owner's screen-lock tools, and this agent.
/// </summary>
public static class WindowReader
{
    public const int MaxElements = 450;
    public const int MaxDepth = 14;
    public const int MaxValue = 200;

    /// <summary>
    /// Never read or acted on, by process name. The owner's screen-lock tools are here so the
    /// companion can never read, press or close anything of theirs.
    /// </summary>
    public static readonly HashSet<string> NeverProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "LockApp", "LogonUI", "consent", "CredentialUIBroker", "Synapse",
        "HopeWatch", "HopeGuard",
        "1Password", "Bitwarden", "KeePass", "KeePassXC", "LastPass", "Dashlane", "NordPass",
    };

    /// <summary>Title words that mark money, payment or password screens: never read or acted on.</summary>
    public static readonly string[] NeverTitleWords =
    [
        "bank", "banking", "paypal", "wallet", "checkout", "payment", "pay now", "card details", "billing",
        "crypto", "binance", "coinbase", "revolut", "opay", "palmpay", "kuda", "moniepoint", "password manager",
        "sign in", "log in", "hope",
    ];

    public static bool Allowed(string? app, string? title)
    {
        if (string.IsNullOrEmpty(app) || NeverProcesses.Contains(app)) return false;
        if (title is null) return true;
        if (Privacy.SafeTitle(title) is null && !string.IsNullOrWhiteSpace(title)) return false;
        var t = title.ToLowerInvariant();
        return !NeverTitleWords.Any(w => System.Text.RegularExpressions.Regex.IsMatch(t, $@"\b{System.Text.RegularExpressions.Regex.Escape(w)}\b"));
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder s, int max);
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hwnd);

    public static IntPtr Foreground() => GetForegroundWindow();

    public static (string? App, string Title) Describe(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        string? app = null;
        try { using var p = Process.GetProcessById((int)pid); app = p.ProcessName; }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        var sb = new StringBuilder(512);
        GetWindowText(hwnd, sb, sb.Capacity);
        return (app, sb.ToString());
    }

    /// <summary>The window's text, or null when it may not be read.</summary>
    public static WindowText? Read(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return null;
        var (app, title) = Describe(hwnd);
        if (!Allowed(app, title)) return null;

        AutomationElement root;
        try { root = AutomationElement.FromHandle(hwnd); }
        catch (Exception e) when (e is ElementNotAvailableException or ArgumentException or COMException) { return null; }

        var lines = new List<string>();
        var hasPassword = false;
        var walker = TreeWalker.ControlViewWalker;
        void Walk(AutomationElement e, int depth)
        {
            if (depth > MaxDepth || lines.Count >= MaxElements) return;
            AutomationElement? child;
            try { child = walker.GetFirstChild(e); }
            catch (ElementNotAvailableException) { return; }
            while (child is not null && lines.Count < MaxElements)
            {
                Line(child, lines, ref hasPassword);
                Walk(child, depth + 1);
                try { child = walker.GetNextSibling(child); }
                catch (ElementNotAvailableException) { child = null; }
            }
        }
        try { Walk(root, 0); }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException) { }
        return new WindowText(hwnd, app!, title, string.Join("\n", lines), hasPassword);
    }

    private static void Line(AutomationElement e, List<string> lines, ref bool hasPassword)
    {
        try
        {
            var c = e.Current;
            if (c.IsOffscreen) return;
            if (c.IsPassword) { hasPassword = true; return; }
            var type = c.ControlType.ProgrammaticName.Replace("ControlType.", "");
            var name = c.Name?.Trim() ?? "";
            string? value = null;
            if ((c.ControlType == ControlType.Edit || c.ControlType == ControlType.Document || c.ControlType == ControlType.ComboBox) &&
                e.TryGetCurrentPattern(ValuePattern.Pattern, out var vp))
            {
                var v = ((ValuePattern)vp).Current.Value;
                if (!string.IsNullOrWhiteSpace(v)) value = v.Length > MaxValue ? v[..MaxValue] + "…" : v;
            }
            if (name.Length == 0 && value is null) return;
            lines.Add(value is null ? $"{type}: {name}" : $"{type}: {name} = {value}");
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException) { }
    }
}
