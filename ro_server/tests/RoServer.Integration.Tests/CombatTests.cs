// Monsters on a field map and a normal attack over real sockets (Battle/Combat.cs, World/Spawner.cs).
using System.Buffers.Binary;
using RoServer.Core.Battle;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class CombatTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    [Fact]
    public async Task PlayerOnAFieldSeesMonstersAndCanHitOne()
    {
        // dynamic_mobs: the map has its monsters while a player is on it (map_spawnmobs at the first player's
        // clif_parse_LoadEndAck, clif.cpp:10804-10805), so a first client stays there; then stand next to one of them, away
        // from the warps (Spot).
        var first = await f.NewAccountWithCharAsync("prt_fild08", 200, 200);
        await using var keep = new TestClient(f);
        await keep.EnterMapAsync(first);
        var map = f.Server.World.Map("prt_fild08")!;
        var (mobId, x, y) = await map.Actor.Ask(() => map.Units.OfType<Mob>()
            .Where(m => !m.IsDead && !NearNpcCell(map, m.X, m.Y, 12))
            .Select(m => (m.Id, Spot: Spot(map, m)))
            .Where(t => t.Spot is not null)
            .Select(t => (t.Id, t.Spot!.Value.X, t.Spot.Value.Y))
            .First());
        var user = await f.NewAccountWithCharAsync("prt_fild08", x, y);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        // Monsters in sight arrive with objecttype 5: ZC_NOTIFY_STANDENTRY when standing, ZC_NOTIFY_MOVEENTRY when
        // walking (Mob.AppearPacket; clif_getareachar_unit, clif.cpp:5061-5065). Counting only STANDENTRY failed whenever every
        // monster in sight happened to be on a random walk as the player came in (local batch 34: made all of them
        // walk, 5 out of 5 entries had no STANDENTRY).
        var seen = c.Map!.Received.Concat(await c.Map.DrainAsync(0.5)).Select(p => Id(p) switch
        {
            ZcNotifyStandentry.PacketId => (int?)ZcNotifyStandentry.Decode(p).Objecttype,
            ZcNotifyMoveentry.PacketId => ZcNotifyMoveentry.Decode(p).Objecttype,
            _ => null,
        }).Where(t => t == 5).ToList();
        Assert.NotEmpty(seen);

        // Attack the monster; when no swing comes (it wandered off: ZC_ATTACK_FAILURE_FOR_DISTANCE, or out of the line of
        // fire, which unit_attack_timer_sub drops without an answer), stand next to it again and try again.
        var live = f.Server.World.OnlineByAccount((int)c.Aid)!;
        for (var attempt = 0; attempt < 10; attempt++)
        {
            await c.Map.SendAsync(new CzRequestAct2 { TargetGid = (uint)mobId, Action = 7 });
            var until = DateTime.UtcNow.AddSeconds(2);
            while (DateTime.UtcNow < until)
            {
                var p = await c.Map.NextAsync(until - DateTime.UtcNow);
                if (p is null) break;
                if (Id(p) == ZcNotifyAct.PacketId && ZcNotifyAct.Decode(p) is { } act && act.SrcId == (int)c.Aid && act.TargetId == mobId)
                    return; // ZC_NOTIFY_ACT for our swing
                if (Id(p) == ZcAttackFailureForDistance.PacketId) break;
            }
            await c.Map.SendAsync(new CzCancelLockon()); // stop the continuous attack before walking
            var spot = await map.Actor.Ask(() => map.Find(mobId) is Mob m && !m.IsDead ? Spot(map, m) : null);
            Assert.NotNull(spot); // nobody else fights on this map: the monster is still there
            await c.Map.SendAsync(new CzRequestMove2 { Dest = new Pos((ushort)spot.Value.X, (ushort)spot.Value.Y, 0) });
            // until the player stands there (the next attempt copes when the walk was cut short or the monster moved on)
            await TestWait.TryUntil(async () => await map.Actor.Ask(() => (live.X, live.Y) == spot.Value && !live.IsWalking),
                TimeSpan.FromMilliseconds(3000));
        }
        Assert.Fail("no ZC_NOTIFY_ACT for the attack");
    }

    /// <summary>
    /// A cell next to the monster that the player can swing from: walkable; no NPC trigger area (a warp there takes the
    /// player off the map at LoadEnd, npc_touch_area: prt_fild08's warp to moc_fild01 spans 221..245,15..17); nobody standing
    /// on it (a walk that ends on an occupied cell goes on to a free one, official_cell_stack_limit, unit.cpp:765-779);
    /// and a straight line to the monster (OFFICIAL_WALKPATH: unit_attack_timer_sub drops an attack without one and sends
    /// nothing, unit.cpp:3207-3214). Without the last two checks the test failed about 1 run in 3 (flaky, 2026-12-18).
    /// </summary>
    private static (int X, int Y)? Spot(MapInstance map, Unit m)
    {
        foreach (var (dx, dy) in Neighbours)
        {
            int sx = m.X + dx, sy = m.Y + dy;
            if (map.Cells.Walkable(sx, sy) && !map.IsNpcCell(sx, sy) && map.CountOnCell(sx, sy, standingOnly: false) == 0
                && Combat.PathSearchLong(map.Cells, sx, sy, m.X, m.Y))
                return (sx, sy);
        }
        return null;
    }

    private static readonly (int, int)[] Neighbours = [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1)];

    /// <summary>Some NPC trigger area (a warp) within <paramref name="r"/> cells: the walks next to the monster stay clear of it.</summary>
    private static bool NearNpcCell(MapInstance map, int x, int y, int r)
    {
        for (var dy = -r; dy <= r; dy++)
            for (var dx = -r; dx <= r; dx++)
                if (map.IsNpcCell(x + dx, y + dy)) return true;
        return false;
    }
}
