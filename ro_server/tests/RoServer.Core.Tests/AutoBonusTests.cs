// Item autobonus (Status/AutoBonus.cs): added while an item script runs in status_calc_pc, triggered on attack / when hit /
// on skill use, kept for its duration by every status calculation, removed on unequip. The runner below stands in for the
// script layer: the Sword's script "calls" autobonus the way Game API Status.AddAutoBonus does, and the autobonus scripts
// add bBaseAtk (rathena pc.cpp:3378-3507, skill.cpp:1655-1669 and 1865-1916, status.cpp:3894-3896).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using Xunit;

namespace RoServer.Core.Tests;

public sealed class AutoBonusTests
{
    private const int Sword = 1124; // Orcish_Sword: an item with a Script, so status_calc_pc runs it
    private const int BfWeapon = 0x1, BfMagic = 0x2, BfShort = 0x10, BfLong = 0x40, BfSkill = 0x100, BfNormal = 0x200;

    /// <summary>The sword's script adds the autobonuses; "ATK n" scripts add bBaseAtk n; "OTHER" counts its runs.</summary>
    private sealed class Runner(Action<Player, uint> onKnife) : IItemScriptRunner
    {
        public int OtherRuns;
        public List<InventoryItem?> BonusEquip { get; } = [];

        public void Run(ItemScriptCall call)
        {
            if (call.Item.Id == Sword) { onKnife(call.Player, StatusCalcPort.BonusOf(call.Player).CurrentEquipPos); return; }
            if (call.Item.Name != "autobonus") return;
            if (call.Script == "OTHER") { OtherRuns++; return; }
            BonusEquip.Add(call.Equip);
            Assert.True(StatusCalcPort.ApplyModifier(call.Player, SpType.SP_BASE_ATK, [int.Parse(call.Script[4..])], null));
        }
    }

    private static (SkillEnv Env, Player P, InventoryItem Sword, Runner R) Setup(Action<Player, uint> onKnife)
    {
        var env = new SkillEnv();
        var r = new Runner(onKnife);
        env.Data.Status.Scripts = r;
        var p = env.AddPlayer(10, 10, out _);
        var sword = new InventoryItem { NameId = Sword, Amount = 1, Equip = (uint)EquipPos.HandR, Cards = new int[4] };
        p.Inventory.Add(sword);
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        return (env, p, sword, r);
    }

    [Fact]
    public void AutobonusIsAddedOnceWithTheItemsPositionAndDefaultFlags()
    {
        var (env, p, _, _) = Setup((pl, pos) => AutoBonus.Add(pl, AutoBonusKind.Attack, "ATK 100", 10000, 5000, BfWeapon, "OTHER", pos));
        env.Run(() => StatusNotify.Recalc(p, env.Data)); // the item script runs again: same position and script, not added twice
        var e = Assert.Single(AutoBonus.Entries(p, AutoBonusKind.Attack));
        Assert.Equal((uint)EquipPos.HandR, e.Pos);
        // pc_addautobonus: no range -> both; BF_WEAPON -> BF_NORMAL | BF_SKILL
        Assert.Equal(BfWeapon | BfShort | BfLong | BfNormal | BfSkill, e.AtkType);
        Assert.False(e.IsActive);
        Assert.Equal(0, p.Status.Eatk);
    }

    [Fact]
    public void AttackTriggersTheBonusForItsDuration()
    {
        var (env, p, sword, r) = Setup((pl, pos) => AutoBonus.Add(pl, AutoBonusKind.Attack, "ATK 100", 10000, 5000, BfWeapon, "OTHER", pos));
        env.Run(() => AutoBonus.OnAttack(env.Map, p, BfMagic | BfLong | BfSkill)); // a magic attack does not match BF_WEAPON
        Assert.Equal(0, p.Status.Eatk);
        env.Run(() => AutoBonus.OnAttack(env.Map, p, BfWeapon | BfShort | BfNormal));
        Assert.Equal(1, r.OtherRuns); // the other script runs once, on the trigger
        Assert.Equal(100, p.Status.Eatk); // the bonus script runs in the status calculation
        Assert.Same(sword, r.BonusEquip[^1]); // current_equip_item_index is the item at the position
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Equal(100, p.Status.Eatk); // and in every one while it lasts
        env.Advance(4999);
        Assert.Equal(100, p.Status.Eatk);
        env.Advance(2);
        Assert.Equal(0, p.Status.Eatk); // pc_endautobonus: recalculated without it
        Assert.Single(AutoBonus.Entries(p, AutoBonusKind.Attack)); // the entry stays for the next trigger
    }

