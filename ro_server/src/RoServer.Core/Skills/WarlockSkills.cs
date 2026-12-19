// Warlock skills. Ported from rathena src/map/skills/mage/soulexpansion.cpp, jackfrost.cpp, frostymisty.cpp,
// crimsonrock.cpp, hellinferno.cpp, drainlife.cpp, chainlightning.cpp, siennaexecrate.cpp, whiteimprison.cpp, stasis.cpp,
// tetravortex.cpp, summonfireball.cpp, summonlightningball.cpp, summonwaterball.cpp, summonstone.cpp, release.cpp and
// skill_factory_mage.cpp:417-478 (WL_MARSHOFABYSS, WL_RECOGNIZEDSPELL, WL_TELEKINESIS_INTENSE are StatusSkillImpl)
// (commit 1c33058), GPL-3.0, with:
//   skill.cpp skill_timerskill 3704-3720 (Chain Lightning / Tetra Vortex go on after the caster dies) and 3807-3855
//   (WL_CHAINLIGHTNING_ATK bounces, WL_TETRAVORTEX_* hits and the final status); skill_attack 3021-3026 (packets);
//   status.cpp: SC_WHITEIMPRISON 11898-11902 and its end damage 13827-13834, SC_MARSHOFABYSS 11903-11909 / 6862-6863 /
//   7088-7089 / 8108-8109, SC_SPHERE_1..5 11914-11924 and their SP drain 14618-14628, SC_MAGIC_POISON 12558-12560;
//   SC_MARSHOFABYSS / SC_STASIS tick_def2 9790-9797.
// Spell books: readingspellbook.cpp, release.cpp (level 1), skill.cpp skill_spellbook 13693-13741, db/re/spellbook_db.yml
//   (Data/SpellbookDb.cs), status.cpp SC_FREEZE_SP 11910-11913 and its SP drain 14631-14639. comet.cpp (the unit is a
//   UNT_DUMMYSKILL, skill_unitsetting 6046-6050 only keeps comet_x for NC_MAGICDECOY), earthstrain.cpp with
//   skill_timerskill 3930-3932 (positional) and the layout of skill_init_unit_layout 14365-14389, UNT_EARTHSTRAIN in
//   skill_unit_onplace_timer 6791 (a plain skill_attack). WL_RADIUS: skill_get_range2 350-353 (AlterRangeRadius) and
//   skill_vfcastfix 10345-10346. Stasis: status_check_skilluse 2181 with skill_block_check 14600-14603.
// Coverage: WL_SOULEXPANSION, WL_JACKFROST, WL_FROSTMISTY, WL_CRIMSONROCK, WL_HELLINFERNO, WL_DRAINLIFE,
// WL_CHAINLIGHTNING(_ATK), WL_SIENNAEXECRATE, WL_WHITEIMPRISON, WL_STASIS, WL_MARSHOFABYSS,
// WL_RECOGNIZEDSPELL, WL_TELEKINESIS_INTENSE, WL_SUMMONFB / BL / WB / STONE, WL_SUMMON_ATK_*, WL_TETRAVORTEX(_*),
// WL_RELEASE (level 1 the spell books, level 2 the spheres), WL_READING_SB(_READING), WL_FREEZE_SP, WL_COMET,
// WL_EARTHSTRAIN, WL_RADIUS.
// Also: SC_RECOGNIZEDSPELL's min MATK = max MATK for players (status.cpp:6321-6323, StatusCalcPort); White Imprison's
// damage rules in battle_status_block_damage (battle.cpp:1489-1502, WhiteImprisonBlock via StatusDamage.Block);
// SC_MAGIC_POISON's +50% on weapon hits (battle.cpp:1155-1160, WeaponAttack.CardFix; the magic side is
// SorcererSkills.CardfixDebuff).
// SC_RECOGNIZEDSPELL's SP cost (skill.cpp:9805-9806), heal min = max (718-719), homunculus MATK
// (status.cpp:6259-6261); SC_TELEKINESIS_INTENSE's ghost SP cut, cast time cut and attr_fix (skill.cpp:9809-9810,
// 10338-10339, battle.cpp:554-563); monster Tetra Vortex lv 6-10 (tetravortex.cpp:25-28).
// Left out: SC_RECOGNIZEDSPELL on monsters (ApplyMob never recomputes a monster's MATK; FAW and guardian stats are
// written straight into md.Status), Comet's UF_PATHCHECK on targets (units hit everything in range), the reflect skip on an imprisoned target
// (battle.cpp:6810), Frost Misty's walk path wall check (line of sight is used).
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;

namespace RoServer.Core.Skills;

