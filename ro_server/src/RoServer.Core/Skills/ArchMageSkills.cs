// Arch Mage skills. Ported from rathena src/map/skills/mage/astralstrike.cpp, crimsonarrow.cpp, crystalimpact.cpp,
// deadlyprojection.cpp, destructivehurricane.cpp, energyconversion.cpp, floralflareroad.cpp, frozenslash.cpp,
// mysteryillusion.cpp, rainofcrystal.cpp, rockdown.cpp, soulvulcanstrike.cpp, stormcannon.cpp, strantumtremor.cpp,
// tornadostorm.cpp and skill_factory_mage.cpp:157-206 (AG_CLIMAX is a StatusSkillImpl) (commit 1c33058), GPL-3.0, with:
//   skill.cpp skill_unit_onplace_timer 6802-6806 (UNT_RAIN_OF_CRYSTAL, _MYSTERY_ILLUSION, _STRANTUM_TREMOR,
//     _TORNADO_STORM, _FLORAL_FLARE_ROAD: a plain skill_attack from the unit), 7556-7558 (UNT_ASTRAL_STRIKE hits with
//     AG_ASTRAL_STRIKE_ATK);
//   status.cpp status_calc_pc 4888-4895 (SC_DEADLY_DEFEASANCE clears no_magic_damage, SC_CLIMAX_DES_HU wind MATK +30%,
//     SC_CLIMAX_CRYIMP water resistance and MATK +30%), status_calc_matk 7476-7477 (SC_CLIMAX_DES_HU +100),
//     status_calc_def 7840-7841 (SC_CLIMAX_CRYIMP +300), status_calc_mdef 7968-7969 (SC_CLIMAX_CRYIMP +100);
//   violentquake.cpp and allbloom.cpp (the rising rocks and rose buds: one unit per Unit Interval on a random cell of the
//     area, each placed with its delay as skill_unitsetting's flag), skill.cpp skill_unitsetting 6130-6146 (Climax limits,
//     the delay becomes the unit's limit, Rising Rock range 4 under Climax 2), skill_unit_timer_sub 12363-12368,
//     12420-12444 and 12466-12474 (like WZ_METEOR: the effect one interval before expiry with level -1, the hit, then
//     gone; the 700 ms rule is WZ_METEOR's only, in SkillUnits.cs);
//   battle.cpp battle_calc_magic_attack 6118-6162 (pc_skillatk_bonus with the Climax entries,
//     ThirdJobExtras.MagicSkillAtkRate), battle_calc_cardfix_debuff 733-740 (SC_CLIMAX_BLOOM fire +100%,
//     SC_CLIMAX_EARTH earth +100%);
//   crystalimpact.cpp SkillCrystalImpactAttack::getSearchSize / getSplashSearchSize (5x5 under Climax 5).
// skill_magic_reflect's SC_DEADLY_DEFEASANCE check (skill.cpp:2286) is in Battle/MagicReflect.Check; status_isimmune's
// case is in RebellionSkills.StatusIsImmune.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

/// <summary>The Arch Mage sc_type values (status.hpp enum sc_type order).</summary>
public static class ArchMageSc
{
    public const int DeadlyDefeasance = 791, ClimaxDesHu = 792, Climax = 793, ClimaxEarth = 794, ClimaxBloom = 795, ClimaxCryImp = 796;
}

