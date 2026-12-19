// Code review round 5 (docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §2.4).
// R5-1: a player's status timer ran on the actor of the map the status started on, also after the player had warped
// to another map: the old map's actor ended the status (touching the player from outside its own actor) and sent the
// icon to the old map's area, so the player never got it. The timer now goes on to the player's current map.
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class CodeReview5Tests
{
    private sealed record Env(GameWorld World, ManualClock Clock, MapInstance A, MapInstance B, Player P)
    {
        public FakeClient C => (FakeClient)P.Client;
    }

    private static Env New()
    {
        var d = TestData.Data();
        var rows = Enumerable.Repeat(new string('.', 40), 40).ToArray();
        var grid = TestData.Grid(rows);
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = grid, ["other"] = new("other", grid.Width, grid.Height, grid.Gat) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, StatusChanges = SkillData_.StatusChanges,
        };
        var clock = new ManualClock(10_000);
        var world = new GameWorld(data, clock) { RunActors = false, SpawnMobs = false };
        var a = world.Map("test")!;
        var b = world.Map("other")!;
        a.Actor.Pump();
        b.Actor.Pump();
        var row = new CharacterRow
        {
            CharId = 5_100_001, AccountId = 5_200_001, Name = "Walker", LastMap = "test", LastX = 10, LastY = 10,
            SaveMap = "test", SaveX = 20, SaveY = 20, BaseLevel = 80, Hp = 100, MaxHp = 100,
        };
        var p = new Player(new FakeClient(), row.AccountId, 0, row);
        p.Status = data.Status.Calc(p);
        Assert.True(world.TryAddOnline(p));
        a.Actor.Post(() => a.Add(p));
        a.Actor.Pump();
        return new Env(world, clock, a, b, p);
    }

    private static async Task WarpToB(Env e)
    {
        var warp = e.World.WarpAsync(e.P, "other", 5, 5);
        e.A.Actor.Pump();
        Assert.True(await warp);
        e.B.Actor.Post(() => e.B.Add(e.P)); // the LoadEnd's map_addblock
        e.B.Actor.Pump();
    }

    private static int BlessingIcon(Env e) => e.World.Data.StatusChanges.Get(Sc.Blessing)!.Icon;

    [Fact]
    public async Task AStatusStartedBeforeAWarpEndsOnTheNewMapAndThePlayerSeesItEnd()
    {
        var e = New();
        e.A.Actor.Post(() => StatusChange.Start(e.A, e.P, e.P, Sc.Blessing, 10000, 1, 1_000, ScStart.NoAvoid));
        e.A.Actor.Pump();
        Assert.True(e.P.Sc.Has(Sc.Blessing));
        await WarpToB(e);
        e.C.Clear();

        e.Clock.Advance(2_000);
        e.A.Actor.Pump(); // the timer is due on the old map's actor: it goes on to the player's map
        Assert.True(e.P.Sc.Has(Sc.Blessing));
        e.B.Actor.Pump();
        Assert.False(e.P.Sc.Has(Sc.Blessing));
        // before R5-1 the icon went to the area of the old map, where the player no longer is
        Assert.Contains(e.C.Of<ZcMsgStateChange>(), s => s.Index == BlessingIcon(e) && s.State == 0 && s.Aid == (uint)e.P.Id);
    }
}
