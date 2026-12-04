using System.Runtime.InteropServices;

namespace Synapse.Agent.Companion;

/// <summary>
/// Ctrl+Alt+Space from anywhere brings the companion up (or puts it away). A message-only window
/// receives the key; if another program already holds it, there is simply no shortcut.
/// </summary>
internal sealed class HotKey : NativeWindow, IDisposable
{
    private const int WmHotkey = 0x0312, Id = 0x5359;
    private const uint Control = 0x2, Alt = 0x1, NoRepeat = 0x4000, Space = 0x20;

    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    public event Action? Pressed;

    public HotKey()
    {
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) });   // HWND_MESSAGE
        RegisterHotKey(Handle, Id, Control | Alt | NoRepeat, Space);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmHotkey && m.WParam.ToInt32() == Id) Pressed?.Invoke();
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero)
        {
            UnregisterHotKey(Handle, Id);
            DestroyHandle();
        }
    }
}
