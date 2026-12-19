// Item bonuses in status_calc_pc and in normal-attack damage (M2-2), with a runner that applies
// fixed bonuses instead of running item scripts (Core cannot reference the script layer; the real
// scripts run in RoServer.Integration.Tests/ItemScriptTests.cs). Expected numbers are worked out by
// hand from rathena (commit 1c33058) in the comments.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Tests.Battle;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Applies the bonuses listed per item id, as if the item's script ran "bonusN type,values".</summary>
internal sealed class FixedBonuses : IItemScriptRunner
{
    public Dictionary<int, List<(int Type, int[] Values)>> ByItem { get; } = [];
    public List<(int ItemId, ItemScriptKind Kind, LrFlag Lr, int? Refine)> Calls { get; } = [];

    public FixedBonuses Add(int itemId, int type, params int[] values)
    {
        if (!ByItem.TryGetValue(itemId, out var l)) ByItem[itemId] = l = [];
        l.Add((type, values));
        return this;
    }

    public void Run(ItemScriptCall call)
    {
        var id = call.CardId != 0 ? call.CardId : call.Item.Id;
        Calls.Add((id, call.Kind, LrFlag.None, call.Equip?.Refine));
        foreach (var (type, values) in ByItem.GetValueOrDefault(id) ?? [])
            Assert.True(StatusCalcPort.ApplyModifier(call.Player, type, values, null));
    }
}

public sealed class ItemBonusTests
{
    private sealed class NoClient : IClient { public void Send(IPacket p) { } public void Disconnect() { } }

    private const int Knife = 1201, CottonShirt = 2302, HolyGuard = 2110, Insecticide = 2157;
    private const int RcPlant = 3, RcPlayerHuman = 10;

    private static StatusCalcPort Port(IItemScriptRunner runner)
    {
        var port = TestData.Status;
        port.Scripts = runner;
        return port;
    }

    private static Player Novice(params InventoryItem[] items)
    {
        var row = new CharacterRow { Class = 0, BaseLevel = 1, JobLevel = 1, Str = 20, Agi = 10, Vit = 10, Int = 1, Dex = 10, Luk = 10 };
        var p = new Player(new NoClient(), 1, 0, row);
        var i = 0;
        foreach (var it in items) { it.Index = i++; p.Inventory.Add(it); }
        return p;
    }

    private static InventoryItem Worn(int id, EquipPos pos, params int[] cards) =>
        new() { NameId = id, Amount = 1, Equip = (uint)pos, Cards = [.. cards, .. new int[4 - cards.Length]] };

    [Fact]
    public void SpTypeMatchesMapHpp()
    {
        var sp = RathenaConstants.ReadEnum(Path.Combine(TestData.Paths.Root, "src", "map", "map.hpp"), "enum _sp {");
        var fields = typeof(SpType).GetFields();
        Assert.True(fields.Length > 250, $"{fields.Length} constants");
        var wrong = fields.Where(f => !sp.TryGetValue(f.Name, out var v) || v != (int)f.GetRawConstantValue()!)
            .Select(f => $"{f.Name}={f.GetRawConstantValue()} (map.hpp {sp.GetValueOrDefault(f.Name, -1)})").ToList();
        Assert.Empty(wrong);
    }

    [Fact]
    public void CardsOnWeaponAndArmor()
    {
        // Knife with a card "bonus bDex,1; bonus bHit,3;" (Drops) and one "bonus2 bAddSize,Size_Medium,15;
        // bonus bBaseAtk,5;" (Skeleton Worker); Cotton Shirt with "bonus bMaxHP,400; bonus bMaxSP,50;" (Roda Frog).
        var runner = new FixedBonuses()
            .Add(4004, SpType.SP_DEX, 1).Add(4004, SpType.SP_HIT, 3)
            .Add(4092, SpType.SP_ADDSIZE, 1, 15).Add(4092, SpType.SP_BASE_ATK, 5)
            .Add(4014, SpType.SP_MAXHP, 400).Add(4014, SpType.SP_MAXSP, 50);
        var port = Port(runner);
        var bare = port.Calc(Novice(Worn(Knife, EquipPos.HandR), Worn(CottonShirt, EquipPos.Armor)));
        var p = Novice(Worn(Knife, EquipPos.HandR, 4004, 4092), Worn(CottonShirt, EquipPos.Armor, 4014));
        var s = port.Calc(p);

        // cards run in equip_index order: EQI_ARMOR (7) before EQI_HAND_R (9) (status.cpp:4099-4143)
        Assert.Equal([4014, 4004, 4092], runner.Calls.Skip(0).Where(c => c.ItemId > 4000).TakeLast(3).Select(c => c.ItemId));
        // DEX = base 10 + param_bonus 1 (cards are counted after param_equip is stored, status.cpp:4092-4094)
        Assert.Equal(bare.Dex + 1, s.Dex);
        Assert.Equal((0, 1), (s.Bonus.ParamEquip[4], s.Bonus.ParamBonus[4]));
        // HIT = bonus 3 + DEX 1 (status_calc_misc: + dex)
        Assert.Equal(bare.Hit + 4, s.Hit);
        // eatk = bonus.eatk (status.cpp:4349); rightside ATK = watk + watk2 + eatk (pc.hpp:1240)
        Assert.Equal(5, s.Eatk);
        Assert.Equal(bare.RightAtk + 5, s.RightAtk);
        Assert.Equal(15, s.Bonus.RightWeapon.AddSize[1]);
        // status_calc_maxhp_pc (3533-3546): base_hp * (1 + VIT*0.01) + param_equip[VIT] 0 + bonus.hp 400
        Assert.Equal(bare.MaxHp + 400, s.MaxHp);
        Assert.Equal(bare.MaxSp + 50, s.MaxSp);
    }

