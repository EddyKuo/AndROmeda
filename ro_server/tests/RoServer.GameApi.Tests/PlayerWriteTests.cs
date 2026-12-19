// A1/A2 for the M2 Player writes and the Monster and World groups: every result
// code, the state after success, and failures that change nothing. Events
// Player.Died / KilledMonster / BaseLevelUp come from the same calls.
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class PlayerWriteTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    /// <summary>A player with full HP/SP from the status calculation (TestWorld leaves HP at 0).</summary>
    private Player Live(string name, string map = "prontera", int x = 156, int y = 191)
    {
        var p = _w.AddPlayer(name, map, x, y);
        var m = _w.World.Map(map)!;
        OnMap.Run(m, () =>
        {
            StatusNotify.Recalc(p, _w.World.Data);
            p.Character.Hp = p.Character.MaxHp;
            p.Character.Sp = p.Character.MaxSp;
            return 0;
        });
        return p;
    }

    private PlayerDetail Detail(Player p) => _w.Api.Player.GetDetail(TestWorld.Npc(p), p.CharId).Value!;

    [Fact]
    public void HealHealsHurtsAndKills()
    {
        var p = Live("Heal1");
        var ctx = TestWorld.Npc(p);
        var max = Detail(p).Info.MaxHp;
        Assert.True(max > 10);
        Assert.Equal(0, _w.Api.Player.Heal(ctx, 100, 100).Value); // already full
        Assert.Equal(0, _w.Api.Player.Heal(ctx, -10, -3).Value);  // hurts, heals nothing
        Assert.Equal(max - 10, Detail(p).Info.Hp);
        Assert.Equal(Detail(p).Info.MaxSp - 3, Detail(p).Info.Sp);
        Assert.Equal(13, _w.Api.Player.Heal(ctx, 1000, 1000).Value); // capped at the maximum
        Assert.Equal(max, Detail(p).Info.Hp);

        var died = new List<PlayerDied>();
        using var sub = _w.Api.Events.Subscribe<PlayerDied>(died.Add);
        Assert.Equal(ResultCode.Ok, _w.Api.Player.Heal(ctx, -max - 5, 0).Code);
        var d = Detail(p);
        Assert.True(d.Dead);
        Assert.Equal(0, d.Info.Hp);
        Assert.Equal(p.CharId, Assert.Single(died).CharId);
        Assert.Equal(0, _w.Api.Player.Heal(ctx, 100, 100).Value); // status_heal does not revive
        Assert.Equal(0, Detail(p).Info.Hp);
        Assert.Equal(ResultCode.NoSubject, _w.Api.Player.Heal(ctx with { Subject = 0 }, 1, 1).Code);
    }

    /// <summary>atcommand.cpp:1397-1412: @heal with a negative HP also shows the hit (clif_damage DMG_ENDURE, then
    /// clif_damage's unit_setdir for src == dst, clif.cpp:5307-5308); Heal (the script heal) does not.</summary>
    [Fact]
    public void HealAsCommandShowsTheHitOnTheCaller()
    {
        var p = Live("Heal2");
        var ctx = TestWorld.Npc(p);
        var client = (FakeClient)p.Client;
        var max = Detail(p).Info.MaxHp;
        lock (client.Sent) client.Sent.Clear();
        Assert.Equal(ResultCode.Ok, _w.Api.Player.Heal(ctx, -5, 0).Code);
        lock (client.Sent) Assert.DoesNotContain(client.Sent, s => s is RoServer.Protocol.ZcNotifyAct);
        Assert.Equal(ResultCode.Ok, _w.Api.Player.HealAsCommand(ctx, -7, 0).Code);
        Assert.Equal(max - 12, Detail(p).Info.Hp);
        lock (client.Sent)
        {
            var act = Assert.IsType<RoServer.Protocol.ZcNotifyAct>(Assert.Single(client.Sent, s => s is RoServer.Protocol.ZcNotifyAct));
            Assert.Equal((p.Id, p.Id, 7, (byte)4), (act.SrcId, act.TargetId, act.Damage, act.Type)); // DMG_ENDURE
            var i = client.Sent.IndexOf(act);
            Assert.IsType<RoServer.Protocol.ZcChangeDirection>(client.Sent.Skip(i + 1).First(s => s is RoServer.Protocol.ZcChangeDirection));
        }
        Assert.Equal(ResultCode.NoSubject, _w.Api.Player.HealAsCommand(ctx with { Subject = 0 }, -1, 0).Code);
    }

    [Fact]
    public void KillAndRevive()
    {
        var p = Live("Kill1");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Player.Revive(ctx, 100, 100).Code); // not dead
        var died = new List<PlayerDied>();
        using var sub = _w.Api.Events.Subscribe<PlayerDied>(died.Add);
        Assert.Equal(ResultCode.Ok, _w.Api.Player.Kill(ctx).Code);
        Assert.Equal(new PlayerDied(p.CharId, "prontera", 156, 191, 0) { Seq = died[0].Seq }, Assert.Single(died));
        Assert.True(Detail(p).Dead);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Player.Kill(ctx).Code); // already dead
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Player.Revive(ctx, 101, 0).Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Player.Revive(ctx, 50, 0).Code);
        var d = Detail(p);
        Assert.False(d.Dead);
        Assert.Equal(d.Info.MaxHp / 2, d.Info.Hp);
        var sent = ((FakeClient)p.Client).Sent;
        lock (sent) Assert.Contains(sent, x => x is Protocol.ZcResurrection);
    }

    [Fact]
    public void BaseLevelFollowsAtcommandBaselevelup()
    {
        var p = Live("Lvl1");
        var ctx = TestWorld.Npc(p);
        var sp = _w.World.Data.StatPoints;
        var before = Detail(p);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Player.SetBaseLevel(ctx, 0).Code);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Player.SetBaseLevel(ctx, 1).Code); // unchanged
        Assert.Equal(10, _w.Api.Player.SetBaseLevel(ctx, 10).Value);
        var up = Detail(p);
        Assert.Equal(10, up.Info.BaseLevel);
        Assert.Equal(before.StatusPoint + (int)(sp.TablePoint(10) - sp.TablePoint(1)), up.StatusPoint);
        Assert.Equal(0, up.Info.BaseExp);
        Assert.True(up.Info.MaxHp > before.Info.MaxHp);
        Assert.Equal(up.Info.MaxHp, up.Info.Hp); // status_percent_heal(100, 100)
        // past the job maximum it clamps (novice: 99), then Unavailable at the maximum
        var max = Experience.MaxBaseLevel(p, _w.World.Data);
        Assert.Equal(max, _w.Api.Player.SetBaseLevel(ctx, 100_000).Value);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Player.SetBaseLevel(ctx, max + 1).Code);
        // lowering takes the points back; when they were spent, pc_resetstate first
        Assert.Equal(2, _w.Api.Player.SetBaseLevel(ctx, 2).Value);
        Assert.Equal(before.StatusPoint + (int)(sp.TablePoint(2) - sp.TablePoint(1)), Detail(p).StatusPoint);
    }

    [Fact]
    public void LoweringTheLevelWithSpentPointsResetsTheStats()
    {
        var p = Live("Lvl2");
        var ctx = TestWorld.Npc(p);
        Assert.True(_w.Api.Player.SetBaseLevel(ctx, 50).Ok);
        Assert.True(_w.Api.Player.AdjustAllStats(ctx, 20).Ok);
        Assert.Equal(21, Detail(p).Str);
        OnMap.Run(_w.World.Map("prontera")!, () => p.Character.StatusPoint = 0); // as if spent
        Assert.Equal(ResultCode.Ok, _w.Api.Player.SetBaseLevel(ctx, 40).Code);
        var d = Detail(p);
        // pc_resetstate gave all points of level 50 back and set the stats to 1, then 40..49's points went away
        Assert.Equal((1, 1), (d.Str, d.Luk));
        Assert.Equal((int)_w.World.Data.StatPoints.TablePoint(40), d.StatusPoint);
    }

    [Fact]
    public void JobLevelAndSkillPoints()
    {
        var p = Live("Job1");
        var ctx = TestWorld.Npc(p);
        var max = Experience.MaxJobLevel(p, _w.World.Data);
        Assert.Equal(max, _w.Api.Player.SetJobLevel(ctx, 999).Value);
        Assert.Equal(max - 1, Detail(p).SkillPoint);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Player.SetJobLevel(ctx, max).Code);
        p.Skills[1] = 9; // Basic Skill learned: lowering below the spent points resets skills first
        OnMap.Run(_w.World.Map("prontera")!, () => p.Character.SkillPoint = 0);
        Assert.Equal(1, _w.Api.Player.SetJobLevel(ctx, 1).Value);
        Assert.Equal(0, Detail(p).SkillPoint); // 9 refunded, then max-1 = 9 taken
        Assert.DoesNotContain(1, p.Skills.Keys); // novices lose Basic Skill too
    }

    [Fact]
    public void ZenyIsCappedAndCannotGoNegative()
    {
        var p = Live("Zeny1");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Player.AddZeny(ctx, 0).Code);
        Assert.Equal(500, _w.Api.Player.AddZeny(ctx, 500).Value);
        Assert.Equal(ResultCode.NotEnoughZeny, _w.Api.Player.AddZeny(ctx, -501).Code);
        Assert.Equal(500, Detail(p).Info.Zeny);
        Assert.Equal(200, _w.Api.Player.AddZeny(ctx, -300).Value);
        Assert.Equal(int.MaxValue, _w.Api.Player.AddZeny(ctx, int.MaxValue).Value); // MAX_ZENY
    }

    [Fact]
    public void AllStatsRaisesToTheJobMaximum()
    {
        var p = Live("Stat1");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(6, _w.Api.Player.AdjustAllStats(ctx, 5).Value);
        Assert.Equal((6, 6, 6), (Detail(p).Str, Detail(p).Dex, Detail(p).Luk));
        Assert.Equal(6, _w.Api.Player.AdjustAllStats(ctx, -100).Value); // down to 1
        Assert.Equal(1, Detail(p).Agi);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Player.AdjustAllStats(ctx, -1).Code);
        Assert.Equal(6, _w.Api.Player.AdjustAllStats(ctx, 0).Value); // no value: the maximum
        var max = StatPoints.MaxParameter(p, _w.World.Data, Core.World.Sp.Str);
        Assert.Equal(max, Detail(p).Vit);
        Assert.Equal(ResultCode.Unavailable, _w.Api.Player.AdjustAllStats(ctx, 1).Code);
        // PC_PERM_BYPASS_MAX_STAT (atcommand.cpp:3043-3049), here added with permission_add (local batch 25)
        Assert.True(_w.Api.Player.SetPermission(new CallContext(Caller.System), p.CharId, 26, true).Ok);
        Assert.Equal(6, _w.Api.Player.AdjustAllStats(ctx, 1).Value);
        Assert.Equal(max + 1, Detail(p).Vit);
    }

    [Fact]
    public void ResetItemsKeepsEquippedItems()
    {
        var p = Live("Reset1");
        var ctx = TestWorld.Npc(p);
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(1201, 1)).Ok);
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(501, 5)).Ok);
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(909, 3)).Ok);
        var map = _w.World.Map("prontera")!;
        var knife = p.Inventory.Single(i => i.NameId == 1201);
        OnMap.Run(map, () => Core.Items.InventoryOps.Equip(p, _w.World.Data, knife.Index, 2));
        Assert.Equal(2, _w.Api.Player.ResetItems(ctx).Value);
        Assert.Equal([1201], Detail(p).Items.Select(i => i.ItemId));
        Assert.Equal(0, _w.Api.Player.ResetItems(ctx).Value);
    }

    [Fact]
    public void ObserversCannotWrite()
    {
        var p = Live("Perm1");
        var observer = new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId);
        var before = Detail(p);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Player.Heal(observer, -5, 0).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Player.Kill(observer).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Player.SetBaseLevel(observer, 5).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Player.AddZeny(observer, 5).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Player.AdjustAllStats(observer, 5).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Player.ResetItems(observer).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Monster.Spawn(observer, new MonsterSpawn("prontera", 150, 150, "1002")).Code);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Monster.KillAll(observer, "prontera", true).Code);
        Assert.Equal(before, Detail(p) with { Items = before.Items });
        Assert.Equal(ResultCode.Ok, _w.Api.Player.GetDetail(observer, p.CharId).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Player.GetDetail(observer, 424242).Code);
    }
}

