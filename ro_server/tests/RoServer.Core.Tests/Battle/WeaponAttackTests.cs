// Normal attack damage (WeaponAttack.Calc, battle_calc_weapon_attack for skill_id 0)
// with a scripted random source, so every roll and every number is fixed. The
// expected values are worked out by hand from rathena's Renewal formulas
// (upstream/rathena/src/map/battle.cpp, commit 1c33058) in the comments.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Battle;

/// <summary>Returns the scripted values in order and records each rnd() % n it was asked for.</summary>
internal sealed class ScriptedRandom(params int[] values) : IBattleRandom
{
    private readonly Queue<int> _values = new(values);
    public List<int> Asked { get; } = [];
    public bool Done => _values.Count == 0;

    public int Next(int n)
    {
        Asked.Add(n);
        Assert.True(_values.Count > 0, $"unexpected roll rnd() % {n}");
        var v = _values.Dequeue();
        Assert.InRange(v, 0, n - 1);
        return v;
    }
}

public sealed class WeaponAttackTests
{
    private sealed class NoClient : IClient { public void Send(IPacket p) { } public void Disconnect() { } }

    private static readonly Lazy<GameData> _data = new(() => TestData.Data());
    private static GameData Data => _data.Value;

    private const int Knife = 1201;

    /// <summary>Novice Lv1 / Job 1, STR 20 AGI 10 VIT 10 INT 1 DEX 10 LUK 10 (no job bonus at job level 1).</summary>
    private static Player Novice(int? weapon = Knife)
    {
        var row = new CharacterRow { Class = 0, BaseLevel = 1, JobLevel = 1, Str = 20, Agi = 10, Vit = 10, Int = 1, Dex = 10, Luk = 10 };
        var p = new Player(new NoClient(), 1, 0, row);
        if (weapon is { } id) p.Inventory.Add(new InventoryItem { NameId = id, Amount = 1, Equip = (uint)EquipPos.HandR });
        p.Status = Data.Status.Calc(p);
        return p;
    }

    private static MobData Poring => TestData.Mobs.Get(1002)!;

    // The calculation never reads BattleUnit.Unit; monster units belong to the mob work.
    private static BattleUnit MobSide(MobData m, int targeted = 0) =>
        new(null!, BlType.Mob, m.Status, m.Level, m.Race, m.Element, m.ElementLevel, m.Status.Size, targeted)
        { Mode = (uint)m.Mode, DamageTaken = m.DamageTaken };

    private static BattleUnit Dummy(StatusData s) => new(null!, BlType.Mob, s, 1, 0, 0, 1, s.Size);

    [Fact]
    public void NoviceStatusUsedByTheseTests()
    {
        var s = Novice().Status;
        // status_base_atk: (STR*10 + DEX*10/5 + LUK*10/3 + Lv*10/4) / 10 = (200 + 20 + 33 + 2) / 10 = 25
        Assert.Equal(25, s.Batk);
        Assert.Equal(17, s.Watk);           // Knife ATK 17, +0
        Assert.Equal(1, s.Rhw.WeaponLevel);
        Assert.Equal(189, s.Hit);           // 175 + Lv 1 + DEX 10 + LUK/3 3
        Assert.Equal(113, s.Flee);          // 100 + Lv 1 + AGI 10 + LUK/5 2
        Assert.Equal(40, s.Cri);            // 10 + Lv/10 0 + LUK*3 30
        Assert.Equal(20, s.Flee2);          // LUK + 10
        Assert.Equal(0, s.Def);
        Assert.Equal(7, s.Def2);            // (Lv + VIT)/2 + AGI/5 = 5.5 + 2 -> 7
        Assert.Equal(760, s.Dmotion);       // 800 - AGI*4
        Assert.Equal([100, 75, 50], s.Rhw.AtkMods); // size_fix.yml Dagger
        Assert.Equal((1, 10, 0, 1), (s.Size, s.Race, s.DefEle, s.EleLv)); // SZ_MEDIUM, RC_PLAYER_HUMAN, neutral 1

        var bare = Novice(null).Status;
        Assert.Equal(0, bare.Watk);
        Assert.Equal([100, 100, 100], bare.Rhw.AtkMods); // Fist
    }

