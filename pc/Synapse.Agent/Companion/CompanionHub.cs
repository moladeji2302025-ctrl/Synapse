namespace Synapse.Agent.Companion;

/// <summary>
/// What the companion shares with the rest of the app: its mood (so the dashboard's face shows the
/// same state), and a way for any window to bring it up. Mood changes come from the UI thread.
/// </summary>
public sealed class CompanionHub
{
    public string Mood { get; private set; } = "idle";
    public event Action? Changed;

    /// <summary>Set by the tray, which owns the companion window.</summary>
    public Action? OpenWindow { get; set; }

    public void Set(string mood)
    {
        if (mood == Mood) return;
        Mood = mood;
        Changed?.Invoke();
    }

    public void Open() => OpenWindow?.Invoke();
}
