// Elemental Master skills. Ported from rathena src/map/skills/mage/activityburn.cpp, conflagration.cpp, diamondstorm.cpp,
// elementalbuster.cpp (EM_ELEMENTAL_BUSTER and the five _FIRE .. _POISON hits), elementalveil.cpp, increasingactivity.cpp,
// lightningland.cpp, psychicstream.cpp, summonelementalardor.cpp / diluvio / procella / terremotus / serpens.cpp,
// terradrive.cpp, venomswamp.cpp (commit 1c33058), GPL-3.0, with:
//   status.cpp: EM_MAGIC_BOOK_M (+ magic damage of water, earth, fire, wind, poison with a book, 4790-4796), the
//   SC_SUMMON_ELEMENTAL_* bonuses (+10 % magic damage of the element, 4903-4912), SC_SPELL_ENCHANTING (val2 = 4 * level
//   S.MATK, 12918-12920, 8598-8599).
//   elemental.cpp elemental_create 122-131: EM_ELEMENTAL_SPIRIT_M makes the fourth-job spirits (Diluvio .. Serpens)
//   stronger (in ElementalPort.Roll).
//   skill.cpp: skill_check_condition_castbegin 9028-9033 (no EM_PSYCHIC_STREAM under SC_ENERGYCOAT),
//   skill_unit_onplace_timer 6809-6811 (UNT_LIGHTNING_LAND, UNT_VENOM_SWAMP, UNT_CONFLAGRATION hit from the unit).
// Elsewhere: SC_ELEMENTAL_VEIL hiding (ElementalVeilHide.cs), the SC_FOGWALL miss chance for EM_PSYCHIC_STREAM
// (skill.cpp:4828, ProfessorSkills.FogMiss), the spirits' own EM_EL_* skills (ElementalMasterSpirits.cs).
// skill_dummy2skill_id for the busters (skill.cpp:456-461) is in SkillDummy.cs.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Elemental Master sc_type values (status.hpp).</summary>
public static class ElementalMasterSc
{
    public const int SpellEnchanting = 828, SummonElementalArdor = 829, SummonElementalDiluvio = 830, SummonElementalProcella = 831, SummonElementalTerremotus = 832,
        SummonElementalSerpens = 833, ElementalVeil = 834, EnergyCoat = 49,
        HandicapstateFrostbite = 776, HandicapstateLightningstrike = 778, HandicapstateCrystallization = 779, HandicapstateConflagration = 780,
        HandicapstateDeadlypoison = 782;
}