/// <summary>The Warlock sc_type values (status.hpp).</summary>
public static class WarlockSc
{
    public const int WhiteImprison = 333, MarshOfAbyss = 334, RecognizedSpell = 335, Stasis = 336, Sphere1 = 337, Sphere5 = 341,
        FreezeSp = 343, TelekinesisIntense = 563, MistyFrost = 746, MagicPoison = 747, ReadingSb = 342,
        Spellbook1 = 519, MaxSpellbook = 525;
}

public static class WarlockSkills
{
    public const int WL_WHITEIMPRISON = 2201, WL_SOULEXPANSION = 2202, WL_FROSTMISTY = 2203, WL_JACKFROST = 2204, WL_MARSHOFABYSS = 2205,
        WL_RECOGNIZEDSPELL = 2206, WL_SIENNAEXECRATE = 2207, WL_STASIS = 2209, WL_DRAINLIFE = 2210, WL_CRIMSONROCK = 2211,
        WL_HELLINFERNO = 2212, WL_COMET = 2213, WL_CHAINLIGHTNING = 2214, WL_CHAINLIGHTNING_ATK = 2215, WL_TETRAVORTEX = 2217,
        WL_TETRAVORTEX_FIRE = 2218, WL_TETRAVORTEX_WATER = 2219, WL_TETRAVORTEX_WIND = 2220, WL_TETRAVORTEX_GROUND = 2221,
        WL_SUMMONFB = 2222, WL_SUMMONBL = 2223, WL_SUMMONWB = 2224, WL_SUMMON_ATK_FIRE = 2225, WL_SUMMON_ATK_WIND = 2226,
        WL_SUMMON_ATK_WATER = 2227, WL_SUMMON_ATK_GROUND = 2228, WL_SUMMONSTONE = 2229, WL_RELEASE = 2230,
        WL_TELEKINESIS_INTENSE = 5012, WL_RADIUS = 2208, WL_EARTHSTRAIN = 2216, WL_READING_SB = 2231, WL_FREEZE_SP = 2232,
        WL_READING_SB_READING = 5078;
    /// <summary>UNT_EARTHSTRAIN (skill.hpp e_skill_unit_id).</summary>
    public const int UntEarthStrain = 203;
    /// <summary>ITEMID_WL_MB_SG (itemdb.hpp): the first spell book; WL_READING_SB_READING level n reads book n.</summary>
    public const int ItemIdWlMbSg = 100065;
    /// <summary>e_wl_spheres (skill.hpp:2819-2824).</summary>
    public const int WlsFire = 0x44, WlsWind = 0x45, WlsWater = 0x46, WlsStone = 0x47;
    private const int FailSummon = 19, FailToTarget = 11;
    // e_useskill_fail (clif.hpp:458-461)
    private const int FailSpellbookSleep = 52, FailPreservationPoint = 53, FailSpellbookReading = 54;

    public static void Register(Action<SkillImpl> add)
    {
        add(new Ratio(WL_SOULEXPANSION, (s, _, lv, _) => -100 + 1000 + lv * 200 + s.Status.Int));
        add(new Ratio(WL_JACKFROST, (_, t, lv, _) => t.Unit?.Sc.Has(WarlockSc.MistyFrost) == true ? -100 + 1200 + 600 * lv : -100 + 1000 + 300 * lv));
        add(new Ratio(WL_CRIMSONROCK, (_, _, lv, _) => -100 + 700 + 600 * lv));
        add(new FrostMisty());
        add(new HellInferno());
        add(new DrainLife());
        add(new ChainLightning());
        add(new ChainLightningAttack());
        add(new SiennaExecrate());
        add(new WhiteImprison());
        add(new Stasis());
        add(new StatusSkillImpl(WL_MARSHOFABYSS));
        add(new StatusSkillImpl(WL_RECOGNIZEDSPELL));
        add(new StatusSkillImpl(WL_TELEKINESIS_INTENSE));
        add(new Summon(WL_SUMMONFB, WlsFire));
        add(new Summon(WL_SUMMONBL, WlsWind));
        add(new Summon(WL_SUMMONWB, WlsWater));
        add(new Summon(WL_SUMMONSTONE, WlsStone));
        foreach (var id in new[] { WL_SUMMON_ATK_FIRE, WL_SUMMON_ATK_WIND, WL_SUMMON_ATK_WATER, WL_SUMMON_ATK_GROUND })
            add(new SummonAttack(id));
        add(new TetraVortex());
        foreach (var id in new[] { WL_TETRAVORTEX_FIRE, WL_TETRAVORTEX_WATER, WL_TETRAVORTEX_WIND, WL_TETRAVORTEX_GROUND })
            add(new TetraVortexElement(id));
        add(new Release());
        add(new ReadingSpellbook());
        add(new Comet());
        add(new EarthStrain());
    }

    private static int JobLevel(Unit u) => u is Player p ? p.Character.JobLevel : 50;

