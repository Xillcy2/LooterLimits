using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;

namespace LooterLimits;

/// <summary>
/// Counts the NPC looters for the status line. Changes nothing in the world and saves nothing.
/// </summary>
internal sealed class LooterLimitsSystem : ITickSystem
{
    /// <summary>What the window thread may read.</summary>
    internal sealed record Snapshot(long Tick, int Looters, int BusiestSpot, Vector2 SpotAt, int MostOnBody, int PeakSpot, Vector2 PeakAt, int PeakBody);

    const int EveryTicks = 15;

    internal static volatile LooterLimitsSystem? Current;
    internal static volatile bool ResetPeaks;
    internal volatile Snapshot Published = new(0, 0, 0, default, 0, 0, default, 0);

    readonly List<(int Looter, int Body)> _looters = [];
    readonly Dictionary<int, int> _onBody = [];
    int _peakSpot, _peakBody;
    Vector2 _peakAt;

    public LooterLimitsSystem() => Current = this;

    public void Inputs(World world, IReadOnlyList<SimCommand> commands) { }

    public void SlowWorld(World world)
    {
        if (world.Tick % EveryTicks != 0) return;
        if (ResetPeaks)
        {
            ResetPeaks = false;
            (_peakSpot, _peakBody, _peakAt) = (0, 0, default);
        }
        var table = world.Characters;
        Limiter.Looters(table, _looters);
        _onBody.Clear();
        float r2 = Options.Current.SpotUnits * Options.Current.SpotUnits;
        int busiest = 0, most = 0;
        Vector2 at = default;
        foreach (var (_, body) in _looters)
        {
            int n = _onBody[body] = _onBody.GetValueOrDefault(body) + 1;
            most = Math.Max(most, n);
            var here = Limiter.Flat(table.Next[body].Position);
            int near = 0;
            foreach (var (_, other) in _looters)
                if (Vector2.DistanceSquared(here, Limiter.Flat(table.Next[other].Position)) <= r2) near++;
            if (near > busiest) (busiest, at) = (near, here);
        }
        if (busiest > _peakSpot) (_peakSpot, _peakAt) = (busiest, at);
        _peakBody = Math.Max(_peakBody, most);
        Published = new Snapshot(world.Tick, _looters.Count, busiest, at, most, _peakSpot, _peakAt, _peakBody);
    }

    internal string Status()
    {
        var s = Published;
        return $"Looter Limits {Options.Current.Describe()}: looters now {s.Looters}, busiest spot {s.BusiestSpot} at {s.SpotAt.X:0} {s.SpotAt.Y:0}, most on one body {s.MostOnBody}; "
            + $"peak spot {s.PeakSpot} at {s.PeakAt.X:0} {s.PeakAt.Y:0}, peak body {s.PeakBody}; kept off {Interlocked.Read(ref Limiter.KeptOff)}";
    }
}