public static class ArchMageSkills
{
    public const int AG_DEADLY_PROJECTION = 5214, AG_DESTRUCTIVE_HURRICANE = 5215, AG_RAIN_OF_CRYSTAL = 5216, AG_MYSTERY_ILLUSION = 5217,
        AG_VIOLENT_QUAKE = 5218, AG_VIOLENT_QUAKE_ATK = 5219, AG_SOUL_VC_STRIKE = 5220, AG_STRANTUM_TREMOR = 5221, AG_ALL_BLOOM = 5222,
        AG_ALL_BLOOM_ATK = 5223, AG_ALL_BLOOM_ATK2 = 5224, AG_CRYSTAL_IMPACT = 5225, AG_CRYSTAL_IMPACT_ATK = 5226, AG_TORNADO_STORM = 5227,
        AG_FLORAL_FLARE_ROAD = 5229, AG_ASTRAL_STRIKE = 5230, AG_ASTRAL_STRIKE_ATK = 5231, AG_CLIMAX = 5232, AG_ROCK_DOWN = 5233,
        AG_STORM_CANNON = 5234, AG_CRIMSON_ARROW = 5235, AG_CRIMSON_ARROW_ATK = 5236, AG_FROZEN_SLASH = 5237,
        AG_DESTRUCTIVE_HURRICANE_CLIMAX = 5306, AG_ENERGY_CONVERSION = 6516;
    private const int RC_UNDEAD = 1, RC_DRAGON = 9, ELE_WATER = 1, ELE_EARTH = 2, ELE_FIRE = 3, ELE_WIND = 4;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(AG_CLIMAX));
        add(new DeadlyProjection());
        add(new AstralStrike());
        add(new Magic(AG_ASTRAL_STRIKE_ATK, (s, t, lv) => 650 * lv + 10 * s.Status.Spl));
        add(new CrimsonArrow(AG_CRIMSON_ARROW));
        add(new CrimsonArrow(AG_STORM_CANNON));
        add(new Splash(AG_CRIMSON_ARROW_ATK, (s, t, lv) => 750 * lv + 5 * s.Status.Spl, divUnderClimax: 0));
        add(new SelfSplash(AG_CRYSTAL_IMPACT, (s, t, lv) => 400 + 1400 * lv + 10 * s.Status.Spl));
        add(new CrystalImpactAttack());
        add(new SelfSplash(AG_DESTRUCTIVE_HURRICANE, (s, t, lv) => 600 + 3250 * lv + 10 * s.Status.Spl));
        add(new Magic(AG_DESTRUCTIVE_HURRICANE_CLIMAX, (s, t, lv) => 12500, noLvlDmod: true)); // destructivehurricane.cpp:75-77
        add(new FrozenSlash());
        add(new Splash(AG_ROCK_DOWN, (s, t, lv) => 1550 * lv + 5 * s.Status.Spl + (ClimaxLv(s) > 0 ? 300 * lv : 0), nodamageFirst: true));
        add(new Splash(AG_SOUL_VC_STRIKE, (s, t, lv) => 50 + 330 * lv + 3 * s.Status.Spl));
        add(new GroundUnit(AG_RAIN_OF_CRYSTAL, (s, t, lv) => 180 + 760 * lv + 5 * s.Status.Spl));
        add(new GroundUnit(AG_MYSTERY_ILLUSION, (s, t, lv) => 950 * lv + 5 * s.Status.Spl));
        add(new GroundUnit(AG_STRANTUM_TREMOR, (s, t, lv) => 100 + 730 * lv + 5 * s.Status.Spl));
        add(new GroundUnit(AG_TORNADO_STORM, (s, t, lv) => 100 + 760 * lv + 5 * s.Status.Spl));
        add(new GroundUnit(AG_FLORAL_FLARE_ROAD, (s, t, lv) => 50 + 740 * lv + 5 * s.Status.Spl));
        add(new Magic(AG_VIOLENT_QUAKE_ATK, (s, t, lv) => 200 + 1200 * lv + 5 * s.Status.Spl));
        add(new Magic(AG_ALL_BLOOM_ATK, (s, t, lv) => 200 + 1200 * lv + 5 * s.Status.Spl));
        add(new Magic(AG_ALL_BLOOM_ATK2, (s, t, lv) => 85000, noLvlDmod: true));
        add(new EnergyConversion());
        add(new FallingUnits(AG_VIOLENT_QUAKE, AG_VIOLENT_QUAKE_ATK));
        add(new FallingUnits(AG_ALL_BLOOM, AG_ALL_BLOOM_ATK));
    }

    /// <summary>The units that fall like WZ_METEOR's (skill_unit_timer_sub 12363-12474).</summary>
    public static bool IsFallingUnit(int skillId) => skillId is AG_VIOLENT_QUAKE_ATK or AG_ALL_BLOOM_ATK or AG_ALL_BLOOM_ATK2;

    /// <summary>skill_unitsetting (skill.cpp:6130-6146): the limit and unit range of these units; null range = the database's.</summary>
    public static int? PlaceLimit(Unit src, int skillId, ref long limit, ref int flag)
    {
        var climax = ClimaxLv(src);
        switch (skillId)
        {
            case AG_VIOLENT_QUAKE:
            case AG_ALL_BLOOM:
                if (climax > 0)
                {
                    if (skillId == AG_ALL_BLOOM && climax == 1) limit /= 2; // the rose garden lasts half as long
                    else if (climax == 4) limit = 3000; // only shown while the status is given
                }
                return null;
            case AG_VIOLENT_QUAKE_ATK:
            case AG_ALL_BLOOM_ATK:
            case AG_ALL_BLOOM_ATK2:
                limit = flag;
                flag = 0;
                return skillId == AG_VIOLENT_QUAKE_ATK && climax == 2 ? 4 : null; // 9x9 rising rocks
        }
        return null;
    }

    /// <summary>battle_calc_magic_attack (battle.cpp:6127-6157): the Climax entries added to the pc_skillatk_bonus ratio.</summary>
    public static int ClimaxSkillAtk(Unit src, int skillId)
    {
        var climax = ClimaxLv(src);
        if (climax == 0) return 0;
        return skillId switch
        {
            AG_DESTRUCTIVE_HURRICANE => climax == 3 ? 150 : climax == 5 ? -20 : 0,
            AG_VIOLENT_QUAKE_ATK => climax == 1 ? -50 : climax == 3 ? 200 : 0,
            AG_ALL_BLOOM_ATK => climax == 3 ? 300 : 0,
            AG_CRYSTAL_IMPACT => climax == 3 ? 50 : climax == 4 ? -50 : 0,
            AG_CRYSTAL_IMPACT_ATK => climax == 4 ? 150 : 0,
            _ => 0,
        };
    }

    /// <summary>battle_calc_cardfix_debuff (battle.cpp:733-740): SC_CLIMAX_BLOOM and SC_CLIMAX_EARTH on the target.</summary>
    public static int CardfixDebuff(Status.StatusChanges tsc, int rhEle) =>
        (rhEle == ELE_FIRE && tsc.Has(ArchMageSc.ClimaxBloom)) || (rhEle == ELE_EARTH && tsc.Has(ArchMageSc.ClimaxEarth)) ? 100 : 0;

    /// <summary>AG_VIOLENT_QUAKE and AG_ALL_BLOOM: the field unit, then rocks / rose buds falling on random cells one interval
    /// apart (two at a time under Climax 1 / 2); under Climax 4 the enemies in the area get the status instead; under
    /// Climax 5 the rocks fall in 7x7 and the garden ends with one AG_ALL_BLOOM_ATK2.</summary>
    public sealed class FallingUnits(int skillId, int atkId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            Status.StatusChange.ScStart1(map, src, target, sk.Sc, 100, lv, sk.GetTime2(lv));
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            var area = sk.GetSplash(lv);
            var unitTime = sk.GetTime(lv);
            var unitInterval = sk.UnitInterval;
            var climax = ClimaxLv(src);
            if (SkillId == AG_VIOLENT_QUAKE && climax == 5) area = 3; // rising rocks in 7x7
            if (SkillId == AG_ALL_BLOOM && climax == 1) { unitTime /= 2; unitInterval /= 2; } // rose buds twice as fast
            if (unitInterval <= 0) return;
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0); // the earthquake / the flower garden
            int i;
            if (climax == 4)
            {
                i = sk.GetSplash(lv);
                SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, flag | SkillFlag.BctEnemy | 1,
                    bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, flag | SkillFlag.BctEnemy | 1));
                return;
            }
            var second = (SkillId == AG_VIOLENT_QUAKE && climax == 1) || (SkillId == AG_ALL_BLOOM && climax == 2);
            for (i = 1; i <= unitTime / unitInterval; i++)
            {
                SkillUnits.Place(map, src, atkId, lv, x - area + map.Random.Next(area * 2 + 1), y - area + map.Random.Next(area * 2 + 1), tick, flag + i * unitInterval);
                if (second)
                    SkillUnits.Place(map, src, atkId, lv, x - area + map.Random.Next(area * 2 + 1), y - area + map.Random.Next(area * 2 + 1), tick, flag + i * unitInterval);
            }
            // one last hit the size of the garden after all the buds burst
            if (SkillId == AG_ALL_BLOOM && climax == 5) SkillUnits.Place(map, src, AG_ALL_BLOOM_ATK2, lv, x, y, tick, flag + i * unitInterval);
        }
    }

    /// <summary>AG_CRYSTAL_IMPACT_ATK: the aftershock; Climax 5 gives it a 5x5 splash.</summary>
    public sealed class CrystalImpactAttack() : Splash(AG_CRYSTAL_IMPACT_ATK, (s, t, lv) => 400 + 1400 * lv + 10 * s.Status.Spl)
    {
        [ThreadStatic] private static Unit? _src;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var prev = _src;
            _src = src;
            try { base.CastEndDamageId(map, src, target, lv, tick, flag); }
            finally { _src = prev; }
        }

        protected override int SearchSize(Data.SkillData sk, int lv) => _src is { } s && ClimaxLv(s) == 5 ? 2 : base.SearchSize(sk, lv);
        protected override int SplashSearchSize(Data.SkillData sk, int lv) => _src is { } s && ClimaxLv(s) == 5 ? 2 : base.SplashSearchSize(sk, lv);
    }

    /// <summary>SC_CLIMAX's level, 0 without it.</summary>
    public static int ClimaxLv(BattleUnit src) => src.Unit?.Sc.Get(ArchMageSc.Climax)?.Val1 ?? 0;
    private static int ClimaxLv(Unit u) => u.Sc.Get(ArchMageSc.Climax)?.Val1 ?? 0;

    private static void Ratio(Func<BattleUnit, BattleUnit, int, int> f, BattleUnit src, BattleUnit target, int lv, ref int ratio, bool lvlDmod = true)
    {
        ratio += -100 + f(src, target, lv);
        if (lvlDmod) RangerSkills.LvlDmod(src, ref ratio, 100);
    }

    /// <summary>A single-target BF_MAGIC skill_attack.</summary>
    public class Magic(int skillId, Func<BattleUnit, BattleUnit, int, int> ratio, bool noLvlDmod = false) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) =>
            Ratio(ratio, src, target, lv, ref r, !noLvlDmod);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
    }

    /// <summary>AG_DEADLY_PROJECTION: SC_DEADLY_DEFEASANCE on the target, then the hit.</summary>
    public sealed class DeadlyProjection() : Magic(AG_DEADLY_PROJECTION, (s, t, lv) => 2800 * lv + 5 * s.Status.Spl)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            Status.StatusChange.ScStart1(map, src, target, ArchMageSc.DeadlyDefeasance, 100, lv, UnitSkill.Time(map, SkillId, lv));
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>AG_ASTRAL_STRIKE: a hit on everyone in the square, then the unit that keeps hitting with _ATK.</summary>
    public sealed class AstralStrike() : Magic(AG_ASTRAL_STRIKE, (s, t, lv) =>
        700 + 2600 * lv + 10 * s.Status.Spl + (t.Race is RC_UNDEAD or RC_DRAGON ? 150 * lv : 0))
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, SkillFlag.BctEnemy,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, flag | SkillFlag.BctEnemy | 1));
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0); // flag |= 1 only keeps the ammo; skill_unitsetting gets 0 (astralstrike.cpp:33-34, rainofcrystal.cpp:21-22 ...)
        }
    }

    /// <summary>AG_CRIMSON_ARROW and AG_STORM_CANNON: a line of hits (skill_eightpath_algorithm: yes); the arrow then
    /// splashes with AG_CRIMSON_ARROW_ATK.</summary>
    public sealed class CrimsonArrow(int skillId) : Magic(skillId, skillId == AG_CRIMSON_ARROW
        ? (s, t, lv) => 400 * lv + 3 * s.Status.Spl
        : (s, t, lv) => 1550 * lv + 5 * s.Status.Spl + (ClimaxLv(s) > 0 ? 300 * lv : 0))
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var s = map.Data!.Skills.Get(SkillId)!;
            SkillAttack.AreaTemp[1] = target.Id;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (SkillAttack.ForEachInDir(map, src.X, src.Y, target.X, target.Y, s.GetSplash(lv), s.GetMaxCount(lv), 0, src, SkillFlag.BctEnemy,
                    t => SkillAttack.Attack(map, SkillAttack.TypeOf(s), src, src, t, SkillId, lv, tick, flag)) == 0)
                SkillAttack.Attack(map, SkillAttack.TypeOf(s), src, src, target, SkillId, lv, tick, flag);
            if (SkillId == AG_CRIMSON_ARROW)
                UnitSkill.CastEndDamageId(map, src, target, AG_CRIMSON_ARROW_ATK, lv, tick, flag | SkillFlag.Level | SkillFlag.Animation);
        }
    }

    /// <summary>A SkillImplRecursiveDamageSplash; Crimson Arrow's splash hits twice under Climax, Crystal Impact under Climax 2.</summary>
    public class Splash(int skillId, Func<BattleUnit, BattleUnit, int, int> ratio, bool nodamageFirst = false, int divUnderClimax = -1) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => Ratio(ratio, src, target, lv, ref r);

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            var climax = ClimaxLv(src);
            if (climax > 0 && (divUnderClimax == 0 || (SkillId == AG_CRYSTAL_IMPACT && climax == 2))) d.Div = 2;
            if (SkillId == AG_DESTRUCTIVE_HURRICANE && climax == 2) d.Blewcount = 2;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (nodamageFirst && (flag & 1) == 0) UnitSkill.NoDamage(map, src, target, SkillId, lv); // splashSearch
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>AG_CRYSTAL_IMPACT and AG_DESTRUCTIVE_HURRICANE: self-cast splashes that Climax changes.</summary>
    public sealed class SelfSplash(int skillId, Func<BattleUnit, BattleUnit, int, int> ratio) : Splash(skillId, ratio)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            if ((flag & 1) != 0) // the Climax 1 buff on the allies hit
            {
                Status.StatusChange.ScStart1(map, src, target, sk.Sc, 100, lv, sk.GetTime2(lv));
                return;
            }
            var climax = ClimaxLv(src);
            var size = sk.GetSplash(lv);
            if (climax == 5) size = SkillId == AG_CRYSTAL_IMPACT ? 7 : 9; // 15x15 / 19x19
            SkillAttack.AreaTemp[1] = 0;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (SkillId == AG_CRYSTAL_IMPACT && climax == 1)
            {
                SkillAttack.ForEachInRange(map, target, size, src, SkillFlag.BctParty | SkillFlag.BctSelf,
                    bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, flag | SkillFlag.Splash | 1));
                return;
            }
            if (SkillId == AG_DESTRUCTIVE_HURRICANE && climax == 4)
            {
                Status.StatusChange.ScStart1(map, src, target, sk.Sc, 100, lv, sk.GetTime2(lv));
                return;
            }
            if (SkillId == AG_DESTRUCTIVE_HURRICANE && climax == 1) UnitSkill.NoDamage(map, src, target, AG_DESTRUCTIVE_HURRICANE_CLIMAX, lv);
            SkillAttack.ForEachInRange(map, target, size, src, SkillFlag.BctEnemy,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1));
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (SkillId == AG_CRYSTAL_IMPACT) UnitSkill.CastEndDamageId(map, src, target, AG_CRYSTAL_IMPACT_ATK, lv, tick, SkillFlag.Level);
            else if (ClimaxLv(src) == 1)
                UnitSkill.CastEndDamageId(map, src, target, AG_DESTRUCTIVE_HURRICANE_CLIMAX, lv, tick, SkillFlag.Level | SkillFlag.Animation);
        }
    }

    /// <summary>AG_FROZEN_SLASH: a self-cast splash; Climax adds 150 + 350 per level.</summary>
    public sealed class FrozenSlash() : Splash(AG_FROZEN_SLASH, (s, t, lv) => 450 + 950 * lv + 5 * s.Status.Spl + (ClimaxLv(s) > 0 ? 150 + 350 * lv : 0))
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>The ground skills that only place their unit (skill_unitsetting with flag 0; flag 1 would pick the AlternateId).</summary>
    public sealed class GroundUnit(int skillId, Func<BattleUnit, BattleUnit, int, int> ratio) : Magic(skillId, ratio)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0); // flag |= 1 only keeps the ammo; skill_unitsetting gets 0 (astralstrike.cpp:33-34, rainofcrystal.cpp:21-22 ...)
    }

    /// <summary>AG_ENERGY_CONVERSION: SP back, unless the SP is full.</summary>
    public sealed class EnergyConversion() : SkillImpl(AG_ENERGY_CONVERSION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // energyconversion.cpp:15-19: status_get_sp == status_get_max_sp fails with USESKILL_FAIL (10)
            // (only players keep SP here; a monster caster is not checked)
            if (src is Player sd && sd.Character.Sp == sd.Character.MaxSp)
            {
                UnitSkill.Fail(sd, SkillId, (SkillFail)10);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillHelpers.Heal(map, target, 0, lv * (lv + 1) / 2 * 80);
        }
    }

    /// <summary>skill_unit_onplace_timer for the Arch Mage units (skill.cpp:6802-6806, 7556-7558). True when handled.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        var id = g.SkillId switch
        {
            AG_RAIN_OF_CRYSTAL or AG_MYSTERY_ILLUSION or AG_STRANTUM_TREMOR or AG_TORNADO_STORM or AG_FLORAL_FLARE_ROAD => g.SkillId,
            AG_ASTRAL_STRIKE => AG_ASTRAL_STRIKE_ATK,
            _ => 0,
        };
        if (id == 0) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, id, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    /// <summary>status_calc_pc (status.cpp:4888-4895): SC_DEADLY_DEFEASANCE and the Climax element bonuses.</summary>
    public static void PcBonus(Status.StatusChanges sc, Data.BonusState b)
    {
        if (sc.Has(ArchMageSc.DeadlyDefeasance)) b.NoMagicDamage = 0; // special_state.no_magic_damage (status.cpp:4888-4889)
        if (sc.Has(ArchMageSc.ClimaxDesHu)) b.MagicAtkEle[ELE_WIND] += 30;
        if (sc.Has(ArchMageSc.ClimaxCryImp))
        {
            b.SubEle[ELE_WATER] += 30;
            b.MagicAtkEle[ELE_WATER] += 30;
        }
    }

    /// <summary>status_calc_matk (status.cpp:7476-7477).</summary>
    public static int Matk(Status.StatusChanges sc) => sc.Has(ArchMageSc.ClimaxDesHu) ? 100 : 0;

    /// <summary>status_calc_def / status_calc_mdef (status.cpp:7840-7841, 7968-7969).</summary>
    public static void Derived(Status.StatusChanges sc, Data.StatusData s)
    {
        if (!sc.Has(ArchMageSc.ClimaxCryImp)) return;
        s.Def += 300;
        s.Mdef += 100;
    }
}
