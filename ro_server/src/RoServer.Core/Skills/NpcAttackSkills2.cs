// Monster (NPC_*) damage skills, part 2: ground units, timer skills, the area splashes and the warps. Ported from
// rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/npc/: firestorm.cpp, jackfrost2.cpp, npcarrowstorm.cpp, npcrayofgenesis.cpp, npcignitionbreak.cpp,
//     pulsestrike2.cpp, dancingblade.cpp, comet2.cpp, stormgust2.cpp, grounddrive.cpp, npcpsychicwave.cpp, npccloudkill.cpp,
//     earthquake.cpp, npcfirewalk.cpp, npcelectricwalk.cpp, npcmagmaeruption.cpp, rainofmeteor.cpp, widesuck.cpp,
//     npcdragonbreath.cpp, npcfatalmenace.cpp, npcphantomthrust.cpp, npcpoisonbuster.cpp, expulsion.cpp;
//   src/map/skill.cpp: skill_castend_id_check 4804-4813 (NPC_PHANTOMTHRUST not on the Emperium), skill_timerskill
//     3715 / 3798-3806 (NPC_DANCINGBLADE_ATK jumps to another enemy up to 4 times), 3859-3861 (NPC_FATALMENACE warp),
//     3908-3910 (NPC_PULSESTRIKE2), 3941-3944 (the NPC_MAGMA_ERUPTION unit), skill_unitsetting 5821-5828
//     (NPC_RAINOFMETEOR: the flag is the delay of each meteor), 6045-6051 (NPC_COMET keeps its centre), 6074-6076
//     (NPC_CLOUD_KILL: skill_clear_group(src, 4)), skill_clear_group 11023-11030, skill_unit_onplace_timer 6792-6794
//     (UNT_FIREWALK / UNT_ELECTRICWALK / UNT_PSYCHIC_WAVE), 7038-7041 (UNT_EARTHQUAKE), 7438-7440 (UNT_CLOUD_KILL),
//     7532-7538 (UNT_MAGMA_ERUPTION: an NC_ and an NPC_ eruption hit), skill_unit_timer 12364 / 12421 / 12470
//     (NPC_RAINOFMETEOR falls like WZ_METEOR), skill_castend_pos2 5430 (no ground effect for Rain of Meteor),
//     skill_blown 2632-2636 (NPC_STORMGUST2's random push, in Skills/Knockback.cs);
//   src/map/battle.cpp battle_getenemyarea 254-269 (MAX_ENEMY_SEARCH_COUNT 30).
// Left out: Psychic Wave's modifyElement (the elemental spirit options: a monster never has them), Earthquake's
// modifyElement to neutral (its skill_db element is already neutral), NPC_WIDESUCK's unit (skill_db gives it no Unit, so
// rathena's skill_unitsetting makes a group nothing ever reacts to; nothing is placed here), the dead player caster
// exception of NPC_DANCINGBLADE_ATK (skill.cpp:3715: a player's chain goes on after death; here it stops).
using System.Runtime.CompilerServices;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

public static partial class NpcAttackSkills
{
    private const int NC_MAGMA_ERUPTION_DOTDAMAGE = 5015, MaxEnemySearchCount = 30;

    private static void RegisterPart2(Action<SkillImpl> add)
    {
        add(new FireStorm());
        add(new JackFrost());
        add(new SelfSplash(NPC_ARROWSTORM, lv => lv > 4 ? 1900 : 900, null)); // npcarrowstorm.cpp (an Attack skill: only the splash part runs)
        add(new RayOfGenesis());
        add(new IgnitionBreak());
        add(new PulseStrike2());
        add(new DancingBlade());
        add(new Comet());
        add(new GroundUnit(NPC_STORMGUST2, lv => 200 * lv, (m, s, t, lv) => // stormgust2.cpp
            Start(m, s, t, Sc.Freeze, lv == 1 ? 10 : lv == 2 ? 7 : 3, lv, NPC_STORMGUST2)));
        add(new GroundUnit(NPC_GROUNDDRIVE, _ => 25, null)); // grounddrive.cpp (RENEWAL)
        add(new GroundUnit(NPC_PSYCHIC_WAVE, lv => -100 + 500 * lv, null)); // npcpsychicwave.cpp
        add(new GroundUnit(NPC_CLOUD_KILL, lv => -100 + 50 * lv, null)); // npccloudkill.cpp
        add(new Earthquake());
        add(new PropertyWalk(NPC_FIREWALK)); // npcfirewalk.cpp
        add(new PropertyWalk(NPC_ELECTRICWALK)); // npcelectricwalk.cpp
        add(new MagmaEruption());
        add(new RainOfMeteor());
        add(new WideSuck());
        add(new DragonBreath());
        add(new FatalMenace());
        add(new PhantomThrust());
        add(new PoisonBuster());
        add(new Expulsion());
    }

