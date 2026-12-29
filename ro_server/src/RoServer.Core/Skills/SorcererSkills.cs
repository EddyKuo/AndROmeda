// Sorcerer skills. Ported from rathena src/map/skills/mage/psychicwave.cpp, diamonddust.cpp, earthgrave.cpp,
// varetyrspear.cpp, poisonbuster.cpp, striking.cpp, warmer.cpp, vacuumextreme.cpp, cloudkill.cpp, spellfist.cpp,
// arrullo.cpp, firewalk.cpp, electricwalk.cpp, fireinsignia.cpp / waterinsignia.cpp / windinsignia.cpp /
// earthinsignia.cpp and skill_factory_mage.cpp:365-415 (commit 1c33058), GPL-3.0, with:
//   skill.cpp: skill_unitsetting 6066-6081 (insignias not on Land Protector, Cloud Kill / Warmer replace the caster's
//   old one through skill_clear_group 4 / 8 at 11023-11034, Fire / Electric Walk last Duration2) and 6115-6119 (Vacuum
//   Extreme keeps its centre); skill_unit_onplace 6516-6522 (insignias), 6673-6676 (UNT_WARMER: players that are not
//   undead or demons); skill_unit_onplace_timer 6792-6794 (UNT_FIREWALK / UNT_ELECTRICWALK / UNT_PSYCHIC_WAVE are plain
//   skill_attack) and 7438-7449 (UNT_CLOUD_KILL with SD_ANIMATION|SD_LEVEL, UNT_VACUUM_EXTREME pulls one more target
//   every 500 ms); skill_unit_onleft 7733-7737 (Warmer and insignias end off the field); SO_SPELLFIST castbegin
//   8368-8372 (only while a bolt is being cast); SO_FIREWALK / SO_ELECTRICWALK castbegin 8894-8901 (not before every
//   cell was walked); SO_PSYCHIC_WAVE SP 10053-10056 (1.5x with an elemental option);
//   unit.cpp:2259-2265 (the bolts remember skill_id_old) and 2211 (Spell Fist may be used while casting);
//   map.cpp map_moveblock 598-613 (SC_PROPERTYWALK leaves a unit on the cell left, up to MaxCount);
//   status.cpp: SC_STRIKING 12037-12042 / 14678-14685 (SP each second) / WATK 7381-7382 / perfect hit 4879-4880,
//   SC_WARMER 12043-12047 / 14687-14701, SC_DEEPSLEEP 12068-12071 / 14716-14722, SC_CRYSTALIZE 14734-14740,
//   SC_VACUUM_EXTREME 12538-12546 / 14997-15010 and its post delay 13976-13979, SC_PROPERTYWALK 12034-12036,
//   SC_*_INSIGNIA 12547-12553 / 15012-15055 (heal or hurt by the target's element every 5 s), their lv 2 / lv 3
//   bonuses 7385-7386 (WATK), 7474-7475 (MATK), 7784-7785 (DEF), 7944-7945 (MDEF), 8843-8852 (attack element);
//   battle.cpp battle_attr_fix 603-675 (RENEWAL ratio +50 of the insignias, Crystalize under wind magic) and
//   battle_weapon_attack 7348-7361 (SC_SPELLFIST turns the normal attack into the remembered bolt, 20 SP a hit).
// Coverage: SO_PSYCHIC_WAVE, SO_DIAMONDDUST, SO_EARTHGRAVE, SO_VARETYR_SPEAR, SO_POISON_BUSTER, SO_STRIKING, SO_WARMER,
// SO_VACUUM_EXTREME, SO_CLOUD_KILL, SO_SPELLFIST, SO_ARRULLO, SO_FIREWALK, SO_ELECTRICWALK, SO_FIRE_INSIGNIA,
// SO_WATER_INSIGNIA, SO_WIND_INSIGNIA, SO_EARTH_INSIGNIA.
// The Elemental spirits are in ElementalSkills.cs and Units/ElementalPort.cs. Left out: the insignia regen rate on
// elementals, SC_CLOUD_POISON's poison resist cut (battle_calc_cardfix_debuff is not ported).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Sorcerer sc_type values (status.hpp).</summary>
public static class SorcererSc
{
    public const int SpellFist = 387, Crystalize = 388, Striking = 389, Warmer = 390, VacuumExtreme = 391, PropertyWalk = 392,
        DeepSleep = 400, HeaterOption = 483, CoolerOption = 489, BlastOption = 495, CursedSoilOption = 501, FireInsignia = 514,
        WaterInsignia = 515, WindInsignia = 516, EarthInsignia = 517, VacuumExtremePostdelay = 597, CloudPoison = 754,
        Hallucinationwalk = 365, Hovering = 350, Akaitsuki = 539;
}

