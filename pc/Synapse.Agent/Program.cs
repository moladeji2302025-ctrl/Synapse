using Synapse.Agent.Act;
using Synapse.Agent.Engine;
using Synapse.Agent.Ui;

namespace Synapse.Agent;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // One agent per Windows user.
        using var single = new Mutex(true, @"Local\Synapse.Agent", out var first);
        var open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Synapse.Agent.Open");
        if (!first)
        {
            open.Set();   // launching again opens the window of the copy that is running
            return;
        }

        ApplicationConfiguration.Initialize();
        using var graph = new AgentGraph();
        var ui = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(ui);
        using var tray = new TrayApp(graph);
        var waiter = new Thread(() => { while (open.WaitOne()) ui.Post(_ => tray.Open(), null); }) { IsBackground = true };
        waiter.Start();
        using var triggers = new TriggerListener(graph, ui);
        using var engine = new PcEngine(graph, ui);
        graph.Wiped += engine.Reset;
        graph.Start();
        triggers.Start();
        engine.Start();
        graph.Presence.Start();
        Application.Run(tray);
        graph.Presence.GoOfflineNow();   // quitting: the other devices see it at once
    }
}
