using System.Reflection;
using HarmonyLib;
using Meitou.Modding;
using LooterLimits;

// Offline checks of Looter Limits against the game it was built for (see LooterLimitsCheck.csproj). Exit code = the number of failures.
string gameDir = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "GameDir")?.Value ?? "";
Console.WriteLine($"game: {gameDir}");

// The game DLLs this check references are copied beside it; anything they need in turn (Silk.NET, Bepu...) comes from the game folder.
AppDomain.CurrentDomain.AssemblyResolve += (_, e) => FromGame(gameDir, e.Name);

int failures = 0;
string mode = args.FirstOrDefault() ?? "all";

if (mode is "all" or "hooks") CheckHooks();
if (mode is "all" or "settings") CheckSettings();
if (mode is "all" or "rules") CheckRules();

Console.WriteLine(failures == 0 ? "ALL PASS" : $"{failures} FAILED");
return failures;

void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
    if (!ok) failures++;
}

void CheckHooks()
{
    var harmony = new Harmony("looterlimits.check");
    foreach (var hook in Hooks.All)
    {
        // The start limit exists only where the game starts loots through LootGoals (0.22.2 nightlies); elsewhere its absence is right.
        bool chooserLooting = typeof(Meitou.Simulation.Carrying.CarrySystem).Assembly.GetType("Meitou.Simulation.Carrying.LootGoals") is not null;
        if (hook.Find == StartGate.Target && !chooserLooting)
        {
            Check(hook.Find() is null, $"{hook.Name}: not needed in this game (no LootGoals)");
            continue;
        }
        string? problem = Hooks.Problem(hook);
        Check(problem is null, $"{hook.Name}: {problem ?? Describe(hook.Find()!)}");
        if (problem is not null) continue;

        try
        {
            harmony.Patch(hook.Find()!, hook.Prefix, hook.Postfix);
            Check(true, $"{hook.Name}: patch applied");
        }
        catch (Exception e)
        {
            Check(false, $"{hook.Name}: patch refused: {e.GetBaseException().Message}");
        }
    }

    harmony.UnpatchAll("looterlimits.check");
}

void CheckSettings()
{
    // The game builds the group with an internal constructor (ModSettingsGroup(modId, name, target)); it throws on a setting it refuses.
    try
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object?[] arguments = ["LooterLimits", "Looter Limits", new LooterLimitsSettings()];
        var group = (ModSettingsGroup)Activator.CreateInstance(typeof(ModSettingsGroup), flags, null, arguments, null)!;
        var shown = group.Settings.Select(s => $"{s.Label} [{s.Kind}]");
        Check(true, $"settings: {group.Settings.Count} accepted: {string.Join(" | ", shown)}");
    }
    catch (Exception e)
    {
        Check(false, $"settings refused: {e.GetBaseException().Message}");
    }
}

void CheckRules()
{
    var o = new Options();
    Check(Rules.SpotLimit(1, 7) == 3 && Rules.SpotLimit(2, 7) == 4 && Rules.SpotLimit(3, 7) == 5 && Rules.SpotLimit(4, 7) == 6, "rules: 2 plus one per body");
    Check(Rules.SpotLimit(5, 7) == 7 && Rules.SpotLimit(30, 7) == 7, "rules: stops at the most per spot");
    Check(Rules.SpotLimit(0, 7) == 3, "rules: a body with nothing counted still allows the base");
    Check(Rules.SpotLimit(9, 2) == 2, "rules: a low slider wins");
    Check(Rules.MayJoin(2, 2, 1, o) && !Rules.MayJoin(3, 2, 5, o), "rules: third on a body yes, fourth no");
    Check(!Rules.MayJoin(0, 3, 1, o) && Rules.MayJoin(0, 3, 2, o), "rules: spot limit follows the bodies");
    Check(!Rules.MayJoin(0, 7, 9, o), "rules: a full spot refuses a free body");
    Check(new LooterLimitsSettings { MaxPerSpot = 99, MaxPerBody = 0, SpotMetres = 1 }.ToOptions() is { MaxPerSpot: 20, MaxPerBody: 1, SpotMetres: 10 }, "rules: settings are kept in range");
}

static string Describe(MethodBase method)
{
    var parameters = method.GetParameters().Select(p => $"{p.ParameterType.Name} {p.Name}");
    return $"found {method.DeclaringType?.FullName}.{method.Name}({string.Join(", ", parameters)})";
}

static Assembly? FromGame(string gameDir, string name)
{
    string file = Path.Combine(gameDir, new AssemblyName(name).Name + ".dll");
    return File.Exists(file) ? Assembly.LoadFrom(file) : null;
}