    [Fact]
    public void EquipmentVitAddsHpButCardVitDoesNot()
    {
        // Same +10 VIT: from the shield's own script it becomes param_equip (status.cpp:4092) and adds
        // +1 HP per point (status.cpp:3533); from a card it stays param_bonus.
        var job = TestData.Jobs.Get(0)!;
        double baseHp = job.BaseHp[0];
        var fromArmor = Port(new FixedBonuses().Add(HolyGuard, SpType.SP_VIT, 10)).Calc(Novice(Worn(HolyGuard, EquipPos.HandL)));
        var fromCard = Port(new FixedBonuses().Add(4014, SpType.SP_VIT, 10)).Calc(Novice(Worn(CottonShirt, EquipPos.Armor, 4014)));
        Assert.Equal(20, fromArmor.Vit);
        Assert.Equal(20, fromCard.Vit);
        Assert.Equal((int)(baseHp * 1.2 + 10), fromArmor.MaxHp);
        Assert.Equal((int)(baseHp * 1.2), fromCard.MaxHp);
    }

    [Fact]
    public void RatesAfterStatusCalcMisc()
    {
        // bMaxHPrate 10: dmax += dmax * (hprate - 100) / 100 (status.cpp:3538); bHitRate 10, bFlee2Rate -50 (4419, 4447)
        var bare = Port(new FixedBonuses()).Calc(Novice(Worn(HolyGuard, EquipPos.HandL)));
        var runner = new FixedBonuses().Add(HolyGuard, SpType.SP_MAXHPRATE, 10).Add(HolyGuard, SpType.SP_HIT_RATE, 10)
            .Add(HolyGuard, SpType.SP_FLEE2_RATE, -50).Add(HolyGuard, SpType.SP_DEF1, 7).Add(HolyGuard, SpType.SP_DEF_RATE, 200);
        var s = Port(runner).Calc(Novice(Worn(HolyGuard, EquipPos.HandL)));
        var job = TestData.Jobs.Get(0)!;
        double dmax = job.BaseHp[0] * 1.1; // VIT 10
        Assert.Equal((int)(dmax + dmax * 10 / 100), s.MaxHp);
        Assert.Equal(bare.Hit * 110 / 100, s.Hit);
        Assert.Equal(bare.Flee2 * 50 / 100, s.Flee2);
        Assert.Equal((bare.Def + 7) * 300 / 100, s.Def);
    }

    [Fact]
    public void ArmorInTheLeftHandRunsAsShieldAndLeftWeaponAsWeapon()
    {
        // pc_bonus2 SP_ADDRACE: LR_FLAG_NONE or LR_FLAG_SHIELD -> right_weapon, LR_FLAG_WEAPON -> left_weapon (pc.cpp:4510-4520)
        var shield = Port(new FixedBonuses().Add(Insecticide, SpType.SP_ADDRACE, RcPlant, 10)).Calc(Novice(Worn(Knife, EquipPos.HandR), Worn(Insecticide, EquipPos.HandL)));
        Assert.Equal(10, shield.Bonus.RightWeapon.AddRace[RcPlant]);
        Assert.Equal(0, shield.Bonus.LeftWeapon.AddRace[RcPlant]);

        var dual = Port(new FixedBonuses().Add(4007, SpType.SP_ADDRACE, RcPlant, 20))
            .Calc(Novice(Worn(Knife, EquipPos.HandR), Worn(Knife, EquipPos.HandL, 4007)));
        Assert.Equal(20, dual.Bonus.LeftWeapon.AddRace[RcPlant]);
        Assert.Equal(0, dual.Bonus.RightWeapon.AddRace[RcPlant]);
    }

    [Fact]
    public void ModifierOutsideACalculationIsRefused()
    {
        Assert.Null(StatusCalcPort.ApplyModifier(Novice(), SpType.SP_STR, [1], null));
    }

    [Fact]
    public void UnknownBonusTypeIsReported()
    {
        var b = new BonusState();
        Assert.False(BonusPort.Apply(new StatusData(), b, 0, 9999, [1]));
        Assert.Equal(["bonus 9999"], b.Unknown);
        // a known type with a bad argument is PC_BONUS_SHOW_ERROR: handled, nothing changes
        Assert.True(BonusPort.Apply(new StatusData(), b, 0, SpType.SP_ADDRACE, [99, 10]));
        Assert.All(b.RightWeapon.AddRace, v => Assert.Equal(0, v));
    }