public static class SorcererSkills
{
    public const int SO_FIREWALK = 2443, SO_ELECTRICWALK = 2444, SO_SPELLFIST = 2445, SO_EARTHGRAVE = 2446, SO_DIAMONDDUST = 2447,
        SO_POISON_BUSTER = 2448, SO_PSYCHIC_WAVE = 2449, SO_CLOUD_KILL = 2450, SO_STRIKING = 2451, SO_WARMER = 2452,
        SO_VACUUM_EXTREME = 2453, SO_VARETYR_SPEAR = 2454, SO_ARRULLO = 2455, SO_FIRE_INSIGNIA = 2465, SO_WATER_INSIGNIA = 2466,
        SO_WIND_INSIGNIA = 2467, SO_EARTH_INSIGNIA = 2468;
    private const int MG_FIREBOLT = 19, MG_LIGHTNINGBOLT = 20, SA_FROSTWEAPON = 281, SA_LIGHTNINGLOADER = 282,
        SA_SEISMICWEAPON = 283;

    public static void Register(Action<SkillImpl> add)
    {
        add(new PsychicWave());
        add(new GroundRatio(SO_DIAMONDDUST, (s, lv) => 2 * s.Status.Int + 300 * Learned(s, SA_FROSTWEAPON) + s.Status.Int * lv,
            (map, src, t, lv) => StatusChange.ScStart1(map, src, t, SorcererSc.Crystalize,
                5 + 5 * lv + (src.Sc.Has(SorcererSc.CoolerOption) && src is Player dp ? dp.Character.JobLevel / 5 : 0), lv,
                UnitSkill.Time2(map, SO_DIAMONDDUST, lv))));
        add(new GroundRatio(SO_EARTHGRAVE, (s, lv) => 2 * s.Status.Int + 300 * Learned(s, SA_SEISMICWEAPON) + s.Status.Int * lv,
            (map, src, t, lv) => StatusChange.ScStart2(map, src, t, Sc.Bleeding, 5 * lv, lv, src.Id, UnitSkill.Time2(map, SO_EARTHGRAVE, lv))));
        add(new GroundRatio(SO_FIREWALK, (_, lv) => 60 * lv, null, walk: true));
        add(new GroundRatio(SO_ELECTRICWALK, (_, lv) => 60 * lv, null, walk: true));
        add(new GroundRatio(SO_CLOUD_KILL, (s, lv) => 40 * lv + 3 * s.Status.Int,
            (map, src, t, lv) => StatusChange.ScStart1(map, src, t, SorcererSc.CloudPoison, 100, lv, UnitSkill.Time2(map, SO_CLOUD_KILL, lv))));
        add(new VaretyrSpear());
        add(new PoisonBuster());
        add(new Striking());
        add(new MageSkills.GroundUnit(SO_WARMER));
        add(new MageSkills.GroundUnit(SO_VACUUM_EXTREME));
        add(new SpellFist());
        add(new Arrullo());
        foreach (var id in new[] { SO_FIRE_INSIGNIA, SO_WATER_INSIGNIA, SO_WIND_INSIGNIA, SO_EARTH_INSIGNIA })
            add(new MageSkills.GroundUnit(id));
    }

    private static int Learned(BattleUnit s, int skillId) => s.Unit is Player p ? SkillTree.Check(p, skillId) : 0;

    private static int JobLevel(BattleUnit s) => s.Unit is Player p ? p.Character.JobLevel : 0;

    /// <summary>The elemental spirits' options on the Sorcerer's skill ratios (psychicwave.cpp:27-28, diamonddust.cpp:32-33,
    /// earthgrave.cpp:25-26, varetyrspear.cpp:25-26, poisonbuster.cpp:25-26, cloudkill.cpp:26-31, firewalk.cpp:30-31,
    /// electricwalk.cpp:30-31).</summary>
    private static void OptionRatio(BattleUnit src, int skillId, ref int ratio)
    {
        var sc = src.Unit?.Sc;
        if (sc is null || sc.Empty) return;
        switch (skillId)
        {
            case SO_PSYCHIC_WAVE when sc.Has(SorcererSc.HeaterOption) || sc.Has(SorcererSc.CoolerOption) || sc.Has(SorcererSc.BlastOption)
                || sc.Has(SorcererSc.CursedSoilOption):
                ratio += 20;
                break;
            case SO_DIAMONDDUST when sc.Has(SorcererSc.CoolerOption): ratio += JobLevel(src) * 5; break;
            case SO_EARTHGRAVE or SO_POISON_BUSTER when sc.Has(SorcererSc.CursedSoilOption): ratio += JobLevel(src) * 5; break;
            case SO_VARETYR_SPEAR when sc.Has(SorcererSc.BlastOption): ratio += JobLevel(src) * 5; break;
            case SO_CLOUD_KILL: // cloudkill.cpp:26-32
                if (sc.Has(SorcererSc.CursedSoilOption)) ratio += JobLevel(src);
                if (sc.Has(ElementalMasterSpiritSc.DeepPoisoningOption)) ratio += ratio * 1500 / 100;
                break;
            case SO_FIREWALK when sc.Has(SorcererSc.HeaterOption): ratio += JobLevel(src) / 2; break;
            case SO_ELECTRICWALK when sc.Has(SorcererSc.BlastOption): ratio += JobLevel(src) / 2; break;
        }
    }