public sealed class MonsterApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();
    private const int Poring = 1002;

    [Fact]
    public void FindLooksUpAegisNameIdAndName()
    {
        var ctx = new CallContext(Caller.System);
        Assert.Equal(Poring, _w.Api.Monster.Find(ctx, "PORING").Value);
        Assert.Equal(Poring, _w.Api.Monster.Find(ctx, "1002").Value);
        Assert.Equal(Poring, _w.Api.Monster.Find(ctx, "poring").Value);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.Find(ctx, "No Such Monster").Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.Find(ctx, "0").Code);
    }

    /// <summary>mob_clone_spawn through the API: a clone named after the character, with a clone id; never found by id.</summary>
    [Fact]
    public void CloneSpawnsACopyOfTheCharacter()
    {
        var p = _w.AddPlayer("Clone1", "prontera", 156, 191);
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.Clone(ctx, new MonsterClone("nowhere", 1, 1, p.CharId)).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.Clone(ctx, new MonsterClone("prontera", 1, 1, 424242)).Code);
        var observer = new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Monster.Clone(observer, new MonsterClone("prontera", 150, 180, p.CharId)).Code);

        var id = _w.Api.Monster.Clone(ctx, new MonsterClone("prontera", 150, 180, p.CharId, "", p.CharId, 0, 1)).Value;
        var clone = Assert.Single(_w.Api.Monster.List(ctx, "prontera").Value!, m => m.UnitId == id);
        Assert.Equal(("Clone1", 150, 180), (clone.Name, clone.X, clone.Y));
        Assert.InRange(clone.MobId, 3999, 20019);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.Find(ctx, clone.MobId.ToString()).Code); // mobdb_checkid skips clones
        Assert.Equal(1, _w.Api.Monster.CountSlaves(ctx, p.CharId).Value); // the slave clone above (mob_countslave)
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.CountSlaves(ctx, 424242).Code);
        var near = _w.Api.Monster.Clone(ctx, new MonsterClone("prontera", -1, -1, p.CharId)).Value;
        var n = Assert.Single(_w.Api.Monster.List(ctx, "prontera").Value!, m => m.UnitId == near);
        Assert.InRange(Math.Abs(n.X - 156), 0, 1);
        Assert.InRange(Math.Abs(n.Y - 191), 0, 1);
    }

    [Fact]
    public void SpawnListAndKill()
    {
        var p = _w.AddPlayer("Mob1", "prontera", 156, 191);
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.Spawn(ctx, new MonsterSpawn("nowhere", 1, 1, "PORING")).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 1, 1, "NOT_A_MOB")).Code);
        Assert.Equal(ResultCode.InvalidArgument, _w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 1, 1, "PORING", 0)).Code);
        Assert.Equal(ResultCode.NoSubject, _w.Api.Monster.Spawn(ctx with { Subject = 0 }, new MonsterSpawn("prontera", -1, -1, "PORING")).Code);

        var at = _w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 150, 180, "PORING", 1, "Pori")).Value!;
        var near = _w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", -1, -1, "1002", 2)).Value!;
        var random = _w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 0, 0, "Poring", 1)).Value!;
        Assert.Equal((1, 2, 1), (at.Count, near.Count, random.Count));
        var list = _w.Api.Monster.List(ctx, "prontera").Value!;
        var pori = Assert.Single(list, m => m.UnitId == at[0]);
        Assert.Equal(("Pori", Poring, 150, 180, true), (pori.Name, pori.MobId, pori.X, pori.Y, pori.OneTime));
        foreach (var id in near)
        {
            var m = list.Single(m => m.UnitId == id);
            Assert.True(Math.Abs(m.X - 156) <= 1 && Math.Abs(m.Y - 191) <= 1, $"{m.X},{m.Y} is not next to the player");
            Assert.Equal("Poring", m.Name); // --ja-- gives the database name
        }
        Assert.Equal(4, _w.Api.World.GetMap(ctx, "prontera").Value!.Monsters);

        var kills = new List<PlayerKilledMonster>();
        using var sub = _w.Api.Events.Subscribe<PlayerKilledMonster>(kills.Add);
        Assert.Equal(4, _w.Api.Monster.KillAll(ctx, "prontera", drops: false).Value);
        Assert.Empty(_w.Api.Monster.List(ctx, "prontera").Value!); // one-time monsters do not respawn
        Assert.Empty(kills); // no player hit them
        Assert.Equal(0, _w.Api.Monster.KillAll(ctx, "prontera", drops: true).Value);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.KillAll(ctx, "nowhere", true).Code);
        Assert.Equal(ResultCode.NotFound, _w.Api.Monster.List(ctx, "nowhere").Code);
    }

    [Fact]
    public void KillingAHitMonsterRaisesKilledMonsterAndGivesExp()
    {
        var p = _w.AddPlayer("Mob2", "prontera", 156, 191);
        var ctx = TestWorld.Npc(p);
        var map = _w.World.Map("prontera")!;
        OnMap.Run(map, () => { StatusNotify.Recalc(p, _w.World.Data); p.Character.Hp = p.Character.MaxHp; return 0; });
        var id = _w.Api.Monster.Spawn(ctx, new MonsterSpawn("prontera", 150, 180, "PORING")).Value![0];
        var kills = new List<PlayerKilledMonster>();
        using var sub = _w.Api.Events.Subscribe<PlayerKilledMonster>(kills.Add);
        // a player hit puts them in the damage log; @killmonster (status_zap) then pays out
        OnMap.Run(map, () =>
        {
            var md = map.Units.OfType<Mob>().Single(m => m.Id == id);
            Core.Battle.Combat.StatusDamage(map, p, md, 1, 0);
            return 0;
        });
        Assert.Equal(1, _w.Api.Monster.KillAll(ctx, "prontera", drops: true).Value);
        var k = Assert.Single(kills);
        Assert.Equal((p.CharId, Poring, id, "prontera"), (k.CharId, k.MobId, k.MonsterUnitId, k.Map));
        Assert.True(_w.Api.Player.Get(ctx, p.CharId).Value!.BaseExp > 0);
    }

    [Fact]
    public void WorldInfoAndMaps()
    {
        var ctx = new CallContext(Caller.McpTool(McpLevel.Observe));
        var info = _w.Api.World.Info(ctx).Value!;
        Assert.Equal(ApiVersion.Current, info.ApiVersion);
        Assert.True(info.Items > 10_000 && info.Monsters > 1000);
        var m = _w.Api.World.GetMap(ctx, "izlude.gat").Value!;
        Assert.Equal("izlude", m.Name);
        Assert.False(m.Loaded); // a query does not load the map
        Assert.Equal(ResultCode.NotFound, _w.Api.World.GetMap(ctx, "nowhere").Code);
    }

    /// <summary>
    /// getmapusers "job3_arch02" from a script on job3_arch01 (the Arch Bishop's Valkyrie, npc/re/jobs/3-1/arch_bishop.txt):
    /// GetMap ran on the map actor of the other map and waited for it, which MapActor refuses (review I1, cross-actor
    /// wait) and the talk stopped. The players are now counted without waiting, as rathena reads map->users.
    /// </summary>
    [Fact]
    public void GetMapFromAnotherMapsActorCountsPlayersWithoutWaiting()
    {
        var here = _w.AddPlayer("MapAsk1", "prontera", 156, 191);
        _w.AddPlayer("MapAsk2", "izlude", 128, 114);
        var ctx = TestWorld.Npc(here);
        var m = OnMap.Run(_w.World.Map("prontera")!, () => _w.Api.World.GetMap(ctx, "izlude"));
        Assert.True(m.Ok);
        Assert.Equal((true, 1), (m.Value!.Loaded, m.Value.Players));
        Assert.Equal(1, OnMap.Run(_w.World.Map("prontera")!, () => _w.Api.World.GetMap(ctx, "prontera").Value!.Players)); // its own map
    }
}