    [Fact]
    public void TriggeringAgainRestartsTheTimer()
    {
        var (env, p, _, _) = Setup((pl, pos) => AutoBonus.Add(pl, AutoBonusKind.WhenHit, "ATK 30", 10000, 3000, 0, null, pos));
        env.Run(() => AutoBonus.OnHit(env.Map, p, BfWeapon | BfLong | BfNormal));
        env.Advance(2000);
        env.Run(() => AutoBonus.OnHit(env.Map, p, BfWeapon | BfShort | BfSkill));
        env.Advance(2000);
        Assert.Equal(30, p.Status.Eatk); // 4 s after the first hit, 2 s after the second
        env.Advance(1001);
        Assert.Equal(0, p.Status.Eatk);
    }

    [Fact]
    public void SkillAutobonusNeedsItsSkill()
    {
        var (env, p, _, _) = Setup((pl, pos) => AutoBonus.Add(pl, AutoBonusKind.OnSkill, "ATK 7", 10000, 3000, SkillIds.MG_FIREBOLT, null, pos));
        Assert.Equal(SkillIds.MG_FIREBOLT, Assert.Single(AutoBonus.Entries(p, AutoBonusKind.OnSkill)).AtkType); // no flag fill-in
        env.Run(() => AutoBonus.OnSkill(env.Map, p, SkillIds.MG_COLDBOLT));
        Assert.Equal(0, p.Status.Eatk);
        env.Run(() => AutoBonus.OnSkill(env.Map, p, SkillIds.MG_FIREBOLT));
        Assert.Equal(7, p.Status.Eatk);
    }

    [Fact]
    public void ZeroRateNeverTriggers()
    {
        var (env, p, _, r) = Setup((pl, pos) => AutoBonus.Add(pl, AutoBonusKind.Attack, "ATK 100", 0, 5000, 0, "OTHER", pos));
        for (var i = 0; i < 50; i++) env.Run(() => AutoBonus.OnAttack(env.Map, p, BfWeapon | BfShort | BfNormal));
        Assert.Equal(0, r.OtherRuns); // rnd_value(0, 1000) >= 0 always
    }

    [Fact]
    public void UnequipRemovesTheEntriesOfThatPosition()
    {
        var (env, p, sword, _) = Setup((pl, pos) => AutoBonus.Add(pl, AutoBonusKind.Attack, "ATK 100", 10000, 5000, 0, null, pos));
        env.Run(() => AutoBonus.OnAttack(env.Map, p, BfWeapon | BfShort | BfNormal));
        Assert.Equal(100, p.Status.Eatk);
        env.Run(() => InventoryOps.Unequip(p, env.Data, sword));
        Assert.Empty(AutoBonus.Entries(p, AutoBonusKind.Attack)); // pc_deleteautobonus
        Assert.Equal(0, p.Status.Eatk);
        env.Advance(6000); // the cancelled timer does nothing
        Assert.Equal(0, p.Status.Eatk);
    }

    [Fact]
    public void AnActiveBonusWhoseItemIsGoneIsDroppedByTheNextCalculation()
    {
        // pc_delautobonus(restore): the items are no longer worn, so the entry is removed instead of run
        var (env, p, sword, _) = Setup((pl, pos) => AutoBonus.Add(pl, AutoBonusKind.Attack, "ATK 100", 10000, 5000, 0, null, pos));
        env.Run(() => AutoBonus.OnAttack(env.Map, p, BfWeapon | BfShort | BfNormal));
        sword.Equip = 0; // taken off without pc_unequipitem
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Equal(0, p.Status.Eatk);
        Assert.Empty(AutoBonus.Entries(p, AutoBonusKind.Attack));
    }

    [Fact]
    public void FreeStopsEverything()
    {
        var (env, p, _, _) = Setup((pl, pos) => AutoBonus.Add(pl, AutoBonusKind.Attack, "ATK 100", 10000, 5000, 0, null, pos));
        env.Run(() => AutoBonus.OnAttack(env.Map, p, BfWeapon | BfShort | BfNormal));
        AutoBonus.Free(p);
        Assert.Empty(AutoBonus.Entries(p, AutoBonusKind.Attack));
    }

    [Fact]
    public void ListIsCappedAtMaxPcBonus()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        for (var i = 0; i < AutoBonus.MaxPcBonus; i++) Assert.True(AutoBonus.Add(p, AutoBonusKind.Attack, $"ATK {i}", 10, 10, 0, null, 2));
        Assert.False(AutoBonus.Add(p, AutoBonusKind.Attack, "ATK 99", 10, 10, 0, null, 2));
        Assert.True(AutoBonus.Add(p, AutoBonusKind.WhenHit, "ATK 99", 10, 10, 0, null, 2)); // each list has its own limit
        Assert.True(AutoBonus.Add(p, AutoBonusKind.OnSkill, "X", 20000, 1, 1, null, 2));
        Assert.Equal(10000, Assert.Single(AutoBonus.Entries(p, AutoBonusKind.OnSkill)).Rate); // rate capped to -10000..10000
    }
}
