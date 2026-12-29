// The last Unit operations (GameApi/Units.Misc.cs): stylist and look, broken items, exact item counts and deletes,
// the inventory list, setoption, resetlvl, unit identity, mercenary faith, reputation, battle flags and bonus_script.
// Expected values come from rathena src/map/pc.cpp, script.cpp and clif.cpp (commit 1c33058).
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class LookRepairMiscApiTests
{
    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }
    private static void ClearSent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) c.Sent.Clear(); }

    private sealed class Vars : ICharVariables
    {
        public readonly Dictionary<(int, string), long> Values = [];
        public bool IsLoaded(int charId) => true;
        public long GetNum(int charId, string name) { lock (Values) return Values.GetValueOrDefault((charId, name)); }
        public bool SetNum(int charId, string name, long value) { lock (Values) Values[(charId, name)] = value; return true; }
    }

    [Fact]
    public void StylistAndLook()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Look1");
        var ctx = TestWorld.Npc(p);
        ClearSent(p);
        Assert.True(w.Api.Unit.OpenStylist(ctx).Ok);
        Assert.Contains(Sent(p).OfType<ZcUiOpen>(), u => u.UiType == 1); // OUT_UI_STYLIST
        // pc_changelook caps the hair style to the battle config limits
        Assert.True(w.Api.Unit.SetLook(ctx, 1, 5).Ok); // LOOK_HAIR
        Assert.Equal(5, w.Api.Unit.GetLook(ctx, 1).Value);
        w.Api.Unit.SetLook(ctx, 1, 9999);
        Assert.Equal(w.World.Data.Battle.Get("max_hair_style", 23), w.Api.Unit.GetLook(ctx, 1).Value);
        Assert.Equal(-1, w.Api.Unit.GetLook(ctx, 9).Value); // LOOK_SHOES: -1
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.SetLook(ctx, 99, 1).Code);
    }

    [Fact]
    public void ChangeBaseShowsAnotherClassToScriptsOnly()
    {
        // BUILDIN_FUNC(changebase) (script.cpp:12978-13007): the view class, not the job
        using var w = new TestWorld();
        var p = w.AddPlayer("Base1");
        ClearSent(p);
        Assert.True(w.Api.Unit.ChangeBase(TestWorld.Npc(p), 7).Ok); // JOB_KNIGHT
        Assert.Equal((0, 7), ((int)p.Character.Class, p.ViewClass));
        Assert.Contains(Sent(p).OfType<ZcSpriteChange2>(), x => x.Type == 0 && x.Val == 7);
        Assert.Equal(ResultCode.NotPermitted, w.Api.Unit.ChangeBase(new CallContext(Caller.Gm(1, 0), p.CharId), 4).Code);
    }

    [Fact]
    public void BrokenItemsAreFoundAndRepaired()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Broken1");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(1201, 1)).Ok); // Knife
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(2301, 1)).Ok); // Cotton Shirt
        Assert.Equal(0, w.Api.Unit.BrokenItem(ctx, 1).Value);
        foreach (var it in p.Inventory) it.Attribute = 1;
        Assert.Equal(1201, w.Api.Unit.BrokenItem(ctx, 1).Value);
        Assert.Equal(2301, w.Api.Unit.BrokenItem(ctx, 2).Value);
        Assert.Equal(0, w.Api.Unit.BrokenItem(ctx, 3).Value);
        ClearSent(p);
        Assert.True(w.Api.Unit.Repair(ctx, 2).Ok);
        Assert.Equal(0, p.Inventory.Single(i => i.NameId == 2301).Attribute);
        Assert.Contains(Sent(p).OfType<ZcAckReqmakingitem>(), a => a.ItemId == 2301);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.Repair(ctx, 2).Code);
        Assert.Equal(1, w.Api.Unit.RepairAll(ctx).Value);
        Assert.All(p.Inventory, i => Assert.Equal(0, i.Attribute));
        Assert.Equal(0, w.Api.Unit.RepairAll(ctx).Value);
    }

    [Fact]
    public void ExactCountDeleteAndInventoryList()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Exact1");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(1201, 1)).Ok);
        Assert.True(w.Api.Unit.GiveItem(ctx, new ItemGrant(1201, 1, new ItemDetails(1, 4, 0, 0, 0, 0, 0))).Ok); // +4
        var plain = new ItemDetails(1, 0, 0, 0, 0, 0, 0);
        var plus4 = new ItemDetails(1, 4, 0, 0, 0, 0, 0);
        Assert.Equal(1, w.Api.Unit.CountItemExact(ctx, 1201, plain).Value);
        Assert.Equal(1, w.Api.Unit.CountItemExact(ctx, 1201, plus4).Value);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.CountItemExact(ctx, 999999, plain).Code);
        Assert.Equal(ResultCode.NotEnoughItems, w.Api.Unit.DeleteItemExact(ctx, 1201, 2, plus4).Code);
        Assert.True(w.Api.Unit.DeleteItemExact(ctx, 1201, 1, plus4).Ok);
        Assert.Equal(0, w.Api.Unit.CountItemExact(ctx, 1201, plus4).Value);
        Assert.Equal(1, w.Api.Unit.CountItemExact(ctx, 1201, plain).Value);
        var rows = w.Api.Unit.InventoryList(ctx).Value!;
        var knife = Assert.Single(rows, r => r.ItemId == 1201);
        Assert.Equal(1, knife.Amount);
        Assert.Equal(4, knife.Cards.Count);
        Assert.Equal(5, knife.Options.Count);
        Assert.True(knife.Identify);
    }

    [Fact]
    public void SetOptionResetLevelIdentifyAndFaith()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Misc1");
        var ctx = TestWorld.Npc(p);
        // setoption 0x10 adds the falcon; setoption 0 without a flag removes OPTION_FALCON|OPTION_RIDING
        w.Api.Unit.SetOption(ctx, 0x10, null);
        Assert.Equal(0x10, p.Character.Option & 0x10);
        w.Api.Unit.SetOption(ctx, 0, null);
        Assert.Equal(0, p.Character.Option & 0x30);
        // OPTION_WEDDING without wedding_modifydisplay is not shown
        if (w.World.Data.Battle.Get("wedding_modifydisplay", 0) == 0)
        {
            w.Api.Unit.SetOption(ctx, 0x1000, 1);
            Assert.Equal(0, p.Character.Option & 0x1000);
        }
        // resetlvl 4: job level 1, no job exp
        p.Character.JobLevel = 10;
        p.Character.JobExp = 50;
        Assert.True(w.Api.Unit.ResetLevel(ctx, 4).Ok);
        Assert.Equal(1, p.Character.JobLevel);
        Assert.Equal(0, p.Character.JobExp);
        // getunittype / rid2name of a player: BL_PC and the character name
        var id = w.Api.Unit.Identify(ctx, p.Id);
        Assert.Equal(0x1, id.Value!.Type);
        Assert.Equal("Misc1", id.Value.Name);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.Identify(ctx, 987654321).Code);
        // mercenary_set_faith caps at 0; an unknown guild is refused
        Assert.True(w.Api.Unit.AddMercenaryFaith(ctx, 1, 25).Ok);
        Assert.Equal(25, w.Api.Unit.MercenaryFaith(ctx, 1).Value);
        w.Api.Unit.AddMercenaryFaith(ctx, 1, -100);
        Assert.Equal(0, w.Api.Unit.MercenaryFaith(ctx, 1).Value);
        Assert.Equal(ResultCode.InvalidArgument, w.Api.Unit.AddMercenaryFaith(ctx, 3, 1).Code);
        Assert.Equal(0, w.Api.Unit.MercenaryFaith(ctx, 3).Value);
    }

    [Fact]
    public void ReputationIsCappedAndShown()
    {
        using var w = new TestWorld();
        w.World.CharVariables = new Vars();
        var p = w.AddPlayer("Rep1");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.ReputationPoints(ctx, 999).Code);
        ClearSent(p);
        Assert.Equal(100, w.Api.Unit.AddReputationPoints(ctx, 1, 100).Value); // Orc Village: -3000..3000
        Assert.Contains(Sent(p).OfType<ZcReputeInfo>(), r => r.Reputes.Count == 1 && r.Reputes[0].Type == 1 && r.Reputes[0].Points == 100);
        Assert.Equal(3000, w.Api.Unit.AddReputationPoints(ctx, 1, 10000).Value);
        Assert.Equal(3000, w.Api.Unit.ReputationPoints(ctx, 1).Value);
    }

    [Fact]
    public void StatusUpAndShowScript()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Stat1");
        var ctx = TestWorld.Npc(p);
        var str = p.Character.Str;
        // statusup2 STR,+3: no points spent
        var points = p.Character.StatusPoint;
        Assert.Equal(str + 3, w.Api.Unit.StatusUp(ctx, 13, 3, false).Value);
        Assert.Equal(points, p.Character.StatusPoint);
        // statusup2 down below 1 is capped at 1
        Assert.Equal(1, w.Api.Unit.StatusUp(ctx, 13, -999, false).Value);
        // needed_status_point(SP_STR, 1) at 1: the raise cost of 1
        Assert.Equal(2, w.Api.Unit.NeededStatusPoints(ctx, 13, 1).Value);
        Assert.Equal(0, w.Api.Unit.NeededStatusPoints(ctx, 999, 1).Value);
        // statusup spends points
        p.Character.StatusPoint = 10;
        Assert.Equal(2, w.Api.Unit.StatusUp(ctx, 13, 1, true).Value);
        Assert.Equal(8, p.Character.StatusPoint);
        // trait stats of a non-4th job: max 0, so traitstatusup2 stays 0 and needed_trait_point is 0
        Assert.Equal(0, w.Api.Unit.StatusUp(ctx, 219, 5, false).Value);
        Assert.Equal(0, w.Api.Unit.NeededStatusPoints(ctx, 219, 1).Value);
        // showscript over the player to itself, and SELF on an unknown unit
        ClearSent(p);
        Assert.True(w.Api.Unit.ShowScript(ctx, p.Id, new TextBytes("hello"u8.ToArray()), 24).Ok);
        Assert.Contains(Sent(p).OfType<ZcShowscript>(), s => s.Gid == (uint)p.Id && s.Message.SequenceEqual("hello"u8.ToArray()));
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.ShowScript(ctx, 987654321, new TextBytes([]), 2).Code);
    }

    /// <summary>recalculatestat: status_calc_pc of the player whose values have changed.</summary>
    [Fact]
    public void RecalculateStatusCountsWhatHasChanged()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Recalc");
        var ctx = TestWorld.Npc(p);
        Assert.True(w.Api.Unit.RecalculateStatus(ctx).Ok);
        var str = p.Status.Str;
        p.Character.Str += 5;
        Assert.Equal(str, p.Status.Str);
        Assert.True(w.Api.Unit.RecalculateStatus(ctx).Ok);
        Assert.Equal(str + 5, p.Status.Str);
        Assert.Equal(ResultCode.NoSubject, w.Api.Unit.RecalculateStatus(ctx with { Subject = 0 }).Code);
    }

    [Fact]
    public async Task BonusScriptRemovalAndPersistence()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Bonus2");
        var ctx = TestWorld.Npc(p);
        var map = p.Map!;
        w.Api.Unit.AddBonusScript(ctx, "{ bonus bStr,1; }", 60000, BonusScripts.BsfRemOnDead, 0, -1);
        w.Api.Unit.AddBonusScript(ctx, "{ bonus bAgi,1; }", 60000, BonusScripts.BsfRemOnLogout, 0, -1);
        w.Api.Unit.AddBonusScript(ctx, "{ bonus bVit,1; }", 60000, BonusScripts.BsfPermanent, 2, -1);
        Assert.Equal(3, BonusScripts.Entries(p).Count);
        // damage: none has BSF_REM_ON_DAMAGED; death removes the first
        Assert.Equal(0, await map.Actor.Ask(() => BonusScripts.Clear(map, p, w.World.Data, BonusScripts.BsfRemOnDamaged)));
        Assert.Equal(1, await map.Actor.Ask(() => BonusScripts.Clear(map, p, w.World.Data, BonusScripts.BsfRemOnDead)));
        // a quit's save drops BSF_REM_ON_LOGOUT and keeps the permanent one with its time left
        var rows = await map.Actor.Ask(() => BonusScripts.Capture(p, map.Now, w.World.Data, quit: true));
        var row = Assert.Single(rows);
        Assert.Equal(("{ bonus bVit,1; }", BonusScripts.BsfPermanent, 2), (row.Script, row.Flag, row.Type));
        Assert.InRange(row.Tick, 1, 60000);
        // loading: the rows start again (timeless or empty rows are skipped); clear with the permanent flag removes all
        var q = w.AddPlayer("Bonus3");
        BonusScripts.SetPending(q, [row, row with { Tick = 0 }, row with { Script = "" }]);
        Assert.Equal(1, await q.Map!.Actor.Ask(() => BonusScripts.ApplyLoaded(q.Map, q, w.World.Data)));
        Assert.Equal(0, w.Api.Unit.ClearBonusScripts(TestWorld.Npc(q), false).Value);
        Assert.Equal(1, w.Api.Unit.ClearBonusScripts(TestWorld.Npc(q), true).Value);
        // status_change_clear_buffs with SCCB_DEBUFFS removes the type 2 entries (the permanent one too)
        w.Api.Unit.AddBonusScript(ctx, "{ bonus bInt,1; }", 60000, 0, 2, -1);
        Assert.Equal(2, await map.Actor.Ask(() => BonusScripts.ClearBuffs(map, p, w.World.Data, BonusScripts.SccbDebuffs)));
    }
}

