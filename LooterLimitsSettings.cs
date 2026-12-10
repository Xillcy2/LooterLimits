using Meitou.Modding;

namespace LooterLimits;

/// <summary>
/// The settings group on Esc > Settings > Mods. The player's values live in meitou.user.json, so a Workshop update keeps them.
/// </summary>
public sealed class LooterLimitsSettings
{
    /// <summary>The whole mod on or off.</summary>
    [Setting("Limit looters", Hint = "Off: NPCs loot as they do without this mod.")]
    public bool Enabled { get; set; } = true;

    /// <summary>The most NPC looters around one spot, however many bodies lie there.</summary>
    [Setting("Most looters in one spot", Min = 1, Max = 20, Hint = "The real limit is 2 plus one for each body with something to take, up to this number.")]
    public int MaxPerSpot { get; set; } = Rules.DefaultMaxPerSpot;

    /// <summary>The most NPC looters working one body.</summary>
    [Setting("Most looters on one body", Min = 1, Max = 10, Hint = "How many NPCs can go for the same body at once.")]
    public int MaxPerBody { get; set; } = Rules.DefaultMaxPerBody;

    /// <summary>The radius of a spot, in metres.</summary>
    [Setting("Spot size in metres", Min = 10, Max = 100, Hint = "Looters and bodies this close to a body count as the same spot.")]
    public int SpotMetres { get; set; } = Rules.DefaultSpotMetres;

    /// <summary>The settings as the mod reads them.</summary>
    internal Options ToOptions() => new()
    {
        Enabled = Enabled,
        MaxPerSpot = Math.Clamp(MaxPerSpot, 1, 20),
        MaxPerBody = Math.Clamp(MaxPerBody, 1, 10),
        SpotMetres = Math.Clamp(SpotMetres, 10, 100),
    };
}

/// <summary>
/// The settings as the mod reads them: one immutable object, replaced whole when a setting changes.
/// </summary>
internal sealed record Options
{
    /// <summary>The settings now.</summary>
    internal static volatile Options Current = new();

    public bool Enabled { get; init; } = true;
    public int MaxPerSpot { get; init; } = Rules.DefaultMaxPerSpot;
    public int MaxPerBody { get; init; } = Rules.DefaultMaxPerBody;
    public int SpotMetres { get; init; } = Rules.DefaultSpotMetres;

    /// <summary>The spot radius in world units (10 units are a metre).</summary>
    internal float SpotUnits => SpotMetres * Rules.UnitsPerMetre;

    /// <summary>One line for the log.</summary>
    internal string Describe() => Enabled ? $"on, {MaxPerSpot} per spot, {MaxPerBody} per body, spot {SpotMetres} m" : "off";
}

/// <summary>
/// The limits themselves, with no game types, so the check program can test them directly.
/// </summary>
internal static class Rules
{
    internal const int DefaultMaxPerSpot = 7, DefaultMaxPerBody = 3, DefaultSpotMetres = 30, BaseLooters = 2;
    internal const float UnitsPerMetre = 10;

    /// <summary>How many looters a spot with this many bodies may hold.</summary>
    internal static int SpotLimit(int bodies, int maxPerSpot) => Math.Min(maxPerSpot, BaseLooters + Math.Max(bodies, 1));

    /// <summary>Whether one more looter may go for a body.</summary>
    internal static bool MayJoin(int onThisBody, int inThisSpot, int bodiesInSpot, Options o) =>
        onThisBody < o.MaxPerBody && inThisSpot < SpotLimit(bodiesInSpot, o.MaxPerSpot);
}