public sealed class LevelUpEventTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    [Fact]
    public void GainingExpRaisesBaseAndJobLevelUp()
    {
        var p = _w.AddPlayer("Exp1");
        var map = _w.World.Map("prontera")!;
        var got = new List<GameEvent>();
        using var a = _w.Api.Events.Subscribe<PlayerBaseLevelUp>(got.Add);
        using var b = _w.Api.Events.Subscribe<PlayerJobLevelUp>(got.Add);
        OnMap.Run(map, () =>
        {
            StatusNotify.Recalc(p, _w.World.Data);
            p.Character.Hp = p.Character.MaxHp;
            Experience.Gain(p, _w.World.Data, Experience.NextBaseExp(p, _w.World.Data), Experience.NextJobExp(p, _w.World.Data));
            return 0;
        });
        Assert.Equal([typeof(PlayerBaseLevelUp), typeof(PlayerJobLevelUp)], got.Select(e => e.GetType()));
        Assert.Equal(2, ((PlayerBaseLevelUp)got[0]).BaseLevel);
        Assert.Equal(2, ((PlayerJobLevelUp)got[1]).JobLevel);
    }
}

/// <summary>A5 for the M2 values and events.</summary>
public sealed class M2SerializationTests
{
    private static T RoundTrip<T>(T value) =>
        System.Text.Json.JsonSerializer.Deserialize<T>(System.Text.Json.JsonSerializer.Serialize(value, JsonRoundTripTransport.Options), JsonRoundTripTransport.Options)!;
    private static string J<T>(T value) => System.Text.Json.JsonSerializer.Serialize(value, JsonRoundTripTransport.Options);

