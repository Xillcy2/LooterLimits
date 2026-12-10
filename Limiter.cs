using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;

namespace LooterLimits;

/// <summary>
/// Decides which bodies an NPC may go for. The game's looting code runs serially on the tick thread; its finders are patched here:
/// <c>CarrySystem.LootTarget</c> (goal 177, looting) gets a shorter body list, <c>CarrySystem.FindWeapon</c> (goal 42, an unarmed NPC arming itself
/// from a body) has a refused body taken away. Player characters neither obey nor count against the limits.
/// </summary>
internal static class Limiter
{
    /// <summary>The reach of both finders in the game, in world units.</summary>
    const float Reach = 100;

    /// <summary>What one world's finders have seen this tick.</summary>
    internal sealed class State
    {
        internal long Tick = -1;
        internal readonly Dictionary<int, int> OnBody = [];
        /// <summary>Each NPC looter's body (looting now, or a pick the game has not started yet), by looter slot.</summary>
        internal readonly Dictionary<int, int> ByLooter = [];
        /// <summary>Where each looter's body lies, by looter slot.</summary>
        internal readonly Dictionary<int, Vector2> Targets = [];
        internal readonly List<Vector2> Bodies = [];
        internal readonly List<int> Allowed = [];
        internal readonly List<int> None = [];
    }

    internal static readonly ConditionalWeakTable<World, State> s_states = new();
    static Func<CarrySystem, World, CharacterCold, CharacterCold, LootStart>? s_flags;
    static Func<CharacterCold, bool>? s_weaponEquipped, s_sectionFree;
    static int s_failed;

    /// <summary>Times a body was refused to a looter since the game started.</summary>
    internal static long KeptOff;

    internal static MethodBase? LootTarget() => AccessTools.Method(typeof(CarrySystem), "LootTarget");

    internal static MethodBase? FindWeapon() => AccessTools.Method(typeof(CarrySystem), "FindWeapon");