    private static readonly Lazy<GameData> _data = new(() => TestData.Data());

    private static BattleUnit Poring()
    {
        var m = TestData.Mobs.Get(1002)!;
        return new BattleUnit(null!, BlType.Mob, m.Status, m.Level, m.Race, m.Element, m.ElementLevel, m.Status.Size) { Mode = (uint)m.Mode, DamageTaken = m.DamageTaken };
    }

    private static Player Attacker(FixedBonuses runner)
    {
        var p = Novice(Worn(Knife, EquipPos.HandR, 4035));
        p.Status = Port(runner).Calc(p);
        return p;
    }

    [Fact]
    public void AddRaceCardRaisesWeaponAtk()
    {
        // Knife on Poring as in WeaponAttackTests.KnifeOnPoring: weapon ATK 19 -> size fix 75% -> 14, status ATK 50.
        // bAddRace RC_Plant 20 (Poring is a plant): attacker cardfix on weapon and equip ATK only (battle.cpp:5494-5495),
        // cardfix = 1000 * 120 / 100 = 1200; APPLY_CARDFIX: 14 - 14 * (1000 - 1200) / 1000 = 14 + 2 = 16
        // damage = 50 + 16 = 66; DEF: 66 * 4002 / 4020 = 65, - 1 = 64 (without the card: 62)
        var p = Attacker(new FixedBonuses().Add(4035, SpType.SP_ADDRACE, RcPlant, 20));
        var d = WeaponAttack.Calc(BattleUnits.Of(p), Poring(), _data.Value, new ScriptedRandom(500, 10, 2));
        Assert.Equal(64, d.Damage1);
    }

    [Fact]
    public void AtkRateAddsPercentAtk()
    {
        // bAtkRate 10: percentAtk = (weaponAtk 14 + equipAtk 0) * 10 / 100 = 1 (battle.cpp:3940-3943), not cardfixed
        // damage = 50 + 14 + 1 = 65; DEF: 65 * 4002 / 4020 = 64, - 1 = 63
        var p = Attacker(new FixedBonuses().Add(4035, SpType.SP_ATK_RATE, 10));
        var d = WeaponAttack.Calc(BattleUnits.Of(p), Poring(), _data.Value, new ScriptedRandom(500, 10, 2));
        Assert.Equal(63, d.Damage1);
    }

    [Fact]
    public void ShortAttackRateAndIgnoreDefRace()
    {
        // bShortAtkRate 10: ATK_ADDRATE after P.ATK (battle.cpp:5557): 64 + 6 = 70 before DEF
        // bonus2 bIgnoreDefRaceRate,RC_Plant,100: def1 and def2 to 0 (4734-4741): 70 * 4000 / 4000 - 0 = 70
        var p = Attacker(new FixedBonuses().Add(4035, SpType.SP_SHORT_ATK_RATE, 10).Add(4035, SpType.SP_IGNORE_DEF_RACE_RATE, RcPlant, 100));
        var d = WeaponAttack.Calc(BattleUnits.Of(p), Poring(), _data.Value, new ScriptedRandom(500, 10, 2));
        Assert.Equal(70, d.Damage1);
    }

    [Fact]
    public void TargetSubRaceCardReducesPlayerDamage()
    {
        // Novice hits a Novice wearing "bonus2 bSubRace,RC_Player_Human,30;" (Thara Frog) on its armor.
        // Rolls: lucky dodge 500 >= FLEE2 20, no critical, hit 10, weapon ATK max 19 -> 14 after size fix.
        // Target cardfix (battle.cpp:5503-5513): status ATK 50 (element ignored) -> 50 - 50 * 300 / 1000 = 35,
        // weapon ATK 14 -> 14 - 14 * 300 / 1000 = 10; damage 45; Cotton Shirt DEF 10, VIT DEF 7:
        // 45 * 4010 / 4100 = 44, - 7 = 37 (no card: 64 * 4010 / 4100 = 62, - 7 = 55)
        var runner = new FixedBonuses().Add(4058, SpType.SP_SUBRACE, RcPlayerHuman, 30);
        var attacker = Novice(Worn(Knife, EquipPos.HandR));
        attacker.Status = Port(runner).Calc(attacker);
        var target = Novice(Worn(CottonShirt, EquipPos.Armor, 4058));
        target.Status = Port(runner).Calc(target);
        var plain = Novice(Worn(CottonShirt, EquipPos.Armor));
        plain.Status = Port(new FixedBonuses()).Calc(plain);

        var d = WeaponAttack.Calc(BattleUnits.Of(attacker), BattleUnits.Of(target), _data.Value, new ScriptedRandom(500, 500, 10, 2));
        var bare = WeaponAttack.Calc(BattleUnits.Of(attacker), BattleUnits.Of(plain), _data.Value, new ScriptedRandom(500, 500, 10, 2));
        Assert.Equal(55, bare.Damage1);
        Assert.Equal(37, d.Damage1);
    }
}
