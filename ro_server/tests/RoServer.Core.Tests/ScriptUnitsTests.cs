// Units/ScriptUnits.cs: what the unit script commands do on a map. Expected values follow rathena
// src/map/script.cpp, clif.cpp and map.cpp (commit 1c33058).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Tests.Mobs;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class ScriptUnitsTests
{
    private static Npc AddNpc(MobEnv env, int x, int y)
    {
        var nd = new Npc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "test", X = x, Y = y, Name = "Guide"u8.ToArray(), ExName = "Guide", Class = 111,
        }, env.NewId());
        env.Run(() => env.Map.Add(nd));
        return nd;
    }

    [Fact]
    public void SetcellChangesWalkabilityBothWays()
    {
        var cells = TestData.Grid("....", "....", "....");
        Assert.True(cells.Walkable(1, 1));
        ScriptUnits.SetCell(cells, 2, 2, 1, 1, MapCells.CellWalkable, false); // corners swapped
        Assert.False(cells.Walkable(1, 1));
        Assert.False(cells.Walkable(2, 2));
        Assert.True(cells.Walkable(3, 1));
        Assert.True(cells.Shootable(1, 1)); // only the walkable bit changed
        ScriptUnits.SetCell(cells, 1, 1, 1, 1, MapCells.CellWalkable, true);
        Assert.True(cells.Walkable(1, 1));
        Assert.False(cells.Walkable(2, 2));
        ScriptUnits.SetCell(cells, 0, 0, 0, 0, MapCells.CellNoChat, true);
        Assert.True(cells.HasCell(0, 0, MapCells.CellNoChat));
        Assert.False(cells.HasCell(1, 0, MapCells.CellNoChat));
    }

    [Fact]
    public void PcBlockMoveAndImmune()
    {
        var env = new MobEnv();
        var p = env.AddPlayer(10, 10, out _);
        var md = env.AddMob("PORING", 11, 10);
        Assert.True(env.Run(() => Combat.CanMove(p, env.Map.Now)));
        Assert.True(env.Run(() => Combat.IsEnemy(md, p)));
        ScriptUnits.SetBlock(p, ScriptUnits.PcBlockMove | ScriptUnits.PcBlockImmune, true);
        Assert.Equal(0x21, ScriptUnits.BlockOf(p));
        Assert.False(env.Run(() => Combat.CanMove(p, env.Map.Now)));
        Assert.False(env.Run(() => Combat.IsEnemy(md, p)));
        ScriptUnits.SetBlock(p, ScriptUnits.PcBlockAll, false);
        Assert.Equal(0, ScriptUnits.BlockOf(p));
        Assert.True(env.Run(() => Combat.CanMove(p, env.Map.Now)));
    }

    [Fact]
    public async Task ProgressBarFinishesOrIsCancelled()
    {
        var env = new MobEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var now = env.Map.Now;
        var done = ScriptUnits.StartProgress(p, 77, 0xff, 3, now);
        Assert.Equal((0xffu, 3u), client.Of<ZcProgress>().Select(z => (z.Color, z.Time)).Single());
        Assert.True(ScriptUnits.HasProgress(p));
        ScriptUnits.ProgressDone(p, now + 3000); // time is up
        Assert.True(await done);
        Assert.False(ScriptUnits.HasProgress(p));
        Assert.False(ScriptUnits.AbortProgress(p)); // nothing to cancel any more

        var cancelled = ScriptUnits.StartProgress(p, 77, 0, 5, now);
        Assert.True(ScriptUnits.AbortProgress(p)); // the player walked
        Assert.Single(client.Of<ZcProgressCancel>());
        ScriptUnits.ProgressDone(p, now + 1000); // the client answers early: closing
        Assert.False(await cancelled);
    }

    [Fact]
    public void ABlowEndsTheBarAndPoisonDoesNot() // pc_damage returns without a src before it (pc.cpp:9689-9698)
    {
        var env = new MobEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var md = env.AddMob("PORING", 11, 10);
        _ = ScriptUnits.StartProgress(p, 77, 0, 5, env.Map.Now);
        env.Run(() => Combat.StatusDamage(env.Map, null, p, 1, 0));
        Assert.Empty(client.Of<ZcProgressCancel>());
        env.Run(() => Combat.StatusDamage(env.Map, md, p, 1, 0));
        Assert.Single(client.Of<ZcProgressCancel>());
    }

    [Fact]
    public void NpcProgressBlocksThePlayerUntilTheEnd()
    {
        var env = new MobEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var nd = AddNpc(env, 12, 10);
        env.Run(() => ScriptUnits.StartNpcProgress(env.Map, nd, p, 0x00ff00, 2));
        Assert.Equal(ScriptUnits.PcBlockMove | ScriptUnits.PcBlockAttack | ScriptUnits.PcBlockSkill, ScriptUnits.BlockOf(p));
        Assert.Equal(((uint)nd.Id, 2u), client.Of<ZcProgressActor>().Select(z => (z.Gid, z.Time)).Single());
        Assert.Equal(env.Map.Now + 2000, nd.ProgressTimeout);
        ScriptUnits.EndNpcProgress(nd, p);
        Assert.Equal(0, ScriptUnits.BlockOf(p));
        Assert.Equal(0, nd.ProgressTimeout);
    }

    [Fact]
    public void SetunitdataOnAnNpcChangesClassAndLook()
    {
        var env = new MobEnv();
        env.AddPlayer(10, 10, out var client);
        var nd = AddNpc(env, 12, 10);
        client.Clear();
        Assert.True(env.Run(() => ScriptUnits.SetNpc(env.Map, nd, env.Data, ScriptUnits.UnpcClass, 4_001)));
        Assert.Equal(4_001, nd.Class);
        Assert.True(env.Run(() => ScriptUnits.SetNpc(env.Map, nd, env.Data, ScriptUnits.UnpcHairStyle, 7)));
        Assert.True(env.Run(() => ScriptUnits.SetNpc(env.Map, nd, env.Data, ScriptUnits.UnpcGroupId, 3)));
        var data = env.Run(() => ScriptUnits.NpcData(nd, env.Data)).ToDictionary(f => f.Index, f => f.Value);
        Assert.Equal(4_001, data[ScriptUnits.UnpcClass]);
        Assert.Equal(7, data[ScriptUnits.UnpcHairStyle]);
        Assert.Equal(3, data[ScriptUnits.UnpcGroupId]);
        Assert.Equal(1, data[ScriptUnits.UnpcHp]); // status_calc_npc first time: hp 1
        Assert.Contains(client.Sent, s => s is ZcSpriteChange2 { Type: 1, Val: 7 });
        Assert.False(env.Run(() => ScriptUnits.SetNpc(env.Map, nd, env.Data, 999, 1))); // unknown identifier
    }

    [Fact]
    public void SetunitdataOnAMonster()
    {
        var env = new MobEnv();
        var md = env.AddMob("PORING", 20, 20);
        Assert.True(env.Run(() => ScriptUnits.SetMob(env.Map, md, ScriptUnits.UmobHp, 10)));
        Assert.Equal(10, md.Hp);
        Assert.True(env.Run(() => ScriptUnits.SetMob(env.Map, md, ScriptUnits.UmobHp, 30)));
        Assert.Equal(30, md.Hp); // healed back up
        Assert.True(env.Run(() => ScriptUnits.SetMob(env.Map, md, ScriptUnits.UmobMode, (int)(MobMode.CanMove | MobMode.Aggressive))));
        Assert.Equal(MobMode.CanMove | MobMode.Aggressive, md.Mode);
        Assert.True(env.Run(() => ScriptUnits.SetMob(env.Map, md, ScriptUnits.UmobDmgImmune, 1)));
        var p = env.AddPlayer(21, 20, out _);
        Assert.False(env.Run(() => Combat.IsEnemy(p, md)));
        var data = env.Run(() => ScriptUnits.MobData(md)).ToDictionary(f => f.Index, f => f.Value);
        Assert.Equal((30, 1, md.Data.Id), (data[ScriptUnits.UmobHp], data[ScriptUnits.UmobDmgImmune], data[ScriptUnits.UmobClass]));
    }

    [Fact]
    public void MakeitemRulesByItemType()
    {
        var knife = TestData.Items.Get(1201)!;
        var potion = TestData.Items.Get(501)!;
        Assert.True(ScriptUnits.MakeItem(knife, false, null).Identify); // makeitem with a positive id: identified
        Assert.False(ScriptUnits.MakeItem(knife, true, null).Identify); // negative id: itemdb_isidentified
        Assert.True(ScriptUnits.MakeItem(potion, true, null).Identify);
        var w = ScriptUnits.MakeItem(knife, false, new ItemDetails(0, 25, 1, 4001, 0, 0, 0));
        Assert.Equal((false, (byte)20, (byte)1, 4001), (w.Identify, w.Refine, w.Attribute, w.Cards[0])); // MAX_REFINE
        var etc = ScriptUnits.MakeItem(potion, false, new ItemDetails(0, 5, 1, 0, 0, 0, 0));
        Assert.Equal((true, (byte)0, (byte)0), (etc.Identify, etc.Refine, etc.Attribute));
    }

    [Fact]
    public void RentalCountOnlyCountsItemsWithAnExpiry()
    {
        var env = new MobEnv();
        var p = env.AddPlayer(10, 10, out _);
        p.Inventory.Add(new InventoryItem { NameId = 501, Amount = 4 });
        p.Inventory.Add(new InventoryItem { NameId = 501, Amount = 2, ExpireTime = DateTime.UtcNow.AddHours(1) });
        p.Inventory.Add(new InventoryItem { NameId = 502, Amount = 1, ExpireTime = DateTime.UtcNow.AddHours(1) });
        Assert.Equal(2, ScriptUnits.CountRental(p, 501));
        Assert.Equal(0, ScriptUnits.CountRental(p, 503));
    }

    [Fact]
    public void PushpcMovesThePlayerAndBackwardsTurnsAround()
    {
        var env = new MobEnv();
        var p = env.AddPlayer(20, 20, out _);
        env.Run(() => ScriptUnits.Push(env.Map, p, 0, 3)); // DIR_NORTH
        Assert.Equal((20, 23), (p.X, p.Y));
        env.Run(() => ScriptUnits.Push(env.Map, p, 0, -2)); // backwards: south
        Assert.Equal((20, 21), (p.X, p.Y));
        env.Run(() => ScriptUnits.Push(env.Map, p, 8, 0)); // zero distance
        Assert.Equal((20, 21), (p.X, p.Y));
    }

    [Fact]
    public void GetexpAppliesTheQuestRate()
    {
        var env = new MobEnv();
        var p = env.AddPlayer(20, 20, out _);
        env.Run(() => ScriptUnits.GainExp(env.Map, p, env.Data, 5, 3));
        Assert.Equal(5, p.Character.BaseExp);
        Assert.Equal(3, p.Character.JobExp);
    }
}
