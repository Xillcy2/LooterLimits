using Meitou.Modding;
using Meitou.Simulation;

namespace LooterLimits;

/// <summary>
/// Looter Limits: fewer NPCs pile onto one downed or dead person to loot them. See README.txt.
/// </summary>
public sealed class LooterLimitsMod : IMod
{
    internal static ModContext? Context;

    public void Initialize(ModContext c)
    {
        Context = c;
        var on = new List<string>();
        var off = new List<string>();

        var settings = new LooterLimitsSettings();
        var group = c.AddSettings(settings);
        Options.Current = settings.ToOptions();
        group.Changed += _ => Options.Current = settings.ToOptions();

        c.AddSystem("looterlimits", _ => new LooterLimitsSystem(), SystemAnchor.End);

        foreach (var hook in Hooks.All)
        {
            // The start limit exists only where the game starts loots through its chooser (0.22.2 nightlies): elsewhere it is not needed.
            bool startGate = hook.Find == StartGate.Target;
            if (startGate && hook.Find() is null) continue;
            if (Hooks.Problem(hook) is { } problem)
            {
                if (startGate) StartGate.On = false;
                off.Add($"{hook.Name} ({problem})");
                continue;
            }
            try
            {
                c.Harmony.Patch(hook.Find()!, hook.Prefix, hook.Postfix);
                on.Add(hook.Name);
            }
            catch (Exception e)
            {
                if (hook.Find == StartGate.Target) StartGate.On = false;
                off.Add($"{hook.Name} (patch refused: {e.GetBaseException().Message})");
            }
        }

        c.AddDebugCommand("Looter Limits: status", _ => Status());
        c.Log($"ready {c.Manifest.Version}: {Options.Current.Describe()}; on: {Join(on)}; off: {Join(off)}");
    }

    internal static string Status() => LooterLimitsSystem.Current?.Status() ?? "Looter Limits: no world yet";

    static string Join(List<string> parts) => parts.Count == 0 ? "none" : string.Join(", ", parts);
}
