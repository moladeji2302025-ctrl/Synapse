using System.Runtime.InteropServices;
using System.Windows.Automation;
using Synapse.Agent.Act;

namespace Synapse.Agent.Companion;

/// <summary>One step of a plan the user asked the companion to carry out.</summary>
public sealed record PlanStep(string Kind, string Target, string? Value);

/// <summary>
/// Carries out a plan in the window the companion read, through UI Automation: press a control
/// by its exact name, put plain text in a field, move focus, or open an https link. Before every
/// step the window is checked again (still there, still allowed); a password field is never
/// touched; the user can stop at any moment. Nothing outside the plan's four kinds is possible:
/// no keystrokes, no commands, no payments.
/// </summary>
public static class StepRunner
{
    public static readonly HashSet<string> Kinds = ["invoke", "set_value", "focus", "open_url"];

    /// <summary>Runs the steps in order; returns how many were done, stopping at the first that fails.</summary>
    public static async Task<int> Run(IntPtr hwnd, IReadOnlyList<PlanStep> steps, CancellationToken stop, Action<int>? onStep = null)
    {
        var done = 0;
        foreach (var s in steps)
        {
            if (stop.IsCancellationRequested) break;
            onStep?.Invoke(done);
            if (!await Task.Run(() => One(hwnd, s), stop)) break;
            done++;
            await Task.Delay(450, stop).ContinueWith(_ => { });
        }
        return done;
    }

    private static bool One(IntPtr hwnd, PlanStep s)
    {
        if (!Kinds.Contains(s.Kind)) return false;
        if (s.Kind == "open_url")
        {
            var u = PcActuator.SafeUrl(s.Target);
            if (u is null || u.Scheme != Uri.UriSchemeHttps) return false;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        if (!WindowReader.IsWindow(hwnd)) return false;
        var (app, title) = WindowReader.Describe(hwnd);
        if (!WindowReader.Allowed(app, title)) return false;
        try
        {
            var root = AutomationElement.FromHandle(hwnd);
            var target = root.FindFirst(TreeScope.Descendants, new AndCondition(
                new PropertyCondition(AutomationElement.NameProperty, s.Target),
                new PropertyCondition(AutomationElement.IsOffscreenProperty, false)));
            if (target is null || target.Current.IsPassword || !target.Current.IsEnabled) return false;
            WindowReader.SetForegroundWindow(hwnd);
            switch (s.Kind)
            {
                case "focus":
                    target.SetFocus();
                    return true;
                case "set_value":
                    if (s.Value is null || s.Value.Length > 500) return false;
                    if (!target.TryGetCurrentPattern(ValuePattern.Pattern, out var vp) || ((ValuePattern)vp).Current.IsReadOnly) return false;
                    ((ValuePattern)vp).SetValue(s.Value);
                    return true;
                case "invoke":
                    if (target.TryGetCurrentPattern(InvokePattern.Pattern, out var ip)) { ((InvokePattern)ip).Invoke(); return true; }
                    if (target.TryGetCurrentPattern(TogglePattern.Pattern, out var tp)) { ((TogglePattern)tp).Toggle(); return true; }
                    if (target.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var sp)) { ((SelectionItemPattern)sp).Select(); return true; }
                    if (target.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ep)) { ((ExpandCollapsePattern)ep).Expand(); return true; }
                    return false;
                default:
                    return false;
            }
        }
        catch (Exception e) when (e is ElementNotAvailableException or ElementNotEnabledException or InvalidOperationException or COMException or ArgumentException)
        {
            return false;
        }
    }
}
