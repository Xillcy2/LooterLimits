using System.Reflection;
using HarmonyLib;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;

namespace LooterLimits;

/// <summary>
/// Meitou 0.22.2 nightlies on: looting and arming from a body are goals of the AI's chooser. Every member that weighs looting keeps a pick of the
/// nearest body (CarrySystem.LootTarget in LootGoals' look), and only some of them ever start; the loot starts in the private static
/// LootGoals.StartLoot(World, int slot, TaskType goal, CharacterId body), once per real start. There the limits decide: over them the start
/// answers false, which the game takes as "not now" (the goal weighs nothing for a few think periods). The finders still keep refused bodies out
/// of the picks, but no longer count a pick as a looter. Older games have no LootGoals: this part is not there and the finders count as before.
/// </summary>
internal static class StartGate
{
    /// <summary>Whether the start limit is patched in (this game starts loots through LootGoals).</summary>
    internal static volatile bool On;

    static MethodInfo? s_systemOf;

    internal static MethodBase? Target()
    {
        var t = typeof(CarrySystem).Assembly.GetType("Meitou.Simulation.Carrying.LootGoals");
        if (t is null) return null;
        foreach (var m in AccessTools.GetDeclaredMethods(t))
        {
            var ps = m.GetParameters();
            if (m.Name == "StartLoot" && ps.Length == 4 && ps[0].ParameterType == typeof(World) && ps[1].ParameterType == typeof(int)
                && ps[1].Name == "slot" && ps[3].ParameterType == typeof(CharacterId) && ps[3].Name == "body" && m.ReturnType == typeof(bool))
                return m;
        }
        return null;
    }

    /// <summary>The world's carry system finder; null when missing.</summary>
    internal static string? Bind()
    {
        s_systemOf = AccessTools.Method(typeof(World), "SystemOf")?.MakeGenericMethod(typeof(CarrySystem));
        if (s_systemOf is null) return "World.SystemOf<CarrySystem>";
        On = true;
        return null;
    }

    public static bool Prefix(World world, int slot, CharacterId body, ref bool __result)
    {
        var o = Options.Current;
        if (!o.Enabled) return true;
        try
        {
            var table = world.Characters;
            if (table.Cold(slot) is not { IsPlayer: false } looter || !table.TryResolveNext(body, out int b)) return true;
            if (s_systemOf!.Invoke(world, null) is not CarrySystem carry) return true;
            var state = Limiter.s_states.GetOrCreateValue(world);
            Limiter.Refresh(world, table, state, carry);
            if (Limiter.May(carry, world, table, state, slot, looter, b, o))
            {
                Limiter.Note(world, table, slot, b);
                return true;
            }
            __result = false;
            return false;
        }
        catch (Exception e)
        {
            Limiter.Failed(e);
            return true;
        }
    }
}