    /// <summary>Finds the private helpers; returns the first missing one, or null.</summary>
    internal static string? Bind()
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var t = typeof(CarrySystem);
        try
        {
            if (t.GetMethod("LootStartFlags", any) is not { } flags) return "CarrySystem.LootStartFlags";
            if (t.GetMethod("WeaponEquipped", any) is not { } equipped) return "CarrySystem.WeaponEquipped";
            if (t.GetMethod("WeaponSectionFree", any) is not { } free) return "CarrySystem.WeaponSectionFree";
            s_flags = flags.CreateDelegate<Func<CarrySystem, World, CharacterCold, CharacterCold, LootStart>>();
            s_weaponEquipped = equipped.CreateDelegate<Func<CharacterCold, bool>>();
            s_sectionFree = free.CreateDelegate<Func<CharacterCold, bool>>();
            return null;
        }
        catch (Exception e)
        {
            return $"CarrySystem helpers ({e.GetType().Name})";
        }
    }

    /// <summary>Before the looting finder: only the bodies in reach that this NPC may go for.</summary>
    public static void BeforeLootTarget(CarrySystem __instance, World world, CharacterTable table, int slot, CharacterCold cold, ref List<int> bodies)
    {
        var o = Options.Current;
        if (!o.Enabled) return;
        try
        {
            var state = s_states.GetOrCreateValue(world);
            var next = table.Next;
            var at = Flat(next[slot].Position);
            Refresh(world, table, state, __instance);
            var allowed = state.None;
            foreach (int body in bodies)
            {
                if (body == slot || Vector2.DistanceSquared(at, Flat(next[body].Position)) > Reach * Reach) continue;
                if (ReferenceEquals(allowed, state.None))
                {
                    allowed = state.Allowed;
                    allowed.Clear();
                }
                if (May(__instance, world, table, state, slot, cold, body, o)) allowed.Add(body);
            }
            bodies = allowed;
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>After the looting finder: the chosen body counts at once, for the NPCs asked later in this tick.</summary>
    public static void AfterLootTarget(World world, CharacterTable table, int slot, int __result)
    {
        if (__result >= 0 && Options.Current.Enabled && !StartGate.On) Note(world, table, slot, __result);
    }

    /// <summary>After the weapon finder: an unarmed NPC also loots, so the same limits apply. A weapon on the ground is left alone.</summary>
    public static void AfterFindWeapon(CarrySystem __instance, World world, CharacterTable table, CharacterCold cold, object[] __args,
        ref ValueTuple<int, int> __result)
    {
        var o = Options.Current;
        if (!o.Enabled || __result.Item2 < 0) return;
        try
        {
            var state = s_states.GetOrCreateValue(world);
            Refresh(world, table, state, __instance);
            int slot = __args.Length > 3 && __args[3] is int s ? s : -1;   // FindWeapon(world, data, table, slot, cold, ...) on every game
            if (May(__instance, world, table, state, slot, cold, __result.Item2, o)) { if (!StartGate.On) Note(world, table, slot, __result.Item2); }
            else __result = (-1, -1);
        }
        catch (Exception e)
        {
            Failed(e);
        }
    }

    /// <summary>The NPC looters now, as (looter slot, body slot). Also used for the status line.</summary>
    internal static void Looters(CharacterTable table, List<(int Looter, int Body)> into)
    {
        into.Clear();
        var next = table.Next;
        for (int i = 0; i < table.HighWater; i++)
        {
            if (!next[i].Alive || next[i].Task != (byte)CharacterTask.Loot || table.Cold(i) is not { IsPlayer: false, Foraging: false } c) continue;
            if (!c.CarryTarget.IsNone && table.TryResolveNext(c.CarryTarget, out int body)) into.Add((i, body));
        }
    }

    internal static Vector2 Flat(Vector3 p) => new(p.X, p.Z);

    internal static bool May(CarrySystem carry, World world, CharacterTable table, State state, int asker, CharacterCold looter, int body, Options o)
    {
        var victim = table.Cold(body);
        if (victim is null) return false;
        var at = Flat(table.Next[body].Position);
        float r2 = o.SpotUnits * o.SpotUnits;
        int inSpot = 0, bodies = 0;
        // The asker's own earlier pick does not count against it (on the 0.22.2 nightlies a member looks again while its pick waits).
        foreach (var (who, t) in state.Targets) if (who != asker && Vector2.DistanceSquared(at, t) <= r2) inSpot++;
        foreach (var b in state.Bodies) if (Vector2.DistanceSquared(at, b) <= r2) bodies++;
        state.OnBody.TryGetValue(body, out int onBody);
        if (state.ByLooter.TryGetValue(asker, out int own) && own == body) onBody--;
        if (Rules.MayJoin(onBody, inSpot, bodies, o) && WouldTake(carry, world, looter, victim)) return true;
        Interlocked.Increment(ref KeptOff);
        return false;
    }

    internal static void Note(World world, CharacterTable table, int looter, int body)
    {
        if (!s_states.TryGetValue(world, out var state) || state.Tick != world.Tick) return;
        Count(state, table, looter < 0 ? -1 - state.ByLooter.Count : looter, body);
    }

    /// <summary>Counts <paramref name="looter"/> on <paramref name="body"/>, moving it off the body it counted on before.</summary>
    static void Count(State state, CharacterTable table, int looter, int body)
    {
        if (state.ByLooter.TryGetValue(looter, out int old))
        {
            if (old == body) return;
            if (state.OnBody.TryGetValue(old, out int n)) state.OnBody[old] = n - 1;
        }
        state.ByLooter[looter] = body;
        state.OnBody[body] = state.OnBody.GetValueOrDefault(body) + 1;
        state.Targets[looter] = Flat(table.Next[body].Position);
    }

    internal static void Refresh(World world, CharacterTable table, State state, CarrySystem carry)
    {
        if (state.Tick == world.Tick) return;
        state.Tick = world.Tick;
        state.OnBody.Clear();
        state.ByLooter.Clear();
        state.Targets.Clear();
        state.Bodies.Clear();
        var next = table.Next;
        for (int i = 0; i < table.HighWater; i++)
        {
            if (!next[i].Alive || table.Cold(i) is not { } c) continue;
            if (next[i].Task == (byte)CharacterTask.Loot && c is { IsPlayer: false, Foraging: false } && !c.CarryTarget.IsNone
                && table.TryResolveNext(c.CarryTarget, out int body))
                Count(state, table, i, body);
            if (CarrySystem.CanBeLooted(c) && c.CarriedBy.IsNone && HasLoot(c)) state.Bodies.Add(Flat(next[i].Position));
        }
    }

    /// <summary>Anything on the body any looter could carry off.</summary>
    internal static bool HasLoot(CharacterCold body)
    {
        if (body.Inventory is not { } inv) return false;
        return inv.Items.Any(x => Movable(x) && (x.Type == FcsRecordType.Weapon || WornOrCarried(x))) || inv.All().Any(x => Movable(x) && x.Type == FcsRecordType.Item);
    }

    /// <summary>The game's take, asked in advance: would this looter come away with anything? (CarrySystem.NpcLoot and NpcTake.)</summary>
    static bool WouldTake(CarrySystem carry, World world, CharacterCold looter, CharacterCold victim)
    {
        if (victim.Inventory is not { } inv) return false;
        var flags = s_flags!(carry, world, looter, victim);
        bool animal = (flags & LootStart.Animal) != 0;
        // Guards only confiscate stolen goods and look once; the limits still apply to them.
        if ((flags & LootStart.Police) != 0 && !animal) return true;
        bool foodOnly = (flags & LootStart.FoodOnly) != 0, notPlayerSide = (flags & LootStart.NotPlayerSide) != 0;
        if (!foodOnly && !notPlayerSide && !animal && (flags & LootStart.WantsWeapon) != 0)
            return inv.Items.Any(x => x.Type == FcsRecordType.Weapon && x.Section is "hip" or "back" && Movable(x));
        if (!s_weaponEquipped!(looter) && s_sectionFree!(looter) && inv.Items.Any(x => x.Type == FcsRecordType.Weapon && Movable(x))) return true;
        if (inv.All().Any(x => x.Type == FcsRecordType.Item && x.ItemFunction is FeedSystem.FoodFunction or FeedSystem.RawFoodFunction && Movable(x))) return true;
        if (!notPlayerSide || foodOnly) return false;
        return inv.Items.Any(x => Movable(x) && WornOrCarried(x)) || inv.All().Any(x => x.Type == FcsRecordType.Item && Movable(x));
    }

    static bool WornOrCarried(ItemInstance x) => x.Type == FcsRecordType.Item || x.Type == FcsRecordType.Armour && x.Uniform.Length == 0;

    static bool Movable(ItemInstance x) => !x.LockedOn && InventoryCommands.IsMovableSection(x.Section);

    internal static void Failed(Exception e)
    {
        if (Interlocked.Exchange(ref s_failed, 1) == 0) LooterLimitsMod.Context?.LogError($"looter check failed, looting left as it is: {e.GetType().Name}: {e.Message}");
    }
}