    [Fact]
    public void PoringStatusUsedByTheseTests()
    {
        var m = Poring;
        Assert.Equal((2, 1, 102, 157, 5, 0, 0), (m.Status.Def, m.Status.Def2, m.Status.Flee, m.Status.Hit, m.Status.Luk, m.Status.Flee2, m.Status.Cri));
        Assert.Equal((0, 1, 7), (m.Status.Rhw.Atk, m.Status.Rhw.Atk2, m.Status.Batk)); // ATK 1 -> 80%..120%, batk STR 6 + Lv 1
        Assert.Equal((1, 1, 1), (m.Status.Size, m.Element, m.ElementLevel)); // Medium, Water 1
        Assert.Equal(0, m.Status.Res);
    }

    [Fact]
    public void KnifeOnPoring()
    {
        // rnd()%1000 = 500 vs cri 40 - Poring LUK 5 * 2 = 30: no critical (is_attack_critical 3017)
        // rnd()%100 = 10 vs hitrate 0 + HIT 189 - FLEE 102 = 87: hit (is_attack_hitting 3228)
        // weapon ATK (2443): variance 5*17*1/100 = 0.85, STR bonus 17*20/200 = 1.7
        //   min (int)(17 - 0.85 + 1.7) = 17, max (int)(17 + 0.85 + 1.7) = 19; rnd_value -> 17 + 2 = 19
        //   size fix Dagger vs Medium 75%: 19*75/100 = 14; neutral vs Water 1 = 100%: 14
        // status ATK: batk 25 neutral vs Water 1 -> 25, doubled -> 50
        // damage = 50 + 14 + 0 = 64; P.ATK 0, mastery 0, skill ratio 100 -> 64
        // DEF (4720): 64 * (4000 + 2) / (4000 + 20) - VIT DEF 1 = 63 - 1 = 62
        var rnd = new ScriptedRandom(500, 10, 2);
        var d = WeaponAttack.Calc(BattleUnits.Of(Novice()), MobSide(Poring), Data, rnd);
        Assert.Equal([1000, 100, 3], rnd.Asked);
        Assert.True(rnd.Done);
        Assert.Equal(new Damage(62, 0, DamageType.Normal, DamageLevel.Def, 1, Novice().Status.Amotion, Poring.Status.Dmotion) { Flag = 0x211 }, d); // BF_WEAPON|BF_SHORT|BF_NORMAL
    }

    [Fact]
    public void KnifeOnPoringLowestRoll()
    {
        // as above with rnd_value -> 17: 17*75/100 = 12; 50 + 12 = 62; 62*4002/4020 = 61 - 1 = 60
        var rnd = new ScriptedRandom(500, 10, 0);
        var d = WeaponAttack.Calc(BattleUnits.Of(Novice()), MobSide(Poring), Data, rnd);
        Assert.Equal(60, d.Damage1);
    }

    [Fact]
    public void BareHandedOnPoring()
    {
        // no weapon: weapon ATK 0 and no rnd_value roll; status ATK 25*2 = 50
        // 50 * 4002 / 4020 = 49, - 1 = 48
        var rnd = new ScriptedRandom(500, 10);
        var d = WeaponAttack.Calc(BattleUnits.Of(Novice(null)), MobSide(Poring), Data, rnd);
        Assert.Equal([1000, 100], rnd.Asked);
        Assert.Equal(48, d.Damage1);
        Assert.Equal(0, d.Damage2);
        Assert.Equal(DamageLevel.Def, d.Level);
    }

    [Fact]
    public void CriticalUsesMaxWeaponAtkAndRenewalBonus()
    {
        // rnd()%1000 = 10 < 30: critical, which always hits (no hit roll) and takes max weapon ATK 19
        // 19*75/100 = 14; 50 + 14 = 64; DEF -> 62; Renewal critical: floor(62 * (1.4 + 0.01*0)) = 86
        var rnd = new ScriptedRandom(10);
        var d = WeaponAttack.Calc(BattleUnits.Of(Novice()), MobSide(Poring), Data, rnd);
        Assert.Equal([1000], rnd.Asked);
        Assert.Equal((86L, DamageType.Critical, DamageLevel.Def), (d.Damage1, d.Type, d.Level));
    }