    /// <summary>The options that Psychic Wave takes its element from, in rathena's order (psychicwave.cpp:40-50).</summary>
    private static readonly int[] PsychicWaveOptions =
    [
        SorcererSc.HeaterOption, SorcererSc.CoolerOption, SorcererSc.BlastOption, SorcererSc.CursedSoilOption,
        ElementalMasterSpiritSc.FlameTechnicOption, ElementalMasterSpiritSc.ColdForceOption, ElementalMasterSpiritSc.GraceBreezeOption,
        ElementalMasterSpiritSc.EarthCareOption, ElementalMasterSpiritSc.DeepPoisoningOption,
    ];

    /// <summary>SkillPsychicWave::modifyElement: the element of the first option the caster has (its val3).</summary>
    public static int Element(BattleUnit src, int skillId, int element)
    {
        if (skillId != SO_PSYCHIC_WAVE || src.Unit?.Sc is not { Empty: false } sc) return element;
        foreach (var t in PsychicWaveOptions)
            if (sc.Get(t) is { } e) return e.Val3;
        return element;
    }

    /// <summary>skill_get_requirement (skill.cpp:10053-10056): Psychic Wave costs 1.5x SP under an option.</summary>
    public static int SpCost(Player p, int skillId, int sp)
    {
        if (skillId != SO_PSYCHIC_WAVE || p.Sc.Empty) return sp;
        var sc = p.Sc;
        return sc.Has(SorcererSc.HeaterOption) || sc.Has(SorcererSc.CoolerOption) || sc.Has(SorcererSc.CursedSoilOption)
            || sc.Has(SorcererSc.BlastOption) ? sp + sp / 2 : sp;
    }