public static class ElementalMasterSkills
{
    public const int EM_MAGIC_BOOK_M = 5365, EM_SPELL_ENCHANTING = 5366, EM_ACTIVITY_BURN = 5367, EM_INCREASING_ACTIVITY = 5368,
        EM_DIAMOND_STORM = 5369, EM_LIGHTNING_LAND = 5370, EM_VENOM_SWAMP = 5371, EM_CONFLAGRATION = 5372, EM_TERRA_DRIVE = 5373,
        EM_ELEMENTAL_SPIRIT_M = 5374, EM_SUMMON_ELEMENTAL_ARDOR = 5375, EM_SUMMON_ELEMENTAL_DILUVIO = 5376,
        EM_SUMMON_ELEMENTAL_PROCELLA = 5377, EM_SUMMON_ELEMENTAL_TERREMOTUS = 5378, EM_SUMMON_ELEMENTAL_SERPENS = 5379,
        EM_ELEMENTAL_BUSTER = 5380, EM_ELEMENTAL_VEIL = 5381, EM_ELEMENTAL_BUSTER_FIRE = 5389, EM_ELEMENTAL_BUSTER_WATER = 5390,
        EM_ELEMENTAL_BUSTER_WIND = 5391, EM_ELEMENTAL_BUSTER_GROUND = 5392, EM_ELEMENTAL_BUSTER_POISON = 5393,
        EM_PSYCHIC_STREAM = 6517;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(EM_SPELL_ENCHANTING));
        add(new ActivityBurn());
        add(new IncreasingActivity());
        add(new Ground(EM_DIAMOND_STORM, ElementalMasterSc.SummonElementalDiluvio, ElementalMasterSc.HandicapstateFrostbite, 5, big: true));
        add(new Ground(EM_TERRA_DRIVE, ElementalMasterSc.SummonElementalTerremotus, ElementalMasterSc.HandicapstateCrystallization, 5, big: true));
        add(new Ground(EM_LIGHTNING_LAND, ElementalMasterSc.SummonElementalProcella, ElementalMasterSc.HandicapstateLightningstrike, 3, big: false));
        add(new Ground(EM_VENOM_SWAMP, ElementalMasterSc.SummonElementalSerpens, ElementalMasterSc.HandicapstateDeadlypoison, 3, big: false));
        add(new Ground(EM_CONFLAGRATION, ElementalMasterSc.SummonElementalArdor, ElementalMasterSc.HandicapstateConflagration, 3, big: false));
        add(new SummonElemental(EM_SUMMON_ELEMENTAL_ARDOR, ElementalDb.Ardor, ElementalDb.AgniL));
        add(new SummonElemental(EM_SUMMON_ELEMENTAL_DILUVIO, ElementalDb.Diluvio, ElementalDb.AquaL));
        add(new SummonElemental(EM_SUMMON_ELEMENTAL_PROCELLA, ElementalDb.Procella, ElementalDb.VentusL));
        add(new SummonElemental(EM_SUMMON_ELEMENTAL_TERREMOTUS, ElementalDb.Terremotus, ElementalDb.TeraL));
        add(new SummonElemental(EM_SUMMON_ELEMENTAL_SERPENS, ElementalDb.Serpens,
            ElementalDb.AgniL, ElementalDb.AquaL, ElementalDb.VentusL, ElementalDb.TeraL));
        add(new ElementalBuster());
        foreach (var id in new[] { EM_ELEMENTAL_BUSTER_FIRE, EM_ELEMENTAL_BUSTER_WATER, EM_ELEMENTAL_BUSTER_WIND,
                     EM_ELEMENTAL_BUSTER_GROUND, EM_ELEMENTAL_BUSTER_POISON })
            add(new BusterHit(id));
        add(new ElementalVeil());
        add(new PsychicStream());
    }

    private static bool FourthSpirit(Player sd) => sd.Elem is { } ed && ed.Db.Id is >= ElementalDb.Diluvio and <= ElementalDb.Serpens;

    /// <summary>EM_ACTIVITY_BURN: (20 + 10 * level) % to burn a player's AP.</summary>
    public sealed class ActivityBurn() : SkillImpl(EM_ACTIVITY_BURN)
    {
        private static readonly int[] Burn = [20, 30, 50, 60, 70];

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is Player tsd && map.Random.Next(100) < 20 + 10 * lv)
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                ApPort.Zap(tsd, Burn[Math.Clamp(lv, 1, 5) - 1]);
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>EM_INCREASING_ACTIVITY: a player gets 10 * level AP.</summary>
    public sealed class IncreasingActivity() : SkillImpl(EM_INCREASING_ACTIVITY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is Player tsd)
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                ApPort.Heal(tsd, 10 * lv);
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>EM_DIAMOND_STORM / TERRA_DRIVE (big ratios, Dummyskill units) and LIGHTNING_LAND / VENOM_SWAMP /
    /// CONFLAGRATION (their own units, UnitOnPlace): more with the matching fourth-job spirit, a handicap state on a hit.</summary>
    public sealed class Ground(int skillId, int summonSc, int handicap, int rate, bool big) : MageSkills.GroundUnit(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var spl = src.Status.Spl;
            var spirit = src.Unit?.Sc.Has(summonSc) == true;
            if (big) ratio += spirit ? -100 + 8100 + 2700 * lv + 10 * spl : -100 + 600 + 3000 * lv + 7 * spl;
            else
            {
                ratio += -100 + 700 + 1100 * lv + 5 * spl;
                if (spirit) ratio += 200 * lv + 2 * spl;
            }
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, handicap, rate, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    /// <summary>skill_unit_onplace_timer 6809-6811: UNT_LIGHTNING_LAND / UNT_VENOM_SWAMP / UNT_CONFLAGRATION.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId is not (EM_LIGHTNING_LAND or EM_VENOM_SWAMP or EM_CONFLAGRATION)) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    /// <summary>EM_SUMMON_ELEMENTAL_*: turns a level-3 spirit into the fourth-job one and starts the matching status.</summary>
    public sealed class SummonElemental(int skillId, int cls, params int[] from) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is not Player sd) return;
            if (sd.Elem is not { } ed || Array.IndexOf(from, ed.Db.Id) < 0)
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            ElementalPort.Delete(map, ed);
            var time = UnitSkill.Time(map, SkillId, lv);
            if (!ElementalPort.Create(map, sd, cls, time)) UnitSkill.Fail(sd, SkillId);
            else if (map.Data!.Skills.Get(SkillId)?.Sc is { } sc and >= 0) StatusChange.ScStart1(map, src, target, sc, 100, lv, time);
        }
    }

    /// <summary>EM_ELEMENTAL_BUSTER: the hit of the spirit's element on enemies within 6 cells.</summary>
    public sealed class ElementalBuster() : SkillImpl(EM_ELEMENTAL_BUSTER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (!FourthSpirit(sd))
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            var buster = sd.Elem!.Db.Id switch
            {
                ElementalDb.Ardor => EM_ELEMENTAL_BUSTER_FIRE,
                ElementalDb.Diluvio => EM_ELEMENTAL_BUSTER_WATER,
                ElementalDb.Procella => EM_ELEMENTAL_BUSTER_WIND,
                ElementalDb.Terremotus => EM_ELEMENTAL_BUSTER_GROUND,
                _ => EM_ELEMENTAL_BUSTER_POISON,
            };
            UnitSkill.NoDamage(map, src, target, buster, lv);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Level | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, 6, src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, buster, lv, tick, f),
                skillUnits: true);
        }
    }

    public sealed class BusterHit(int skillId) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 550 + 2650 * lv + 10 * src.Status.Spl;
            if (target.Status.Race is RcFormless or RcDragon) ratio += 150 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>EM_ELEMENTAL_VEIL: the status on the caster's fourth-job spirit.</summary>
    public sealed class ElementalVeil() : SkillImpl(EM_ELEMENTAL_VEIL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is not Player sd) return;
            if (FourthSpirit(sd))
                StatusChange.ScStart1(map, src, sd.Elem!, ElementalMasterSc.ElementalVeil, 100, lv, UnitSkill.Time(map, SkillId, lv));
            else UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>EM_PSYCHIC_STREAM: the caster steps next to the target and hits it, then the splash; not under SC_ENERGYCOAT.</summary>
    public sealed class PsychicStream() : SplashSkillImpl(EM_PSYCHIC_STREAM)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => !p.Sc.Has(ElementalMasterSc.EnergyCoat);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1750 + 3850 * lv + 12 * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            var dir = (int)Dir.NorthEast;
            if (target.X != src.X || target.Y != src.Y) dir = SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
            if (Knockback.CheckUnitMovePos(map, 0, src, target.X + PathSearchPort.DirX[dir], target.Y + PathSearchPort.DirY[dir], true, true))
            {
                Knockback.Blown(map, src);
                SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, 0);
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    // ---- hooks (ThirdJobHooks2.cs, ElementalPort.Roll) ----

    /// <summary>status_change_start values (status.cpp:12918-12920).</summary>
    public static void StartValues(int type, int val1, ref int val2)
    {
        if (type == ElementalMasterSc.SpellEnchanting) val2 = 4 * val1;
    }

    /// <summary>status_calc_smatk 8598-8599.</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(ElementalMasterSc.SpellEnchanting) is { } se) s.Smatk = Math.Clamp(s.Smatk + se.Val2, 0, short.MaxValue);
    }

    /// <summary>status_calc_pc: EM_MAGIC_BOOK_M (4790-4796) and the SC_SUMMON_ELEMENTAL_* bonuses (4903-4912).</summary>
    public static void CalcPlayer(Player p, StatusData s)
    {
        var b = s.Bonus;
        if (SkillTree.Check(p, EM_MAGIC_BOOK_M) is var mb and > 0 && s.Weapon == WBook)
            foreach (var e in new[] { EleWater, EleEarth, EleFire, EleWind, ElePoison }) b.MagicAtkEle[e] += mb;
        var sc = p.Sc;
        if (sc.Has(ElementalMasterSc.SummonElementalArdor)) b.MagicAtkEle[EleFire] += 10;
        if (sc.Has(ElementalMasterSc.SummonElementalDiluvio)) b.MagicAtkEle[EleWater] += 10;
        if (sc.Has(ElementalMasterSc.SummonElementalProcella)) b.MagicAtkEle[EleWind] += 10;
        if (sc.Has(ElementalMasterSc.SummonElementalTerremotus)) b.MagicAtkEle[EleEarth] += 10;
        if (sc.Has(ElementalMasterSc.SummonElementalSerpens)) b.MagicAtkEle[ElePoison] += 10;
    }

    /// <summary>The EM_ELEMENTAL_SPIRIT_M part of elemental_create (elemental.cpp:122-131).</summary>
    public static void SpiritMastery(Player sd, int cls, ref int maxHp, ref int maxSp, ref int atk, ref int atk2, ref int matk,
        ref int def, ref int mdef, ref int flee)
    {
        if (SkillTree.Check(sd, EM_ELEMENTAL_SPIRIT_M) is not (var i and > 0) || cls is < ElementalDb.Diluvio or > ElementalDb.Serpens) return;
        maxHp += 10000 + 3000 * i;
        maxSp += 100 * i;
        atk += 100 + 20 * i;
        atk2 += 100 + 20 * i;
        matk += 20 * i;
        def += 20 * i;
        mdef += 4 * i;
        flee += 10 * i;
    }
}