    [Fact]
    public void EventsAndValuesRoundTrip()
    {
        GameEvent[] all =
        [
            new PlayerDied(1, "prontera", 2, 3, 110000001) { Seq = 4 }, new PlayerKilledPlayer(1, 2),
            new PlayerKilledMonster(1, 1002, 110000005, "prt_fild08"), new PlayerBaseLevelUp(1, 10), new PlayerJobLevelUp(1, 5),
        ];
        foreach (var e in all) Assert.Equal(e, RoundTrip<GameEvent>(e));
        Assert.Contains("\"type\":\"Player.KilledMonster\"", J<GameEvent>(all[2]));
        var spawn = new MonsterSpawn("prontera", 1, 2, "PORING", 3, "x", 4);
        Assert.Equal(spawn, RoundTrip(spawn));
        var m = new MonsterInfo(1, 1002, "Poring", "prontera", 3, 4, 50, 55, 1, true);
        Assert.Equal(m, RoundTrip(m));
        Assert.Equal(new MapInfo("a", 1, 2, true, 3, 4), RoundTrip(new MapInfo("a", 1, 2, true, 3, 4)));
        Assert.Equal(new ServerInfo("0.4", 1, 2, 3, 4, 5), RoundTrip(new ServerInfo("0.4", 1, 2, 3, 4, 5)));
        var info = new PlayerInfo(1, 2, "n", 0, 1, 1, 3, 4, 5, 6, 7, 8, 9, new("a", 1, 2), new("b", 3, 4), 0);
        var detail = new PlayerDetail(info, 1, 2, 3, 4, 5, 6, 7, 8, 9, true, 10, 11, [new InventoryEntry(0, 501, 2, 0, 0)]);
        Assert.Equal(J(detail), J(RoundTrip(detail)));
    }
}

internal static class OnMap
{
    /// <summary>Runs a job on the map's actor and waits (outside the test method body for xUnit1031).</summary>
    public static T Run<T>(Core.World.MapInstance map, Func<T> job) => map.Actor.Ask(job).GetAwaiter().GetResult();
}