    /// <summary>A SkillImplRecursiveDamageSplash with a ratio formula and RE_LVL_DMOD(100).</summary>
    public sealed class Ratio(int skillId, Func<BattleUnit, BattleUnit, int, int, int> add) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += add(src, target, lv, mflag);
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class FrostMisty() : SkillImpl(WL_FROSTMISTY)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 + 100 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // causes Freezing status through walls
            StatusChange.ScStart1(map, src, target, RangerSc.Freezing, 25 + 5 * lv, lv, UnitSkill.Time(map, SkillId, lv));
            StatusChange.ScStart1(map, src, target, WarlockSc.MistyFrost, 100, lv, UnitSkill.Time2(map, SkillId, lv));
            // doesn't deal damage through non-shootable walls
            if (map.Data!.Battle.Get("skill_wall_check", 1) == 0 || Combat.PathSearchLong(map.Cells, src.X, src.Y, target.X, target.Y))
                SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag | SkillFlag.Animation);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, f, t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f),
                skillUnits: true);
        }
    }

    /// <summary>WL_HELLINFERNO: a fire hit, then 300 ms later a dark hit (mflag 2) of 3 hits.</summary>
    public sealed class HellInferno() : SkillImpl(WL_HELLINFERNO)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if ((d.MiscFlag & 2) != 0) d.Div = -3; // ELE_DARK
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 400 * lv;
            if ((mflag & 2) != 0) ratio += 200 * lv; // ELE_DARK
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
                SkillTimers.Add(map, src, tick + 300, target.Id, 0, 0, SkillId, lv, (int)BattleFlagType.Magic, flag | 2);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f));
        }
    }

    /// <summary>modifyElement: Hell Inferno's second hit is dark.</summary>
    public static int Element(int skillId, int mflag, int ele) => skillId == WL_HELLINFERNO && (mflag & 2) != 0 ? EleDark : ele;

    public sealed class DrainLife() : SkillImpl(WL_DRAINLIFE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 * lv + src.Status.Int;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var heal = (int)Math.Min(SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag), int.MaxValue);
            var rate = 70 + 5 * lv;
            heal = (int)((long)heal * (5 + 5 * lv) / 100);
            if (heal > 0 && map.Random.Next(100) < rate)
            {
                SkillHelpers.Heal(map, src, heal, 0);
                UnitSkill.NoDamage(map, null, src, SkillIds.AL_HEAL, heal);
            }
        }
    }

    public sealed class ChainLightning() : SkillImpl(WL_CHAINLIGHTNING)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillTimers.Add(map, src, tick + Combat.StatusOf(src).Amotion, target.Id, 0, 0, WL_CHAINLIGHTNING_ATK, lv, 0, 0);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            CastEndDamageId(map, src, target, lv, tick, flag);
    }

    public sealed class ChainLightningAttack() : SkillImpl(WL_CHAINLIGHTNING_ATK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 400 + 100 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (mflag > 0) ratio += 100 * mflag;
        }
    }

    public sealed class SiennaExecrate() : SkillImpl(WL_SIENNAEXECRATE)
    {
        [ThreadStatic] private static int _first;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                if (target.Id == _first) return; // already worked on this target
                StatusChange.StartStoneWait(map, src, target, 100, lv, src.Id, UnitSkill.Time2(map, SkillId, lv), UnitSkill.Time(map, SkillId, lv));
                return;
            }
            var rate = 45 + 5 * lv + JobLevel(src) / 4;
            if (map.Random.Next(100) < rate)
            {
                if (StatusChange.StartStoneWait(map, src, target, 100, lv, src.Id, UnitSkill.Time2(map, SkillId, lv), UnitSkill.Time(map, SkillId, lv)))
                {
                    UnitSkill.NoDamage(map, src, target, SkillId, lv);
                    _first = target.Id;
                    var f = flag | SkillFlag.BctEnemy | 1;
                    SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                        t => UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f));
                    _first = 0;
                }
                // doesn't send a failure packet if it fails on defense
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    public sealed class WhiteImprison() : SkillImpl(WL_WHITEIMPRISON)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            if ((src == target || SkillAttack.CheckTarget(src, target, SkillFlag.BctEnemy)) && target is not Mob { Data.Class: Data.MobClass.Boss })
            {
                var rate = JobLevel(src) / 4;
                if (src == target) rate = 100; // on self, 100 %
                else if (target is Player) rate += 20 + 10 * lv; // on players
                else rate += 40 + 10 * lv; // on monsters
                if (sd is not null) UnitSkill.BlockStart(sd, SkillId, 4000, tick);
                if (!target.Sc.Has(WarlockSc.WhiteImprison))
                {
                    var time = src == target ? 5000 : target is Player ? UnitSkill.Time(map, SkillId, lv) : UnitSkill.Time2(map, SkillId, lv);
                    var ok = StatusChange.ScStart2(map, src, target, WarlockSc.WhiteImprison, rate, lv, src.Id, time);
                    UnitSkill.NoDamage(map, src, target, SkillId, lv, ok);
                    if (sd is not null && !ok) UnitSkill.Fail(sd, SkillId);
                }
            }
            else if (sd is not null) UnitSkill.Fail(sd, SkillId, (SkillFail)FailToTarget);
        }
    }

    public sealed class Stasis() : SkillImpl(WL_STASIS)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                StatusChange.ScStart1(map, src, target, WarlockSc.Stasis, 100, lv, UnitSkill.Time(map, SkillId, lv));
                return;
            }
            var vs = map.World is { } w && WoeBattle.FlagVs(w, map.Name);
            var f = (vs ? SkillFlag.BctAll : SkillFlag.BctEnemy | SkillFlag.BctSelf) | flag | 1;
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                t => UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, f));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>WL_SUMMONFB / BL / WB / STONE: level 1 takes a free sphere, level 2 turns all five into this element.</summary>
    public sealed class Summon(int skillId, int element) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var time = UnitSkill.Time(map, SkillId, lv);
            if (lv == 1)
            {
                var sphere = -1;
                for (var i = WarlockSc.Sphere1; i <= WarlockSc.Sphere5; i++)
                    if (!src.Sc.Has(i)) { sphere = i; break; } // take the free SC
                if (sphere < 0)
                {
                    if (src is Player sd) UnitSkill.Fail(sd, SkillId, (SkillFail)FailSummon); // no free slot
                    return;
                }
                StatusChange.ScStart2(map, src, src, sphere, 100, element, lv, time);
            }
            else
                for (var i = WarlockSc.Sphere1; i <= WarlockSc.Sphere5; i++)
                {
                    StatusChange.End(map, src, i); // removes the previous type
                    StatusChange.ScStart2(map, src, src, i, 100, element, lv, time);
                }
            UnitSkill.NoDamage(map, src, target, SkillId, 0, false);
        }
    }

    public sealed class SummonAttack(int skillId) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 200;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>WL_TETRAVORTEX: each sphere (last first) becomes a hit 200 ms apart.</summary>
    /// <summary>skill_get_requirement: SC_RECOGNIZEDSPELL adds a quarter (skill.cpp:9805-9806).</summary>
    public static int RecognizedSpellSp(StatusChanges sc, int sp) => sc.Has(WarlockSc.RecognizedSpell) ? sp + sp / 4 : sp;

    /// <summary>skill_get_requirement: SC_TELEKINESIS_INTENSE cuts val2 % off ghost skills (skill.cpp:9809-9810).</summary>
    public static int TelekinesisSp(StatusChanges sc, int element, int sp) =>
        element == EleGhost && sc.Get(WarlockSc.TelekinesisIntense) is { } ti ? sp - sp * ti.Val2 / 100 : sp;

    /// <summary>skill_vfcastfix: SC_TELEKINESIS_INTENSE's VARCAST_REDUCTION(val2) on every skill (skill.cpp:10338-10339).</summary>
    public static int TelekinesisCast(StatusChanges sc) => sc.Get(WarlockSc.TelekinesisIntense)?.Val2 ?? 0;

    /// <summary>
    /// battle_attr_fix: a ghost attack under the caster's SC_TELEKINESIS_INTENSE applies the element table first, then the
    /// ratio restarts at 100 + val3 % (battle.cpp:554-563). Returns the new ratio and changes the damage.
    /// </summary>
    public static int TelekinesisAttr(StatusChanges? srcSc, int atkElem, ref long damage, int ratio)
    {
        if (atkElem != EleGhost || srcSc?.Get(WarlockSc.TelekinesisIntense) is not { } ti) return ratio;
        damage -= damage * (100 - ratio) / 100;
        return 100 + 100 * ti.Val3 / 100;
    }

    public sealed class TetraVortex() : SkillImpl(WL_TETRAVORTEX)
    {
        private static readonly (int Skill, int Mask)[] MobOrder =
            [(WL_TETRAVORTEX_FIRE, 1), (WL_TETRAVORTEX_WIND, 4), (WL_TETRAVORTEX_WATER, 2), (WL_TETRAVORTEX_GROUND, 8)];

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player)
            {
                // monster usage
                for (var i = 0; i < MobOrder.Length; i++)
                {
                    if (lv > 5) Splash(map, src, target, MobOrder[i].Skill, lv, tick, flag, i, MobOrder[i].Mask);
                    else SkillTimers.Add(map, src, tick + i * 200, target.Id, MobOrder[i].Mask, 0, MobOrder[i].Skill, lv, i, flag);
                }
                return;
            }
            // with 5 spheres, the last one (in reverse order) goes and only 4 act (official behaviour)
            if (src.Sc.Has(WarlockSc.Sphere5)) StatusChange.End(map, src, WarlockSc.Sphere1);
            var k = 0;
            for (var i = WarlockSc.Sphere5; i >= WarlockSc.Sphere1; i--)
            {
                if (src.Sc.Get(i) is not { } sce) continue;
                var (sub, bit) = sce.Val1 switch
                {
                    WlsFire => (WL_TETRAVORTEX_FIRE, 1),
                    WlsWind => (WL_TETRAVORTEX_WIND, 4),
                    WlsWater => (WL_TETRAVORTEX_WATER, 2),
                    WlsStone => (WL_TETRAVORTEX_GROUND, 8),
                    _ => (0, 0),
                };
                k |= bit;
                var order = Math.Abs(i - WarlockSc.Sphere5);
                if (sub != 0)
                {
                    if (lv > 5) Splash(map, src, target, sub, lv, tick, flag, order, k);
                    else SkillTimers.Add(map, src, tick + order * 200, target.Id, k, 0, sub, lv, order, flag);
                }
                StatusChange.End(map, src, i);
            }
        }

        /// <summary>Level 6-10: every enemy in the splash gets the element's castend, which queues its own hit
        /// (tetravortex.cpp:25-28, 64-67).</summary>
        private static void Splash(MapInstance map, Unit src, Unit target, int sub, int lv, long tick, int flag, int order, int mask)
        {
            SkillAttack.AreaTemp[0] = order;
            SkillAttack.AreaTemp[1] = mask;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(WL_TETRAVORTEX)!.GetSplash(lv), src, flag | SkillFlag.BctEnemy,
                bl => UnitSkill.CastEndDamageId(map, src, bl, sub, lv, tick, flag | SkillFlag.BctEnemy));
        }
    }

    public sealed class TetraVortexElement(int skillId) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += -100 + 800 + 400 * lv;

        /// <summary>WL_TETRAVORTEX_* castend (only reached by the level 6-10 splash): one hit after skill_area_temp[0] * 200 ms,
        /// type 0 so no final status (tetravortex.cpp:84-86, 97-99, 110-112, 123-125).</summary>
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillTimers.Add(map, src, tick + SkillAttack.AreaTemp[0] * 200, target.Id, SkillAttack.AreaTemp[1], 0, SkillId, lv, 0, flag);
    }

    /// <summary>WL_RELEASE level 2: every sphere becomes its WL_SUMMON_ATK_* hit, one attack delay apart.</summary>
    public sealed class Release() : SkillImpl(WL_RELEASE)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (lv == 1)
            {
                ReleaseSpellbook(map, sd, target, tick);
                return;
            }
            var adelay = Combat.StatusOf(src).Adelay;
            for (var i = WarlockSc.Sphere5; i >= WarlockSc.Sphere1; i--)
            {
                if (src.Sc.Get(i) is not { } sce) continue;
                // WL_SUMMON_ATK_FIRE, WL_SUMMON_ATK_WIND, WL_SUMMON_ATK_WATER, WL_SUMMON_ATK_GROUND
                var skele = WL_RELEASE - 5 + sce.Val1 - WlsFire;
                SkillTimers.Add(map, src, tick + (long)adelay * Math.Abs(i - WarlockSc.Sphere1), target.Id, 0, 0, skele, sce.Val2,
                    (int)BattleFlagType.Magic, flag | SkillFlag.Level);
                StatusChange.End(map, src, i); // eliminate the ball
            }
            UnitSkill.NoDamage(map, src, target, SkillId, 0);
        }
    }

    /// <summary>skill_timerskill for the Warlock entries: true when handled (also when the caster is dead).</summary>
    public static bool TimerSkill(MapInstance map, Unit src, Unit target, SkillTimers.Entry skl, long tick)
    {
        switch (skl.SkillId)
        {
            case WL_CHAINLIGHTNING_ATK:
            {
                if (src.IsDead && src is not Player) return true;
                if (target.IsDead) return true;
                skl.Type++;
                // hit a lightning on the current target (start with mflag = 9 - type = 8)
                SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, skl.SkillId, skl.SkillLv, tick, 9 - skl.Type);
                if (skl.Type < 4 + skl.SkillLv) // remaining chains
                {
                    // after 1 hit, search for other targets in 7x7 range around the current target
                    Unit? nbl = null;
                    SkillAttack.ForEachInRange(map, target, 3, src, SkillFlag.BctEnemy, u => { if (nbl is null && u != target) nbl = u; });
                    // the skill hits at least 4 times; after that, the next hit must bounce to a new target
                    if (nbl is null && skl.Type > 3) return true;
                    SkillTimers.Add(map, src, tick + 650, (nbl ?? target).Id, 0, 0, WL_CHAINLIGHTNING_ATK, skl.SkillLv, skl.Type, 0);
                }
                return true;
            }
            case WL_TETRAVORTEX_FIRE or WL_TETRAVORTEX_WATER or WL_TETRAVORTEX_WIND or WL_TETRAVORTEX_GROUND:
            {
                if (src.IsDead && src is not Player) return true;
                if (target.IsDead) return true;
                UnitSkill.NoDamage(map, src, target, skl.SkillId, skl.SkillLv);
                SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, skl.SkillId, skl.SkillLv, tick,
                    skl.Flag | SkillFlag.Level | SkillFlag.Animation);
                if (skl.Type >= 3 && !target.IsDead) // final hit: final status effect
                {
                    int[] effects = [RangerSc.Burning, RangerSc.Freezing, Sc.Bleeding, Sc.Stun];
                    var apply = new List<int>();
                    for (int i = 1, k = 0; i <= 8; i += i, k++)
                        if ((skl.X & i) != 0) apply.Add(effects[k]);
                    if (apply.Count > 0)
                    {
                        var e = apply[map.Random.Next(apply.Count)];
                        StatusChange.ScStart1(map, src, target, e, 100, skl.SkillLv,
                            e == RangerSc.Burning ? 18000 : e == RangerSc.Freezing ? 27000 : e == Sc.Bleeding ? 108000 : 4500);
                    }
                }
                return true;
            }
        }
        return false;
    }

    /// <summary>WL_READING_SB_READING (the spell book items' itemskill): seal the book's spell.</summary>
    public sealed class ReadingSpellbook() : SkillImpl(WL_READING_SB_READING)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (SkillTree.Check(sd, WL_READING_SB) == 0 || lv < 1 || lv > 10)
            {
                UnitSkill.Fail(sd, SkillId, (SkillFail)FailSpellbookReading);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            Spellbook(map, sd, ItemIdWlMbSg + lv - 1);
        }
    }

    /// <summary>skill_spellbook: preserve the book's spell in a free SC_SPELLBOOK slot (SC_MAXSPELLBOOK first).</summary>
    public static void Spellbook(MapInstance map, Player sd, int nameid)
    {
        var data = map.Data!;
        if (data.Spellbook.Count == 0) return;
        var sc = sd.Sc;
        for (var i = WarlockSc.Spellbook1; i <= WarlockSc.MaxSpellbook; i++)
        {
            if (!sc.Has(i)) break;
            if (i == WarlockSc.MaxSpellbook)
            {
                UnitSkill.Fail(sd, WL_READING_SB, (SkillFail)FailSpellbookReading);
                return;
            }
        }
        if (data.Spellbook.FindBook(data.Items, nameid) is not { } spell) return;
        int skillId = spell.SkillId, skillLv = SkillTree.Check(sd, skillId);
        if (skillLv == 0) // caster hasn't learned the skill
        {
            StatusChange.ScStart1(map, sd, sd, Sc.Sleep, 100, 1, UnitSkill.Time(map, WL_READING_SB, SkillTree.Check(sd, WL_READING_SB)));
            UnitSkill.Fail(sd, WL_READING_SB, (SkillFail)FailSpellbookSleep);
            return;
        }
        var points = spell.Points;
        if (sc.Get(WarlockSc.FreezeSp) is { } fsp)
        {
            if (fsp.Val2 + points > 8 * SkillTree.Check(sd, WL_FREEZE_SP) + sd.Status.Int / 10 + sd.Character.BaseLevel / 10)
            {
                UnitSkill.Fail(sd, WL_READING_SB, (SkillFail)FailPreservationPoint);
                return;
            }
            for (var i = WarlockSc.MaxSpellbook; i >= WarlockSc.Spellbook1; i--) // this is how official saves spellbook [malufett]
                if (!sc.Has(i))
                {
                    fsp.Val2 += points; // increase points
                    StatusChange.ScStart4(map, sd, sd, i, 100, skillId, skillLv, points, 0, StatusChange.Infinite);
                    break;
                }
        }
        else
        {
            StatusChange.ScStart2(map, sd, sd, WarlockSc.FreezeSp, 100, 0, points, StatusChange.Infinite);
            StatusChange.ScStart4(map, sd, sd, WarlockSc.MaxSpellbook, 100, skillId, skillLv, points, 0, StatusChange.Infinite);
        }
        // Reading Spell Book SP cost same as the sealed spell
        if (data.Skills.Get(skillId) is { } sk)
            StatusChange.Charge(map, sd, 0, Math.Min(sk.Require.Sp[Math.Clamp(skillLv, 1, Data.SkillData.MaxSkillLevel) - 1], sd.Character.Sp)); // status_zap
    }

    /// <summary>WL_RELEASE level 1: cast the last preserved spell (release.cpp:30-81).</summary>
    private static void ReleaseSpellbook(MapInstance map, Player sd, Unit target, long tick)
    {
        var sc = sd.Sc;
        if (sc.Get(WarlockSc.FreezeSp) is not { } fsp) return;
        var i = WarlockSc.MaxSpellbook;
        while (i >= WarlockSc.Spellbook1 && !sc.Has(i)) i--; // list all available spells to be released
        if (i < WarlockSc.Spellbook1) return;
        // now extract the data from the preserved spell
        var book = sc.Get(i)!;
        int presId = book.Val1, presLv = book.Val2, point = book.Val3;
        StatusChange.End(map, sd, i);
        if (fsp.Val2 > point) fsp.Val2 -= point;
        else StatusChange.End(map, sd, WarlockSc.FreezeSp); // last spell to be released
        var data = map.Data!;
        if (data.Skills.Get(presId) is not { } ps) return;
        if (!UnitSkill.CheckCastBegin(map, sd, ps, presLv)) return;
        UnitSkill.Consume(map, sd, ps, presLv, 1); // get the requirement for the preserved skill
        switch (UnitSkill.CastTypeOf(ps))
        {
            case CastType.Ground: UnitSkill.CastEndPos2(map, sd, target.X, target.Y, presId, presLv, tick, 0); break;
            case CastType.NoDamage: UnitSkill.CastEndNoDamageId(map, sd, target, presId, presLv, tick, 0); break;
            default: UnitSkill.CastEndDamageId(map, sd, target, presId, presLv, tick, 0); break;
        }
        var delay = UnitSkill.DelayFix(data, sd, ps, presLv);
        sd.CanActTick = Math.Max(tick + delay, sd.CanActTick);
        StatusChange.Icon(map, sd, Efst.PostDelay, true, delay, 0, 0, 0);
        var cooldown = UnitSkill.Cooldown(ps, presLv);
        if (cooldown > 0) UnitSkill.BlockStart(sd, presId, cooldown, tick);
    }

    public sealed class Comet() : SkillImpl(WL_COMET)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, WarlockSc.MagicPoison, 100, lv, 20000);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 2500 + 700 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            // flag |= 1 only keeps the ammo (deleted on group-delete); not used here
            // The unit lives 100 ms (Duration1) and hits on the first unit timer run (SkillUnits.Elapsed).
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
        }
    }

    public sealed class EarthStrain() : SkillImpl(WL_EARTHSTRAIN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1000 + 600 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            int wave = lv + 4, dir = SkillUnits.CalcDirXy(src.X, src.Y, x, y, (int)src.Dir);
            int sx = x = src.X, sy = y = src.Y; // store first caster's location to avoid glitch on unit setting
            for (var w = 1; w <= wave; w++)
            {
                switch (dir)
                {
                    case 0 or 1 or 7: sy = y + w; break;
                    case 3 or 4 or 5: sy = y - w; break;
                    case 2: sx = x - w; break;
                    case 6: sx = x + w; break;
                }
                SkillTimers.Add(map, src, tick + 140 * w, 0, sx, sy, SkillId, lv, dir, flag & 2);
            }
        }
    }

    /// <summary>skill_init_unit_layout's Earth Strain lines (skill.cpp:14365-14389): 15 cells across the direction.</summary>
    public static List<(int Dx, int Dy)> EarthStrainLayout(int dir)
    {
        var cells = new List<(int, int)>();
        for (var i = -7; i <= 7; i++) cells.Add(dir is 2 or 6 ? (0, i) : (i, 0));
        return cells;
    }

    /// <summary>skill_timerskill's positional Warlock entries (target 0, skill.cpp:3930-3932): true when handled.</summary>
    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick)
    {
        if (skl.SkillId != WL_EARTHSTRAIN) return false;
        // Duration1 100: the first unit timer run still hits (SkillUnits.Elapsed), as for Comet
        SkillUnits.Place(map, src, skl.SkillId, skl.SkillLv, skl.X, skl.Y, tick, (skl.Type << 16) | skl.Flag);
        return true;
    }

    /// <summary>skill_unit_onplace_timer UNT_EARTHSTRAIN (skill.cpp:6791): a plain skill_attack from the unit.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.UnitId != UntEarthStrain) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    /// <summary>skill_get_range2: AlterRangeRadius skills reach WL_RADIUS cells further (skill.cpp:350-353).</summary>
    public static int RadiusRange(Unit bl, Data.SkillData s) =>
        bl is Player p && s.Inf2.Contains("AlterRangeRadius") ? SkillTree.Check(p, WL_RADIUS) : 0;

    /// <summary>skill_vfcastfix: WL_RADIUS cuts the fixed cast time of the Warlock skills (skill.cpp:10345-10346).</summary>
    public static int RadiusFixcast(Unit bl, int skillId)
    {
        if (bl is not Player sd || SkillTree.Check(sd, WL_RADIUS) is not (var lv and > 0)) return 0;
        if (skillId < WL_WHITEIMPRISON || skillId > WL_FREEZE_SP) return 0;
        return (sd.Status.Int + sd.Character.BaseLevel) / 15 + lv * 5;
    }

    /// <summary>status_check_skilluse: under SC_STASIS no songs and no magic (skill_block_check, skill.cpp:14600-14603).</summary>
    public static bool StasisBlocks(Unit src, Data.SkillData s)
    {
        if (!src.Sc.Has(WarlockSc.Stasis)) return false;
        if (src is Player p && p.SkillState.SkillItem == s.Id) return false; // do not block item-casted skills
        return s.Inf2.Contains("IsSong") || s.Inf2.Contains("IsEnsemble") || s.Inf2.Contains("IsChorus") || (s.SkillType & 2) != 0;
    }

    // ---- status hooks (ThirdJobHooks.cs) ----

    public static bool? Check(Unit bl, int type) =>
        type is >= WarlockSc.Sphere1 and <= WarlockSc.Sphere5 && bl is not Player ? false : null; // should only work on players

    public static void StartValues(Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4, ref long tick,
        ref int tickTime)
    {
        switch (type)
        {
            case WarlockSc.WhiteImprison:
                if (src == bl) break; // 100 % on the caster
                val2 = 50 * val1; // evasion rate of physical attacks (flee)
                val3 = 10 * val1; // evasion rate of magical attacks
                break;
            case WarlockSc.MarshOfAbyss:
                val2 = bl is Player ? 3 * val1 : 6 * val1; // AGI and DEX reduction
                val3 = 10 * val1; // movement speed reduction
                break;
            case >= WarlockSc.Sphere1 and <= WarlockSc.Sphere5:
                val4 = (int)Math.Max(1, tick / 1000);
                tickTime = 1000;
                break;
            case WarlockSc.TelekinesisIntense:
                val2 = 10 * val1; // SP cost / cast time reduction %
                val3 = 40 * val1; // magic damage bonus
                break;
            case WarlockSc.MagicPoison:
                val2 = 50; // attribute reduction
                break;
            case WarlockSc.FreezeSp: // status.cpp:11910-11913: val2 = SP drain per 10 seconds
                tickTime = 10000;
                break;
        }
    }

    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (e.Type == WarlockSc.FreezeSp) // status.cpp:14631-14639
        {
            if (StatusChange.Charge(map, bl, 0, e.Val2)) return 10000;
            for (var i = WarlockSc.Spellbook1; i <= WarlockSc.MaxSpellbook; i++) StatusChange.End(map, bl, i); // also remove stored spells
            return 0;
        }
        if (e.Type is < WarlockSc.Sphere1 or > WarlockSc.Sphere5) return null;
        if (--e.Val4 < 0) return 0;
        return StatusChange.Charge(map, bl, 0, 1) ? 1000 : 0; // status.cpp:14618-14628
    }

    /// <summary>status_change_end SC_WHITEIMPRISON run out (not ended by damage): the target takes 400 * lv (status.cpp:13827-13834).</summary>
    public static void TimedOut(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (e.Type != WarlockSc.WhiteImprison || map.Find(e.Val2) is not { } src) return;
        var dmg = 400 * e.Val1;
        Combat.ClifDamage(map, bl, bl, now, 0, 0, dmg, 0, DamageType.Normal, 0, false);
        Combat.StatusDamage(map, src, bl, dmg, 0);
    }

    /// <summary>battle_status_block_damage SC_WHITEIMPRISON (battle.cpp:1489-1502): only Napalm Beat, Soul Strike, Soul
    /// Expansion and ghost hits get through (and end it); Soul Expansion does double. True = blocked (ATK_BLOCK).</summary>
    public static bool WhiteImprisonBlock(Unit src, Unit target, int skillId, int skillLv, ref long damage)
    {
        if (!target.Sc.Has(WarlockSc.WhiteImprison) || target.Map is not { } map) return false;
        var ghost = skillId != 0
            ? map.Data?.Skills.Get(skillId)?.GetElement(Math.Max(skillLv, 1)) == EleGhost
            : Combat.StatusOf(src).Rhw.Ele == EleGhost;
        if (skillId is SkillIds.MG_NAPALMBEAT or SkillIds.MG_SOULSTRIKE or WL_SOULEXPANSION || ghost)
        {
            if (skillId == WL_SOULEXPANSION) damage *= 2;
            StatusChange.End(map, target, WarlockSc.WhiteImprison);
            return false;
        }
        return true;
    }

    /// <summary>status_calc_agi / _dex: Marsh of Abyss lowers both by val2 % (status.cpp:6862-6863, 7088-7089).</summary>
    public static int MarshRate(StatusChanges sc) => sc.Get(WarlockSc.MarshOfAbyss)?.Val2 ?? 0;

    /// <summary>status_calc_speed: Marsh of Abyss slows by val3 % (status.cpp:8108-8109).</summary>
    public static int MarshSlow(StatusChanges sc) => sc.Get(WarlockSc.MarshOfAbyss)?.Val3 ?? 0;
}