    /// <summary>firestorm.cpp: a burst around the caster (no knockback above level 1) that leaves the targets burnt.</summary>
    public sealed class FireStorm() : SkillImpl(NPC_FIRESTORM)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += 200;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, ScBurnt, 100, lv, UnitSkill.Time(map, SkillId, lv));

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sflag = flag;
            if (lv > 1) sflag |= 4;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = sflag | SkillFlag.BctEnemy | SkillFlag.Animation | 1;
            SkillAttack.ForEachInShootRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
        }
    }

    /// <summary>jackfrost2.cpp: a splash that hits harder on frozen (SC_FREEZING) targets and may freeze.</summary>
    public sealed class JackFrost() : SplashSkillImpl(NPC_JACKFROST)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Freeze, 200, lv, UnitSkill.Time(map, SkillId, lv));

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            if (target.Unit is { Sc.Empty: false } t && t.Sc.Has(ScFreezing))
            {
                r += 900 + 300 * lv;
                RangerSkills.LvlDmod(src, ref r, 100);
            }
            else
            {
                r += 400 + 100 * lv;
                RangerSkills.LvlDmod(src, ref r, 150);
            }
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f), skillUnits: true);
        }
    }

    /// <summary>npcrayofgenesis.cpp: shown on the target, then a splash around it that may blind.</summary>
    public sealed class RayOfGenesis() : SplashSkillImpl(NPC_RAYOFGENESIS)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Blind, lv < 8 ? 50 : 100, lv, UnitSkill.Time(map, SkillId, lv));

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += -100 + 200 * lv;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>npcignitionbreak.cpp: weaker the further the target stands (3x3, 7x7, 11x11 rings).</summary>
    public sealed class IgnitionBreak() : SplashSkillImpl(NPC_IGNITIONBREAK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            var i = src.Unit is { } s && target.Unit is { } t ? Combat.Distance(s, t) : 0;
            if (i < 2) r += -100 + 500 * (lv + 1);
            else if (i < 4) r += -100 + 250 + 500 * lv;
            else r += -100 + 500 * lv;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[1] = 0;
            UnitSkill.NoDamage(map, src, target, SkillId, lv); // PACKETVER >= 20180207
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f), skillUnits: true);
        }
    }

    /// <summary>pulsestrike2.cpp: three splashes around the target, Duration1 apart (skill_timerskill 3908-3910).</summary>
    public sealed class PulseStrike2() : SplashSkillImpl(NPC_PULSESTRIKE2)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += 100;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = (int)SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!);
            for (var i = 0; i < 3; i++)
                SkillTimers.Add(map, src, tick + (long)UnitSkill.Time(map, SkillId, lv) * i, target.Id, 0, 0, SkillId, lv, type, flag);
        }
    }

    /// <summary>dancingblade.cpp: NPC_DANCINGBLADE_ATK one attack motion later; it then jumps (skill_timerskill).</summary>
    public sealed class DancingBlade() : SkillImpl(NPC_DANCINGBLADE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillTimers.Add(map, src, tick + Combat.StatusOf(src).Amotion, target.Id, 0, 0, NPC_DANCINGBLADE_ATK, lv, 0, 0);
    }

    /// <summary>A ground skill that only places its unit (skill_unitsetting(src, id, lv, x, y, 0)).</summary>
    public class GroundUnit(int skillId, Func<int, int>? ratio, Action<MapInstance, Unit, Unit, int>? effect) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            if (ratio is not null) r += ratio(lv);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            effect?.Invoke(map, src, target, lv);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0);
    }

    // sc->comet_x / comet_y (skill_unitsetting 6045-6051)
    private static readonly ConditionalWeakTable<Unit, StrongBox<(int X, int Y)>> CometCentre = new();

    /// <summary>comet2.cpp: the ratio drops with the distance from the centre; burns.</summary>
    public sealed class Comet() : GroundUnit(NPC_COMET, null, null)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart4(map, src, target, Sc.Burning, 100, lv, 1000, src.Id, 0, UnitSkill.Time2(map, SkillId, lv));

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            var c = src.Unit is { } s && CometCentre.TryGetValue(s, out var box) ? box.Value : (X: 0, Y: 0);
            var i = (target.Unit is { } t ? Combat.Distance(t.X - c.X, t.Y - c.Y) : 8) / 2;
            i = Math.Clamp(i, 1, 4);
            r = 2500 + (lv - i + 1) * 500;
        }
    }

    /// <summary>earthquake.cpp: an ignored-damage hit on the caster, then the UNT_EARTHQUAKE unit.</summary>
    public sealed class Earthquake() : SkillImpl(NPC_EARTHQUAKE)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, -1, DamageType.Single);
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0);
        }
    }

    /// <summary>npcfirewalk.cpp / npcelectricwalk.cpp: (re)start SC_PROPERTYWALK, which leaves units on the cells walked.</summary>
    public sealed class PropertyWalk(int skillId) : SkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += -100 + 100 * lv;

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type < 0) return;
            if (src.Sc.Has(type)) StatusChange.End(map, src, type);
            StatusChange.ScStart2(map, src, src, type, 100, SkillId, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>npcmagmaeruption.cpp: an area slam that may stun, then the eruption unit two attack motions later.</summary>
    public sealed class MagmaEruption() : WeaponSkillImpl(NPC_MAGMA_ERUPTION)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            Start(map, src, target, Sc.Stun, 90, lv, SkillId);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Animation | 1;
            SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
            SkillTimers.Add(map, src, tick + Combat.StatusOf(src).Amotion * 2, 0, x, y, SkillId, lv, 0, flag);
        }
    }

    /// <summary>rainofmeteor.cpp: one meteor each unit interval in the area (two in the first), each its own unit that
    /// falls like WZ_METEOR.</summary>
    public sealed class RainOfMeteor() : SkillImpl(NPC_RAINOFMETEOR)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += 350; // unknown ratio

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            var area = sk.GetSplash(lv);
            var interval = sk.UnitInterval;
            if (interval <= 0) return;
            for (var i = 1; i <= sk.GetTime(lv) / interval; i++)
            {
                if (i == 1) // a double meteor in the first interval: the centre, then one next to it
                {
                    SkillUnits.Place(map, src, SkillId, lv, x, y, tick, flag + interval);
                    var tmpx = x - 1 + map.Random.Next(3);
                    var tmpy = y - 1 + map.Random.Next(3);
                    SkillUnits.Place(map, src, SkillId, lv, tmpx, tmpy, tick, flag + interval);
                }
                else // one meteor per interval in the splash area
                {
                    var tmpx = x - area + map.Random.Next(area * 2 + 1);
                    var tmpy = y - area + map.Random.Next(area * 2 + 1);
                    SkillUnits.Place(map, src, SkillId, lv, tmpx, tmpy, tick, flag + i * interval);
                }
            }
        }
    }

    /// <summary>widesuck.cpp: skill_unitsetting, but skill_db gives NPC_WIDESUCK no unit, so nothing is ever hit.</summary>
    public sealed class WideSuck() : SkillImpl(NPC_WIDESUCK)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            if (map.Data!.Skills.Get(SkillId)!.UnitId != 0) SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0);
        }
    }

    /// <summary>npcdragonbreath.cpp: fire (levels 1-5, Burning) or water (6-10, Freezing) on the area.</summary>
    public sealed class DragonBreath() : WeaponSkillImpl(NPC_DRAGONBREATH)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart4(map, src, target, lv > 5 ? ScFreezing : Sc.Burning, 50, lv, 1000, src.Id, 0, UnitSkill.Time(map, SkillId, lv));

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) =>
            r += lv > 5 ? 500 + 500 * (lv - 5) : 500 + 500 * lv;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target.Sc.Has(Sc.Hiding)) UnitSkill.NoDamage(map, src, src, SkillId, lv);
            else base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[4] = x; // the cast centre (for knockback direction)
            SkillAttack.AreaTemp[5] = y;
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f),
                skillUnits: true);
        }
    }

    /// <summary>npcfatalmenace.cpp: hit everything around the target, then the caster teleports to a random cell 800 ms
    /// later and the targets that took damage follow next to it (SkillAttack: skill.cpp:3254-3259).</summary>
    public sealed class FatalMenace() : WeaponSkillImpl(NPC_FATALMENACE)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                base.CastEndDamageId(map, src, target, lv, tick, flag);
                return;
            }
            int x = -1, y = -1;
            ScriptUnits.SearchFreeCell(map.Cells, map.Data!.Battle, map.Random, ref x, ref y, -1, -1); // map_search_freecell(src, 0, &x, &y, -1, -1, 0)
            SkillAttack.AreaTemp[4] = x; // destination area
            SkillAttack.AreaTemp[5] = y;
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
            SkillTimers.Add(map, src, tick + 800, src.Id, x, y, SkillId, lv, 0, flag); // to teleport self
            UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, lv, DamageType.Single);
        }
    }

    /// <summary>npcphantomthrust.cpp: pull the target next to the caster, then hit it if it is an enemy.</summary>
    public sealed class PhantomThrust() : WeaponSkillImpl(NPC_PHANTOMTHRUST)
    {
        /// <summary>skill_castend_id_check: not on the Emperium (skill.cpp:4804-4813).</summary>
        public override SkillFail? CheckTarget(Unit src, Unit target) => target is Mob { Data.Id: MobIdEmperium } ? SkillFail.Max : null;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dir = SkillUnits.CalcDir(src.X, src.Y, target.X, target.Y);
            src.Dir = (Dir)dir; // unit_setdir
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            Knockback.Blown(map, src, target, Combat.Distance(src, target) - 1, dir, BlownFlag.None);
            if (SkillAttack.CheckTarget(src, target, SkillFlag.BctEnemy)) base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>npcpoisonbuster.cpp: only hits a poisoned target, and cures the poison.</summary>
    public sealed class PoisonBuster() : SkillImpl(NPC_POISON_BUSTER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag) => r += -100 + 1500 * lv;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target.Sc.Has(Sc.Poison))
            {
                SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
                StatusChange.End(map, target, Sc.Poison);
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>expulsion.cpp: the target is teleported to a random cell (unit_warp(target, -1, -1, -1, CLR_TELEPORT)).</summary>
    public sealed class Expulsion() : SkillImpl(NPC_EXPULSION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var plan = map.World is { } world ? ScriptUnits.PlanWarp(world, target, map, map, -1, -1, map.Random) : new ScriptUnits.WarpPlan(0, -1, -1);
            if (plan.Code != 0) return;
            int x = plan.X, y = plan.Y;
            if (x < 0 && !ScriptUnits.SearchFreeCell(map.Cells, map.Data!.Battle, map.Random, ref x, ref y, -1, -1)) return;
            Warp(map, target, x, y);
        }
    }

    /// <summary>unit_warp on the same map: pc_setpos for a player, a jump for anything else.</summary>
    private static void Warp(MapInstance map, Unit bl, int x, int y)
    {
        if (bl is Player p && map.World is { } w) _ = w.WarpAsync(p, map.Name, x, y, map.Random);
        else ScriptUnits.WarpOnMap(map, bl, x, y);
    }

    // ---- hooks into the shared unit and timer code ----

    /// <summary>skill_unitsetting's cases for the NPC skills (skill.cpp:5821-5828, 6045-6051, 6074-6076).</summary>
    public static void BeforePlace(MapInstance map, Unit src, int skillId, int x, int y, ref long limit, ref int flag)
    {
        switch (skillId)
        {
            case NPC_RAINOFMETEOR: // the flag is the delay of this meteor
                limit = flag;
                flag = 0;
                break;
            case NPC_COMET:
                CometCentre.AddOrUpdate(src, new StrongBox<(int, int)>((x, y)));
                break;
            case NPC_CLOUD_KILL: // skill_clear_group(src, 4): the caster's older Cloud Kills go (skill.cpp:11023-11030)
                foreach (var old in SkillUnits.Groups(map).Where(g => g.SrcId == src.Id && g.SkillId is NPC_CLOUD_KILL or SorcererSkills.SO_CLOUD_KILL).ToList())
                    SkillUnits.DelGroup(map, old);
                break;
        }
    }

    /// <summary>skill_unit_timer: NPC_RAINOFMETEOR falls like WZ_METEOR (skill.cpp:12364, 12421, 12470).</summary>
    public static bool IsFallingUnit(int skillId) => skillId == NPC_RAINOFMETEOR;

    /// <summary>skill_unit_onplace_timer for the NPC units keyed by skill (they share unit ids with the Sorcerer and
    /// Mechanic ones). False when the group is not one of them.</summary>
    internal static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, SkillData sk, long tick)
    {
        switch (g.SkillId)
        {
            case NPC_PSYCHIC_WAVE or NPC_FIREWALK or NPC_ELECTRICWALK: // skill.cpp:6792-6794
                if (!SkillAttack.CheckTarget(ss, bl, SkillUnits.TargetFlag(sk)) || !SkillUnits.Hit(map, g, bl, tick)) return true;
                SkillAttack.Attack(map, SkillAttack.TypeOf(sk), ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                return true;
            case NPC_CLOUD_KILL: // skill.cpp:7438-7440
                if (!SkillAttack.CheckTarget(ss, bl, SkillUnits.TargetFlag(sk)) || !SkillUnits.Hit(map, g, bl, tick)) return true;
                SkillAttack.Attack(map, SkillAttack.TypeOf(sk), ss, ss, bl, g.SkillId, g.SkillLv, tick, SkillFlag.Animation | SkillFlag.Level);
                return true;
            case NPC_EARTHQUAKE: // skill.cpp:7038-7041
            {
                if (!SkillAttack.CheckTarget(ss, bl, SkillUnits.TargetFlag(sk)) || !SkillUnits.Hit(map, g, bl, tick)) return true;
                g.Val1++; // hit count: only the first hit carries NPC_EARTHQUAKE_FLAG
                var r = sk.GetSplash(g.SkillLv);
                var count = SkillAttack.ForEachInArea(map, u.X - r, u.Y - r, u.X + r, u.Y + r, ss, SkillFlag.BctEnemy, null, hidden: true); // skill_area_sub_count
                SkillAttack.Attack(map, SkillAttack.TypeOf(sk), ss, ss, bl, g.SkillId, g.SkillLv, tick, count | (g.Val1 == 1 ? 0x800 : 0), u.Id);
                return true;
            }
            case NPC_MAGMA_ERUPTION: // skill.cpp:7532-7538: rathena hits with NC_MAGMA_ERUPTION_DOTDAMAGE first, then the NPC one
            {
                if (!SkillAttack.CheckTarget(ss, bl, SkillUnits.TargetFlag(sk)) || !SkillUnits.Hit(map, g, bl, tick)) return true;
                var data = map.Data!;
                if (data.Skills.Get(NC_MAGMA_ERUPTION_DOTDAMAGE) is { } nc)
                    SkillAttack.Attack(map, SkillAttack.TypeOf(nc), ss, ss, bl, NC_MAGMA_ERUPTION_DOTDAMAGE, g.SkillLv, tick, 0, u.Id);
                if (data.Skills.Get(NPC_MAGMA_ERUPTION_DOTDAMAGE) is { } npc)
                    SkillAttack.Attack(map, SkillAttack.TypeOf(npc), ss, ss, bl, NPC_MAGMA_ERUPTION_DOTDAMAGE, g.SkillLv, tick, 0, u.Id);
                return true;
            }
        }
        return false;
    }

    /// <summary>skill_timerskill's cases with a target (skill.cpp:3798-3806, 3859-3861, 3908-3910). False when not one.</summary>
    // Ported from rathena src/map/skill.cpp:3798-3910 (commit 1c33058), GPL-3.0
    public static bool TimerSkill(MapInstance map, Unit src, Unit target, SkillTimers.Entry skl, long tick)
    {
        switch (skl.SkillId)
        {
            case NPC_DANCINGBLADE_ATK:
                SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, skl.SkillId, skl.SkillLv, tick, skl.Flag);
                if (skl.Type < 4)
                {
                    var nbl = EnemyArea(map, src, target.X, target.Y, 5, src.Id);
                    SkillTimers.Add(map, src, tick + 650, (nbl ?? target).Id, skl.X, 0, NPC_DANCINGBLADE_ATK, skl.SkillLv, skl.Type + 1, 0);
                }
                return true;
            case NPC_FATALMENACE:
                Warp(map, src, skl.X, skl.Y);
                return true;
            case NPC_PULSESTRIKE2:
                UnitSkill.CastEndDamageId(map, src, target, skl.SkillId, skl.SkillLv, tick, skl.Flag);
                return true;
        }
        return false;
    }

    /// <summary>skill_timerskill's positional case: the NPC_MAGMA_ERUPTION unit (skill.cpp:3941-3944).</summary>
    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick)
    {
        if (skl.SkillId != NPC_MAGMA_ERUPTION) return false;
        SkillUnits.Place(map, src, skl.SkillId, skl.SkillLv, skl.X, skl.Y, tick, 0);
        return true;
    }

    /// <summary>battle_getenemyarea: a random enemy of src in the square, other than ignoreId.</summary>
    // Ported from rathena src/map/battle.cpp:228-269 (commit 1c33058), GPL-3.0
    private static Unit? EnemyArea(MapInstance map, Unit src, int x, int y, int range, int ignoreId)
    {
        var list = new List<Unit>();
        foreach (var bl in map.UnitsInRange(x, y, range))
        {
            if (list.Count >= MaxEnemySearchCount) break;
            if (bl.Id == ignoreId || bl.IsDead || Math.Abs(bl.X - x) > range || Math.Abs(bl.Y - y) > range) continue;
            if (bl is Player or Mob or Companion && SkillAttack.CheckTarget(src, bl, SkillFlag.BctEnemy)) list.Add(bl);
        }
        return list.Count == 0 ? null : list[map.Random.Next(list.Count)];
    }
}
