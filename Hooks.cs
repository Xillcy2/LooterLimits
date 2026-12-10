using System.Reflection;
using HarmonyLib;
using Meitou.Game.DevTools;

namespace LooterLimits;

/// <summary>One Harmony patch and the game member it needs.</summary>
internal sealed record Hook(string Name, string Wanted, Func<MethodBase?> Find, HarmonyMethod? Prefix = null, HarmonyMethod? Postfix = null,
    Func<string?>? Also = null);

/// <summary>Everything the mod patches, found by name in one place. A missing member switches its part off with a log line.</summary>
internal static class Hooks
{
    internal static readonly Hook[] All =
    [
        new("looting limit", "CarrySystem.LootTarget", Limiter.LootTarget,
            Prefix: new HarmonyMethod(typeof(Limiter), nameof(Limiter.BeforeLootTarget)),
            Postfix: new HarmonyMethod(typeof(Limiter), nameof(Limiter.AfterLootTarget)), Also: Limiter.Bind),
        new("weapon looting limit", "CarrySystem.FindWeapon", Limiter.FindWeapon,
            Postfix: new HarmonyMethod(typeof(Limiter), nameof(Limiter.AfterFindWeapon)), Also: Limiter.Bind),
        new("looting start limit (0.22.2 nightlies)", "LootGoals.StartLoot(World, int, TaskType, CharacterId)", StartGate.Target,
            Prefix: new HarmonyMethod(typeof(StartGate), nameof(StartGate.Prefix)), Also: StartGate.Bind),
        new("console command 'looterlimits'", "Meitou.Game.DevTools.DevConsoleHost.RegisterConsoleCommands()", LooterLimitsConsole.Target,
            Postfix: new HarmonyMethod(typeof(LooterLimitsConsole), nameof(LooterLimitsConsole.AfterRegister)), Also: LooterLimitsConsole.Missing),
    ];

    internal static string? Problem(Hook hook)
    {
        if (hook.Find() is null) return $"not in this game: {hook.Wanted}";
        return hook.Also?.Invoke() is { } missing ? $"not in this game: {missing}" : null;
    }
}

/// <summary>
/// The console command, so a script can read the counts and compare with and without the limits. The on/off here lasts until the settings change
/// or the game closes. Runs on the window thread: never touches the world.
/// </summary>
internal static class LooterLimitsConsole
{
    static Type? Host => typeof(DevConsole).Assembly.GetType("Meitou.Game.DevTools.DevConsoleHost");

    internal static MethodBase? Target() => Host is { } host ? AccessTools.Method(host, "RegisterConsoleCommands", Type.EmptyTypes) : null;

    internal static string? Missing() =>
        Host is { } host && AccessTools.Field(host, "DevConsole") is null ? "Meitou.Game.DevTools.DevConsoleHost.DevConsole (field)" : null;

    public static void AfterRegister(object __instance)
    {
        try
        {
            if (AccessTools.Field(__instance.GetType(), "DevConsole")?.GetValue(__instance) is not DevConsole console)
            {
                LooterLimitsMod.Context?.LogError("console command: no console");
                return;
            }
            console.Register(new ConsoleCommand("looterlimits", "looterlimits status | on | off | reset", "Looter Limits counts and test switch", Run));
        }
        catch (Exception e)
        {
            LooterLimitsMod.Context?.LogError($"console command: {e.GetType().Name}: {e.Message}");
        }
    }

    static void Run(IReadOnlyList<string> args, DevConsole console)
    {
        switch (args.Count > 0 ? args[0].ToLowerInvariant() : "status")
        {
            case "status": break;
            case "on": Options.Current = Options.Current with { Enabled = true }; break;
            case "off": Options.Current = Options.Current with { Enabled = false }; break;
            case "reset": LooterLimitsSystem.ResetPeaks = true; break;
            default: console.Error("looterlimits: status | on | off | reset"); return;
        }
        console.Print(LooterLimitsMod.Status());
    }
}