    /// <summary>A ground skill whose castendPos2 places its unit (Fire / Electric Walk start SC_PROPERTYWALK instead).</summary>
    public sealed class GroundRatio(int skillId, Func<BattleUnit, int, int> add, Action<MapInstance, Unit, Unit, int>? effect, bool walk = false)
        : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + add(src, lv);
            RangerSkills.LvlDmod(src, ref ratio, 100);
            OptionRatio(src, SkillId, ref ratio);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            effect?.Invoke(map, src, target, lv);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (!walk)
            {
                SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
                return;
            }
            // firewalk.cpp / electricwalk.cpp: a new walk replaces the old one
            StatusChange.End(map, src, SorcererSc.PropertyWalk);
            StatusChange.ScStart2(map, src, src, SorcererSc.PropertyWalk, 100, SkillId, lv, UnitSkill.Time(map, SkillId, lv));
        }

        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            // skill.cpp:8894-8901: not until every cell of the last walk was used
            if (walk && p.Sc.Get(SorcererSc.PropertyWalk) is { } pw && pw.Val3 < MaxCount(map, pw))
            {
                UnitSkill.Fail(p, SkillId);
                return false;
            }
            return true;
        }
    }

    private static int MaxCount(MapInstance map, StatusChangeEntry pw) => map.Data!.Skills.Get(pw.Val1)?.GetMaxCount(pw.Val2) ?? 0;

    public sealed class PsychicWave() : SkillImpl(SO_PSYCHIC_WAVE)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit is Player && src.Status.WeaponType1 is WStaff or W2hStaff or WBook) d.Div = 2;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 70 * lv + 3 * src.Status.Int;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            OptionRatio(src, SkillId, ref ratio);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    public sealed class VaretyrSpear() : SplashSkillImpl(SO_VARETYR_SPEAR)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + (2 * src.Status.Int + 150 * (Learned(src, SO_STRIKING) + Learned(src, SA_LIGHTNINGLOADER)) + src.Status.Int * lv / 2) / 3;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            OptionRatio(src, SkillId, ref ratio);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 5 * lv, lv, UnitSkill.Time(map, SkillId, lv));
    }

    public sealed class PoisonBuster() : SplashSkillImpl(SO_POISON_BUSTER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1000 + 300 * lv + src.Status.Int;
            if (target.Unit.Sc.Has(SorcererSc.CloudPoison)) ratio += 200 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            OptionRatio(src, SkillId, ref ratio);
        }
    }

    /// <summary>SO_STRIKING: self or party; WATK + 20 * lv * the target's weapon level, SP every second.</summary>
    public sealed class Striking() : SkillImpl(SO_STRIKING)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // battle_check_target(src, target, BCT_SELF|BCT_PARTY)
            if (target != src && !(src is Player sp && target is Player tp && sp.Character.PartyId is > 0 && sp.Character.PartyId == tp.Character.PartyId))
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId, (SkillFail)11); // USESKILL_FAIL_TOTARGET
                return;
            }
            var bonus = 0;
            if (target is Player dst && dst.EquippedAt(EquipPos.HandR) is { } w && map.Data!.Items.Get(w.NameId) is { Type: ItemType.Weapon } d)
                bonus = 20 * lv * d.WeaponLevel;
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, SorcererSc.Striking, 100, lv, bonus, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>SO_SPELLFIST: ends the bolt being cast and makes the next normal attacks cast it (battle.cpp:7348-7361).</summary>
    public sealed class SpellFist() : SkillImpl(SO_SPELLFIST)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            var old = p.SkillState.SkillIdOld;
            if (old is not (MG_FIREBOLT or MG_COLDBOLT or MG_LIGHTNINGBOLT) || !p.Cast.Casting)
            {
                UnitSkill.Fail(p, SkillId);
                return false;
            }
            return true;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CancelHeldCast(map, src); // unit_skillcastcancel(src, 1): the bolt's cast, held by UnitSkill.UseId
            if (src is not Player sd) return;
            var st = sd.SkillState;
            if (st.SkillIdOld != 0 && st.SkillLvOld != 0)
                StatusChange.ScStart4(map, src, src, SorcererSc.SpellFist, 100, lv, st.SkillIdOld, st.SkillLvOld, 0, UnitSkill.Time(map, SkillId, lv));
            st.SkillIdOld = st.SkillLvOld = 0;
        }
    }

    /// <summary>unit_skilluse_id2 (unit.cpp:2259-2265): the bolts are remembered for Spell Fist.</summary>
    public static void RememberBolt(Player sd, int skillId, int lv)
    {
        if (skillId is not (MG_FIREBOLT or MG_COLDBOLT or MG_LIGHTNINGBOLT)) return;
        sd.SkillState.SkillIdOld = skillId;
        sd.SkillState.SkillLvOld = lv;
    }

    /// <summary>unit.cpp:2211: Spell Fist may be used while casting.</summary>
    public static bool UsableWhileCasting(int skillId) => skillId == SO_SPELLFIST;

    /// <summary>battle_weapon_attack (battle.cpp:7348-7361): SC_SPELLFIST turns the hit into the bolt's magic damage.</summary>
    public static Damage SpellFistHit(MapInstance map, Unit src, Unit target, Damage wd)
    {
        if (src.Sc.Get(SorcererSc.SpellFist) is not { } sf) return wd;
        if (!StatusChange.Charge(map, src, 0, 20))
        {
            StatusChange.End(map, src, SorcererSc.SpellFist);
            return wd;
        }
        var div = Math.Max(1, Math.Abs(wd.Div));
        // is_infinite_defense: 1 a hit (battle.cpp:7350, 7355-7357)
        var st = Combat.StatusOf(src); // wd.flag of the normal attack (battle.cpp:5316-5317)
        var ranged = src is Player ? st.Weapon == 11 || st.Weapon is >= 17 and <= 21 : st.Rhw.Range > 3;
        if (WeaponAttack.IsInfiniteDefense(Combat.Side(target), 0x0001 | (ranged ? 0x0040 : 0x0010))) return wd with { Damage1 = div, Damage2 = 0 };
        // flag | BF_SHORT: the bolt's Spell Fist ratio and one hit (Skills/MageSkills.Bolt)
        var ad = MagicAttack.Calc(Combat.Side(src), Combat.Side(target), map.Data!, new MapBattleRandom(map.Random), sf.Val2, sf.Val3, 0x0010);
        return wd with { Damage1 = ad.Total * div, Damage2 = 0 }; // DAMAGE_DIV_FIX
    }

    /// <summary>SO_ARRULLO: Deep Sleep on enemies in the area; the rate drops with the target's INT and LUK.</summary>
    public sealed class Arrullo() : SkillImpl(SO_ARRULLO)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var ts = Combat.StatusOf(target);
            var rate = 15 + 5 * lv + Combat.StatusOf(src).Int / 5 + (src is Player sd ? sd.Character.JobLevel / 5 : 0) - ts.Int / 6 - ts.Luk / 10;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            StatusChange.ScStart1(map, src, target, SorcererSc.DeepSleep, rate, lv, UnitSkill.Time(map, SkillId, lv));
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, f, bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f));
        }
    }

    // ---- skill units ----

    /// <summary>skill_unitsetting extras: false = the unit is not placed.</summary>
    public static bool BeforePlace(MapInstance map, Unit src, int skillId, int x, int y)
    {
        switch (skillId)
        {
            case SO_FIRE_INSIGNIA or SO_WATER_INSIGNIA or SO_WIND_INSIGNIA or SO_EARTH_INSIGNIA: // skill.cpp:6066-6071
                return !map.Cells.HasCell(x, y, MapCells.CellLandProtector);
            case SO_CLOUD_KILL or SO_WARMER: // skill_clear_group(src, 4 / 8)
                foreach (var old in SkillUnits.Groups(map).Where(g => g.SrcId == src.Id && g.SkillId == skillId).ToList())
                    SkillUnits.DelGroup(map, old);
                return true;
        }
        return true;
    }

    /// <summary>skill_unitsetting values: Fire / Electric Walk last Duration2, Vacuum Extreme keeps its centre.</summary>
    public static void UnitValues(MapInstance map, int skillId, int lv, int x, int y, ref long limit, ref int val1, ref int val2)
    {
        if (skillId is SO_FIREWALK or SO_ELECTRICWALK) limit = UnitSkill.Time2(map, skillId, lv);
        else if (skillId == SO_VACUUM_EXTREME) { val1 = x; val2 = y; }
    }

    private static int InsigniaStatus(int skillId) => skillId switch
    {
        SO_FIRE_INSIGNIA => SorcererSc.FireInsignia,
        SO_WATER_INSIGNIA => SorcererSc.WaterInsignia,
        SO_WIND_INSIGNIA => SorcererSc.WindInsignia,
        SO_EARTH_INSIGNIA => SorcererSc.EarthInsignia,
        _ => -1,
    };

    /// <summary>skill_unit_onplace / onplace_timer for the Sorcerer units. True = handled.</summary>
    public static bool OnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        var data = map.Data!;
        switch (g.SkillId)
        {
            case SO_PSYCHIC_WAVE or SO_FIREWALK or SO_ELECTRICWALK: // skill.cpp:6792-6794
                if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !SkillUnits.Hit(map, g, bl, tick)) return true;
                SkillAttack.Attack(map, SkillAttack.TypeOf(data.Skills.Get(g.SkillId)!), ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                return true;
            case SO_CLOUD_KILL: // skill.cpp:7438-7440
                if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !SkillUnits.Hit(map, g, bl, tick)) return true;
                SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick, SkillFlag.Animation | SkillFlag.Level);
                return true;
            case SO_VACUUM_EXTREME: // skill.cpp:7442-7449
            {
                if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0) return true;
                var tsc = bl.Sc;
                if (tsc.Has(SorcererSc.Hallucinationwalk) || tsc.Has(SorcererSc.Hovering) || tsc.Has(SorcererSc.VacuumExtreme)
                    || tsc.Get(SorcererSc.VacuumExtremePostdelay) is { } pd && pd.Val2 == g.GroupId)
                    return true;
                if (!SkillUnits.Hit(map, g, bl, tick)) return true;
                StatusChange.ScStart4(map, ss, bl, SorcererSc.VacuumExtreme, 100, g.SkillLv, g.GroupId, (g.Val1 << 16) | g.Val2, ++g.Val3 * 500,
                    g.Limit - (tick - g.Tick));
                return true;
            }
            case SO_WARMER: // skill.cpp:6673-6676
            {
                if (bl.Sc.Has(SorcererSc.Warmer) || bl is not Player) return true;
                var ts = Combat.StatusOf(bl);
                if (!StatusChange.IsUndead(ts.Race, ts.DefEle, data.Battle) && ts.Race != RcDemon)
                    StatusChange.ScStart2(map, ss, bl, SorcererSc.Warmer, 100, g.SkillLv, ss.Id, UnitSkill.Time(map, g.SkillId, g.SkillLv));
                return true;
            }
            case SO_FIRE_INSIGNIA or SO_WATER_INSIGNIA or SO_WIND_INSIGNIA or SO_EARTH_INSIGNIA: // skill.cpp:6516-6522
            {
                var type = InsigniaStatus(g.SkillId);
                if (!bl.Sc.Has(type)) StatusChange.ScStart1(map, ss, bl, type, 100, g.SkillLv, g.Limit);
                return true;
            }
        }
        return false;
    }

    /// <summary>skill_unit_onleft (skill.cpp:7733-7737): off the field, Warmer and the insignias end.</summary>
    public static void OnOut(MapInstance map, Unit bl)
    {
        foreach (var skill in new[] { SO_WARMER, SO_FIRE_INSIGNIA, SO_WATER_INSIGNIA, SO_WIND_INSIGNIA, SO_EARTH_INSIGNIA })
        {
            var type = skill == SO_WARMER ? SorcererSc.Warmer : InsigniaStatus(skill);
            if (bl.Sc.Has(type) && !SkillUnits.Groups(map).Any(g => g.SkillId == skill && g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y))))
                StatusChange.End(map, bl, type);
        }
    }

    /// <summary>map_moveblock (map.cpp:605-613): SC_PROPERTYWALK leaves a unit on the cell just left.</summary>
    public static void OnMoved(MapInstance map, Unit bl, int x0, int y0)
    {
        if (bl.Sc.Get(SorcererSc.PropertyWalk) is not { } pw || pw.Val3 >= MaxCount(map, pw)) return;
        if (SkillUnits.Groups(map).Any(g => g.SkillId is SO_FIREWALK or SO_ELECTRICWALK or NpcAttackSkills.NPC_FIREWALK or NpcAttackSkills.NPC_ELECTRICWALK && g.Units.Any(u => u.Alive && u.X == bl.X && u.Y == bl.Y)))
            return;
        if (SkillUnits.Place(map, bl, pw.Val1, pw.Val2, x0, y0, map.Now) is not null) pw.Val3++;
    }

    // ---- status hooks ----

    public static void StartValues(Unit bl, int type, int val1, ref int val3, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case SorcererSc.PropertyWalk:
                val3 = 0;
                break;
            case SorcererSc.Striking:
                val3 = 6 - val1; // SP a second
                val4 = (int)(tick / 1000);
                tickTime = 1000;
                break;
            case SorcererSc.Warmer:
                val4 = (int)(tick / 3000);
                tick = StatusChange.Infinite;
                tickTime = 3000;
                break;
            case SorcererSc.DeepSleep:
                val4 = (int)(tick / 2000);
                tickTime = 2000;
                break;
            case SorcererSc.Crystalize: // status.cpp:11935-11940
                val4 = (int)Math.Max(1, tick / 1000);
                tickTime = 1000;
                break;
            case SorcererSc.VacuumExtreme:
                // pull at val4 ms when that is before the end; no pull on knockback-immune targets
                if (val4 < tick && !(bl is Mob m && (m.Mode & MobMode.KnockbackImmune) != 0))
                {
                    tickTime = val4;
                    val4 = (int)Math.Min(tick - tickTime, int.MaxValue);
                }
                else val4 = 0;
                break;
            case SorcererSc.FireInsignia or SorcererSc.WaterInsignia or SorcererSc.WindInsignia or SorcererSc.EarthInsignia:
                tickTime = 5000;
                val4 = (int)(tick / tickTime);
                break;
        }
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        var st = Combat.StatusOf(bl);
        switch (e.Type)
        {
            case SorcererSc.Striking: // status.cpp:14678-14685
                if (--e.Val4 >= 0) return StatusChange.Charge(map, bl, 0, e.Val3) ? 1000 : 0;
                return 0;
            case SorcererSc.Warmer: // status.cpp:14687-14701
            {
                var heater = map.Find(e.Val2)?.Sc.Has(SorcererSc.HeaterOption) == true;
                var hp = Combat.MaxHp(bl) * (heater ? 3 : 1) * e.Val1 / 100;
                if (bl.Sc.Has(SorcererSc.Akaitsuki) && hp != 0) hp = -hp;
                if (Combat.Hp(bl) != Combat.MaxHp(bl)) SkillHelpers.Heal(map, bl, hp, 0);
                return 3000;
            }
            case SorcererSc.DeepSleep: // status.cpp:14716-14722
                if (--e.Val4 >= 0)
                {
                    SkillHelpers.Heal(map, bl, Combat.MaxHp(bl) * 3 / 100, bl is Player p ? p.Character.MaxSp * 3 / 100 : 0);
                    return 2000;
                }
                return 0;
            case SorcererSc.Crystalize: // status.cpp:14734-14740
                if (--e.Val4 >= 0)
                    return StatusChange.Charge(map, bl, Combat.MaxHp(bl) * 2 / 100, bl is Player cp ? cp.Character.MaxSp / 100 : 0) ? 1000 : 0;
                return 0;
            case SorcererSc.VacuumExtreme: // status.cpp:14997-15010
                if (e.Val4 > 0)
                {
                    if (!bl.IsWalking)
                    {
                        int x = e.Val3 >> 16, y = e.Val3 & 0xFFFF;
                        var range = map.Data!.Skills.Get(SO_VACUUM_EXTREME)?.GetUnitRange(e.Val1) ?? 0;
                        if (Math.Max(Math.Abs(x - bl.X), Math.Abs(y - bl.Y)) <= range && Knockback.MovePos(map, bl, x, y, false, false))
                            Knockback.Blown(map, bl); // clif_slide + clif_fixpos
                    }
                    var next = e.Val4;
                    e.Val4 = 0;
                    return next;
                }
                return 0;
            case SorcererSc.FireInsignia or SorcererSc.WaterInsignia or SorcererSc.WindInsignia or SorcererSc.EarthInsignia: // status.cpp:15012-15055
            {
                if (--e.Val4 < 0) return 0;
                var (heals, hurts) = e.Type switch
                {
                    SorcererSc.FireInsignia => (EleFire, EleEarth),
                    SorcererSc.WaterInsignia => (EleWater, EleFire),
                    SorcererSc.WindInsignia => (EleWind, EleWater),
                    _ => (EleEarth, EleWind),
                };
                if (st.DefEle == heals) SkillHelpers.Heal(map, bl, Combat.MaxHp(bl) / 100, 0);
                else if (st.DefEle == hurts) Combat.StatusDamage(map, null, bl, Combat.MaxHp(bl) / 100, 0); // status_zap
                return 5000;
            }
        }
        return null;
    }

    /// <summary>status_change_end (status.cpp:13976-13979): Vacuum Extreme leaves a post delay for its group.</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == SorcererSc.VacuumExtreme)
            StatusChange.ScStart2(map, bl, bl, SorcererSc.VacuumExtremePostdelay, 100, e.Val1, e.Val2, UnitSkill.Time2(map, SO_VACUUM_EXTREME, e.Val1));
    }

    // ---- status calc ----

    private static int Insignia(StatusChanges sc, int type) => sc.Get(type)?.Val1 ?? 0;

    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (Insignia(sc, SorcererSc.EarthInsignia) == 2) s.Def += 50; // status.cpp:7784-7785
        if (Insignia(sc, SorcererSc.EarthInsignia) == 3) s.Mdef += 50; // status.cpp:7944-7945
    }

    public static int Watk(StatusChanges sc) =>
        (sc.Get(SorcererSc.Striking)?.Val2 ?? 0) + (Insignia(sc, SorcererSc.FireInsignia) == 2 ? 50 : 0);

    public static int Matk(StatusChanges sc) => Insignia(sc, SorcererSc.FireInsignia) == 3 ? 50 : 0;

    /// <summary>status_calc_watk (status.cpp:7387-7391): any level 2 insignia adds 10 % WATK.</summary>
    public static int WatkRate(StatusChanges sc) =>
        Insignia(sc, SorcererSc.FireInsignia) == 2 || Insignia(sc, SorcererSc.WaterInsignia) == 2 || Insignia(sc, SorcererSc.WindInsignia) == 2
        || Insignia(sc, SorcererSc.EarthInsignia) == 2 ? 10 : 0;

    /// <summary>STATUS_BONUS_FIX: Earth Insignia lv 2 +500 max HP (status.cpp:3170-3171), lv 3 +50 max SP (3334-3335).</summary>
    public static int MaxHpFix(StatusChanges sc) => Insignia(sc, SorcererSc.EarthInsignia) == 2 ? 500 : 0;
    public static int MaxSpFix(StatusChanges sc) => Insignia(sc, SorcererSc.EarthInsignia) == 3 ? 50 : 0;

    /// <summary>status_calc_aspd (RENEWAL_ASPD, status.cpp:8343-8344): Wind Insignia lv 2 +10 %.</summary>
    public static int AspdBonus(StatusChanges sc) => Insignia(sc, SorcererSc.WindInsignia) == 2 ? 10 : 0;

    /// <summary>battle_attr_fix (battle.cpp:603-604): a fire hit ends SC_CRYSTALIZE.</summary>
    public static void ElementHit(Unit? target, int element)
    {
        if (element == EleFire && target is { Map: { } map } && target.Sc.Has(SorcererSc.Crystalize))
            StatusChange.End(map, target, SorcererSc.Crystalize);
    }

    /// <summary>battle_calc_damage (battle.cpp:1762-1766): 1.5x damage in Deep Sleep, which ends it.</summary>
    public static long TargetDamage(Unit target, long damage)
    {
        if (damage == 0 || !target.Sc.Has(SorcererSc.DeepSleep)) return damage;
        damage += damage / 2;
        if (target.Map is { } map) StatusChange.End(map, target, SorcererSc.DeepSleep);
        return damage;
    }

    /// <summary>battle_attr_fix (battle.cpp:650-657, RENEWAL): +50 ratio on wind magic against a Crystalized target.
    /// AttrFix does not know the skill, so MagicAttack adds this part from the pre-element damage.</summary>
    public static long CrystalizeMagic(StatusChanges? tsc, int element, long preAttr) =>
        element == EleWind && tsc is { Empty: false } && tsc.Has(SorcererSc.Crystalize) ? preAttr * 50 / 100 : 0;

    /// <summary>battle_calc_cardfix_debuff (battle.cpp:725-750) for magic: SC_MAGIC_POISON +50, SC_MISTYFROST on water +15,
    /// SC_CLOUD_POISON on poison +5 per level (SC_CLIMAX_* are not ported).</summary>
    public static long CardfixDebuff(StatusChanges? tsc, int rhEle, long damage)
    {
        if (tsc is null || tsc.Empty) return damage;
        var fix = 0;
        if (tsc.Has(WarlockSc.MagicPoison)) fix += 50;
        if (rhEle == EleWater && tsc.Has(WarlockSc.MistyFrost)) fix += 15;
        if (rhEle == ElePoison && tsc.Get(SorcererSc.CloudPoison) is { } cp) fix += 5 * cp.Val1;
        fix += ArchMageSkills.CardfixDebuff(tsc, rhEle); // SC_CLIMAX_BLOOM, SC_CLIMAX_EARTH (battle.cpp:733-740)
        return fix == 0 ? damage : damage - damage * (100 - Math.Max(0, 100 + fix)) / 100; // APPLY_CARDFIX_RE
    }

    /// <summary>status_calc_attack_element (status.cpp:8843-8852): a level 2 insignia endows its element; -1 = none.</summary>
    public static int AttackElement(StatusChanges sc)
    {
        if (Insignia(sc, SorcererSc.WaterInsignia) == 2) return EleWater;
        if (Insignia(sc, SorcererSc.EarthInsignia) == 2) return EleEarth;
        if (Insignia(sc, SorcererSc.FireInsignia) == 2) return EleFire;
        if (Insignia(sc, SorcererSc.WindInsignia) == 2) return EleWind;
        return -1;
    }

    /// <summary>pc_bonus perfect hit (status.cpp:4879-4880): Striking.</summary>
    public static int PerfectHit(Player p) => p.Sc.Has(SorcererSc.Striking) ? 20 + 10 * SkillTree.Check(p, SO_STRIKING) : 0;

    /// <summary>A level 3 insignia raises the offensive magic of its element (battle.cpp:5985-5992).</summary>
    public static int InsigniaMagic(StatusChanges sc, int element) => element switch
    {
        EleFire => Insignia(sc, SorcererSc.FireInsignia),
        EleWater => Insignia(sc, SorcererSc.WaterInsignia),
        EleWind => Insignia(sc, SorcererSc.WindInsignia),
        EleEarth => Insignia(sc, SorcererSc.EarthInsignia),
        _ => 0,
    } == 3 ? 25 : 0;

    /// <summary>battle_attr_fix (battle.cpp:603-675, RENEWAL): the ratio the target's statuses add for this element.</summary>
    public static int AttrRatio(StatusChanges? tsc, int atkElem, bool magic)
    {
        if (tsc is null || tsc.Empty) return 0;
        return atkElem switch
        {
            EleFire when tsc.Has(SorcererSc.EarthInsignia) => 50,
            EleWind => (tsc.Has(SorcererSc.WaterInsignia) ? 50 : 0) + (magic && tsc.Has(SorcererSc.Crystalize) ? 50 : 0),
            EleWater when tsc.Has(SorcererSc.FireInsignia) => 50,
            EleEarth when tsc.Has(SorcererSc.WindInsignia) => 50,
            _ => 0,
        };
    }

    /// <summary>status_check NoMoveCond (status.cpp:5658): Crystalize holds the target.</summary>
    public static bool BlocksMove(Unit u) => u.Sc.Has(SorcererSc.Crystalize);
}