/// <summary>
/// Tests that change the GameData every TestWorld shares (Shared.Data): base_exp_rate with a mob_reload changes the exp of
/// every monster, so ScriptReadsApiTests.TemplateReadsTheMobDbById, which reads Poring's exp twice, once saw 300 against
/// 150 when they ran at the same time (batch 36, R4-1). The collection runs alone, after the parallel ones.
/// </summary>
[Collection(SharedDataWriters.Name)]
public sealed class SharedDataWriterApiTests
{
    [Fact]
    public async Task BattleFlagAndBonusScript()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Bonus1");
        var ctx = TestWorld.Npc(p);
        Assert.Equal(ResultCode.NotFound, w.Api.Unit.SetBattleFlag(ctx, "no_such_setting_here", "1").Code);
        var keep = w.World.Data.Battle.Get("base_exp_rate", 100);
        // writes the shared battle config (the same value, but a write): this test runs with the other writers
        Assert.True(w.Api.Unit.SetBattleFlag(ctx, "base_exp_rate", keep.ToString(System.Globalization.CultureInfo.InvariantCulture)).Ok);
        // bonus_script: added once; BSF_FORCE_REPLACE only extends the running one
        Assert.True(w.Api.Unit.AddBonusScript(ctx, "{ bonus bNoGemStone; }", 60000, 1544, 0, -1).Value);
        Assert.False(w.Api.Unit.AddBonusScript(ctx, "{ bonus bNoGemStone; }", 120000, 1544, 0, -1).Value);
        Assert.Single(BonusScripts.Entries(p));
        Assert.True(w.Api.Unit.AddBonusScript(ctx, "{ bonus bStr,1; }", 60000, 0, 1, -1).Value);
        Assert.Equal(1, await p.Map!.Actor.Ask(() => BonusScripts.Clear(p.Map, p, w.World.Data, 0))); // not the permanent one
        Assert.Single(BonusScripts.Entries(p));
    }

    [Fact]
    public void SetBattleFlagReloadsMonsterExp()
    {
        using var w = new TestWorld();
        var p = w.AddPlayer("Rate1");
        var ctx = TestWorld.Npc(p);
        var poring = w.World.Data.Mobs.Get(1002)!;
        var before = poring.BaseExp;
        var rate = w.World.Data.Battle.Get("base_exp_rate", 100);
        try
        {
            w.Api.Unit.SetBattleFlag(ctx, "base_exp_rate", (rate * 2).ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(before, poring.BaseExp); // no reload asked
            w.Api.Unit.SetBattleFlag(ctx, "base_exp_rate", (rate * 2).ToString(System.Globalization.CultureInfo.InvariantCulture), true);
            Assert.Equal(before * 2, poring.BaseExp);
        }
        finally
        {
            w.Api.Unit.SetBattleFlag(ctx, "base_exp_rate", rate.ToString(System.Globalization.CultureInfo.InvariantCulture), true);
        }
        Assert.Equal(before, poring.BaseExp);
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SharedDataWriters
{
    public const string Name = "Shared GameData writers";
}
