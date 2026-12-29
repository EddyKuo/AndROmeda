// Live batch 49 (docs/4-status/43-testing/438-ro-server-acceptance.md 第 49 批), rathena commit 1c33058.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LiveBatch49Tests
{
    // status_calc_pc is status_calc_bl_ (status.hpp): status_calc_pc_ runs first and ends by starting SC_SPRITEMABLE /
    // SC_SOULATTACK of the learned skills (status.cpp:4985-4989), then status_calc_bl_ compares and sends the changed
    // values (status.cpp:6565-6690, ZC_ATTACK_RANGE at 6640). Live batch 48 mt / 49 sm: after a Summoner's "@allskill"
    // rAthena sent the two icons (937, 982) before ZC_COUPLESTATUS ... ZC_ATTACK_RANGE, ro_server after them.
    [Fact]
    public void ASummonersPassiveIconsComeBeforeTheChangedValues()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4218, baseLv: 99);
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        p.Skills[SummonerSkills.SU_SPRITEMABLE] = 1;
        p.Skills[SummonerSkills.SU_SOULATTACK] = 1;
        client.Clear();
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        var sent = client.Sent.ToList();
        var icons = sent.Select((x, i) => (x, i)).Where(t => t.x is ZcMsgStateChange3).Select(t => t.i).ToArray();
        var range = sent.FindIndex(x => x is ZcAttackRange);
        Assert.Equal(2, icons.Length);
        Assert.True(range > icons[1], $"ZC_ATTACK_RANGE at {range}, icons at {string.Join(",", icons)}");
        Assert.Single(sent.OfType<ZcAttackRange>());
        Assert.True(p.Sc.Has(SummonerSc.SpriteMable));
        Assert.Equal(p.Status.Rhw.Range, sent.OfType<ZcAttackRange>().Single().CurrentAttRange);
    }

    // unit_update_chase leaves a floor item out of "reached destination, start attacking" (unit.cpp:124, tbl->type !=
    // BL_ITEM), so a looter reaching its item is not stopped with USW_FIXPOS; it loots on the cell and mob_unlocktarget
    // shortens the walk (unit_stop_walking_soon, mob.cpp:1642-1644, no ZC_STOPMOVE). Live batch 49 lt: a Poring walking
    // 4 cells to a Red Potion sent ZC_STOPMOVE on ro_server, nothing on rAthena.
    [Fact]
    public void ALooterReachingItsItemIsNotStoppedInPlace()
    {
        var env = new SkillEnv();
        var d = env.Data;
        env.Map.Data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
            AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra,
            Spellbook = d.Spellbook, ItemGroups = d.ItemGroups, CreateArrow = d.CreateArrow,
        };
        env.AddPlayer(22, 23, out var watcher);
        var data = env.Data.Mobs.Get("PORING")!;
        var md = new Mob(130_000_491, data, null, data.Name, -1, 20, 20);
        Assert.Equal(0, env.Run(() => Spawner.Spawn(env.Map, md)));
        var item = new InventoryItem { NameId = 501, Amount = 1, Identify = true };
        var fi = env.Run(() => FloorItems.Add(env.Map, env.Map.Data!, item, 1, 24, 20, 0, 0, 0, 4, null, false, Dir.Center, BlType.Item));
        Assert.NotNull(fi);
        watcher.Clear();
        for (var i = 0; i < 60 && md.LootItems.Count == 0; i++)
        {
            env.Run(() => MobAi.SubHard(env.Map, md, env.Map.Now));
            env.Advance(100);
        }
        Assert.Single(md.LootItems);
        Assert.Contains(watcher.Sent, x => x is ZcNotifyMoveentry m && m.Aid == (uint)md.Id); // it walked there
        Assert.DoesNotContain(watcher.Sent, x => x is ZcStopmove s && s.Aid == (uint)md.Id);
    }

    /// <summary>
    /// unit_stop_walking_soon (unit.cpp:1636-1687): a looter whose item somebody else took walks on for 0.5 to 1.5 cells,
    /// and its watchers get the shorter walk, from the sixteenth of the cell where it is (unit_data::update_pos, 1536-1587).
    /// </summary>
    [Theory]
    [InlineData(1, 0.4, 22, 14, 23)]  // 24 + 16 * 0.4 = 30: still this cell, one to go
    [InlineData(1, 0.6, 23, 1, 24)]   // 33: over the edge, two to go
    [InlineData(-1, 0.4, 18, 1, 17)]  // 24 - 6.4 = 17
    [InlineData(-1, 0.6, 17, 14, 16)] // 14
    public void ALooterWhoseItemIsGoneTellsWhereItStops(int dir, double part, int fromX, int sub, int toX)
    {
        var env = new SkillEnv();
        env.AddPlayer(20, 23, out var watcher);
        var md = env.AddMob("PORING", 20, 20);
        Assert.True(env.Run(() => env.Map.WalkTo(md, 20 + 8 * dir, 20)));
        env.Advance((long)((2 + part) * md.Speed)); // on the third step
        Assert.Equal(20 + 2 * dir, md.X);
        watcher.Clear();
        env.Run(() => { md.SetState(MobSkillState.Loot); MobAi.UnlockTarget(env.Map, md, env.Map.Now); });
        var walk = Assert.Single(watcher.Sent.OfType<ZcNotifyMoveentry>(), m => m.Aid == (uint)md.Id);
        Assert.Equal(new Pos2((ushort)fromX, 20, (ushort)toX, 20, (byte)sub, 8), walk.MoveData);
        env.Advance(2 * md.Speed);
        Assert.Equal((toX, 20), (md.X, md.Y)); // where the client draws it
        Assert.False(md.IsWalking);
    }

    /// <summary>On its last cell there is nothing to shorten: it arrives, and nothing is sent.</summary>
    [Fact]
    public void ALooterOnItsLastCellJustArrives()
    {
        var env = new SkillEnv();
        env.AddPlayer(20, 23, out var watcher);
        var md = env.AddMob("PORING", 20, 20);
        Assert.True(env.Run(() => env.Map.WalkTo(md, 22, 20)));
        env.Advance(md.Speed + md.Speed / 4);
        watcher.Clear();
        env.Run(() => { md.SetState(MobSkillState.Loot); MobAi.UnlockTarget(env.Map, md, env.Map.Now); });
        env.Advance(md.Speed);
        Assert.Equal((22, 20), (md.X, md.Y));
        Assert.DoesNotContain(watcher.Sent, x => x is ZcNotifyMoveentry or ZcStopmove);
    }
}