    [Fact]
    public void MissIsFlee()
    {
        // rnd()%100 = 87 is not < hitrate 87
        var rnd = new ScriptedRandom(500, 87);
        var d = WeaponAttack.Calc(BattleUnits.Of(Novice()), MobSide(Poring), Data, rnd);
        Assert.Equal((0L, 0L, DamageType.Normal, DamageLevel.Flee), (d.Damage1, d.Damage2, d.Type, d.Level));
    }

    [Theory]
    // target DEF 0, soft DEF 0: 62 * 4000 / 4000 - 0 = 62
    [InlineData(0, 0, 0, 62)]
    // DEF 50, soft DEF 10: 62 * 4050 / 4500 = 55, - 10 = 45
    [InlineData(50, 10, 0, 45)]
    // RES 100 before DEF (5580): 62 - (int)((float)(100/500.0) * 80/100 * 62) = 62 - 9 = 53; DEF 0 -> 53
    [InlineData(0, 0, 100, 53)]
    // huge DEF: damage goes below 1 and battle_min_damage sets it to 1
    [InlineData(0, 100, 0, 1)]
    public void DefenseFormula(int def, int def2, int res, long expected)
    {
        // knife at its lowest roll: 17 * 75 / 100 = 12 weapon ATK, + status ATK 50 = 62; the target has FLEE 1, LUK 0
        var target = Dummy(new StatusData { Def = def, Def2 = def2, Res = res, Flee = 1, Size = 1 });
        var rnd = new ScriptedRandom(999, 0, 0);
        var d = WeaponAttack.Calc(BattleUnits.Of(Novice()), target, Data, rnd);
        Assert.Equal(expected, d.Damage1);
    }

    [Fact]
    public void PoringOnNoviceHits()
    {
        // rnd()%1000 = 500 vs the Novice's FLEE2 20: no lucky dodge
        // Poring cri 0 (enable_critical is players only): no critical roll
        // rnd()%100 = 10 vs HIT 157 - FLEE 113 = 44: hit
        // battle_calc_base_damage (2515): atk 0..1 -> rnd()%(1-0) + 0 = 0, + batk 7 = 7
        // DEF: 7 * (4000 + 0) / 4000 - soft DEF 7 = 0 -> min 1
        // attack_attr_none 14 includes BL_MOB: no element fix
        var rnd = new ScriptedRandom(500, 10, 0);
        var novice = Novice();
        var d = WeaponAttack.Calc(MobSide(Poring), BattleUnits.Of(novice), Data, rnd);
        Assert.Equal([1000, 100, 1], rnd.Asked);
        Assert.Equal(new Damage(1, 0, DamageType.Normal, DamageLevel.Def, 1, Poring.Status.Amotion, novice.Status.Dmotion) { Flag = 0x211 }, d); // BF_WEAPON|BF_SHORT|BF_NORMAL
    }

    [Fact]
    public void PoringOnNoviceMisses()
    {
        var rnd = new ScriptedRandom(500, 44);
        var d = WeaponAttack.Calc(MobSide(Poring), BattleUnits.Of(Novice()), Data, rnd);
        Assert.Equal(DamageLevel.Flee, d.Level);
        Assert.Equal(0, d.Total);
    }

    [Fact]
    public void PoringOnNoviceLuckyDodge()
    {
        // rnd()%1000 = 19 < FLEE2 20
        var rnd = new ScriptedRandom(19);
        var d = WeaponAttack.Calc(MobSide(Poring), BattleUnits.Of(Novice()), Data, rnd);
        Assert.Equal((DamageType.LuckyDodge, DamageLevel.Lucky, 0L), (d.Type, d.Level, d.Total));
        Assert.True(rnd.Done);
    }

    [Fact]
    public void AgiPenaltyWithThreeAttackers()
    {
        // agi_penalty_type 1, count 3, num 10: FLEE 113 * (100 - (3 - 2) * 10) / 100 = 101
        // hitrate 157 - 101 = 56, so rnd()%100 = 50 hits (it would miss against FLEE 113)
        // vit penalty with 3 attackers: soft DEF 7 * 95 / 100 = 6; 7 - 6 = 1
        var rnd = new ScriptedRandom(500, 50, 0);
        var d = WeaponAttack.Calc(MobSide(Poring), BattleUnits.Of(Novice(), targetedCount: 3), Data, rnd);
        Assert.Equal((1L, DamageLevel.Def), (d.Damage1, d.Level));
    }
}
