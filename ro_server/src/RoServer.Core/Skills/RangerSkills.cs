// Ranger skills. Ported from rathena src/map/skills/archer/aimedbolt.cpp, arrowstorm.cpp, fearbreeze.cpp,
// sensitivekeen.cpp, wargmastery.cpp, wargrider.cpp, wargbite.cpp, wargstrike.cpp, wargdash.cpp, camouflage.cpp,
// clusterbomb.cpp, firingtrap.cpp, iceboundtrap.cpp, cobalttrap.cpp, maizetrap.cpp, verduretrap.cpp, magentatrap.cpp,
// electricshocker.cpp, detonator.cpp, skill_factory_archer.cpp:253-292, battle.cpp:1927-1932 (Aimed Bolt ends SC_BITE /
// SC_ANKLE / SC_ELECTRICSHOCKER), src/config/const.hpp:94-96 (RE_LVL_DMOD) (commit 1c33058), GPL-3.0, with:
//   the trap units: skill.cpp:7043-7120 (skill_unit_onplace_timer UNT_ELECTRICSHOCKER and the Ranger trap cases),
//   skill_trap_splash 11393-11430, skill_detonator 11122-11177, skill_unit_timer_sub 12243-12290 (unused traps give the
//   item back); SC_ELECTRICSHOCKER: status.cpp:9833-9835 (tick_def2), 11934-11940, 14641-14647 (5 * lv % SP a second);
//   Warg Dash: unit.cpp:1016-1104 (unit_run_hit / unit_run), 752 (keep running at the end of a path), 2433-2435 (no
//   cast time to stop), skill.cpp:8796-8800 (needs the warg), status.cpp:11953-11961, 13294-13301, 13836-13844,
//   clif.cpp:11395 (no walk requests while running); Fear Breeze arrows: battle.cpp:4276-4310 (battle_calc_multi_attack)
//   and 7374-7380; SC_CAMOUFLAGE: status.cpp:10512-10514 (wall check under lv 3), 5610-5614 (no walking under lv 3),
//   7822-7823 / 7906-7907 (DEF), 8110-8111 (speed), 11949-11952 / 14649-14655 (SP and the count), battle.cpp:3056-3057
//   (CRI), 3858-3862 (ATK), 4765-4771 (the target's DEF), 5253-5254 (ends on an attack), skill.cpp:5165 / 5363 (ends
//   on another skill), skill_check_camouflage 11592-11612.
// Coverage: all RA_ skills except the ones below. RA_RESEARCHTRAP (MiscAttack.cs), RA_TOOTHOFWUG (Warg Bite),
// RA_RANGERMAIN are passives read by the formulas; RA_UNLIMIT is a StatusSkillImpl.
// SC_CAMOUFLAGE's hiding is Combat.HiddenFrom / CheckVisibility (status.cpp:2252, 2327, 2340). unit_set_walkdelay on a
// runner and unit_resume_running (unit.cpp:2052-2054, 1846-1859) are RunningLevel / ResumeRunning. The BL_SKILL targets
// of a detonated Claymore / Firing / Icebound trap are SkillUnits.DetonateOnSkillUnits (skill.cpp:11157-11160).
// Left out: RA_RANGERMAIN's DEF / Warg damage parts. vs_traps_bctall is SkillUnitGroup.Target (SkillUnits.PlaceTarget);
// the trap debuffs' tick_def2 is in StatusChange.ScDef.
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Skills;

/// <summary>The Ranger sc_type values (status.hpp).</summary>
public static class RangerSc
{
    public const int Ankle = 65, ElementalChange = 165, Burning = 310, Freezing = 311, FearBreeze = 344, ElectricShocker = 345,
        WugDash = 346, Bite = 347, Camouflage = 348;
}

public static class RangerSkills
{
    public const int RA_ARROWSTORM = 2233, RA_FEARBREEZE = 2234, RA_AIMEDBOLT = 2236, RA_WUGMASTERY = 2240, RA_WUGRIDER = 2241,
        RA_WUGSTRIKE = 2243, RA_WUGBITE = 2244, RA_TOOTHOFWUG = 2245, RA_SENSITIVEKEEN = 2246, RA_CAMOUFLAGE = 2247, RA_UNLIMIT = 5002;
    public const int RA_DETONATOR = 2237, RA_ELECTRICSHOCKER = 2238, RA_CLUSTERBOMB = 2239, RA_WUGDASH = 2242, RA_RESEARCHTRAP = 2248,
        RA_MAGENTATRAP = 2249, RA_COBALTTRAP = 2250, RA_MAIZETRAP = 2251, RA_VERDURETRAP = 2252, RA_FIRINGTRAP = 2253, RA_ICEBOUNDTRAP = 2254;

    public static void Register(Action<SkillImpl> add)
    {
        add(new AimedBolt());
        add(new ArrowStorm());
        add(new FearBreeze());
        add(new SensitiveKeen());
        add(new WargMastery());
        add(new WargRider());
        add(new WargBite());
        add(new WargStrike());
        add(new Camouflage());
        add(new StatusSkillImpl(RA_UNLIMIT));
        add(new WargDash());
        add(new ClusterBomb());
        add(new FiringTrap());
        add(new IceboundTrap());
        add(new ElementTrap(RA_COBALTTRAP));
        add(new ElementTrap(RA_MAIZETRAP));
        add(new ElementTrap(RA_VERDURETRAP));
        add(new ElementTrap(RA_MAGENTATRAP));
        add(new ElementTrap(RA_ELECTRICSHOCKER));
        add(new Detonator());
    }

    /// <summary>RE_LVL_DMOD(val): above base level 99 the ratio scales with the level.</summary>
    internal static void LvlDmod(BattleUnit src, ref int ratio, int val)
    {
        if (src.Level > 99 && val > 0) ratio = ratio * src.Level / val;
    }

    private static int ScId(MapInstance map, string name) => map.Data?.StatusChanges.IdOf(name) ?? -1;

    public static bool IsWug(Player p) => (p.Character.Option & OptionWug) != 0;
    public static bool IsRidingWug(Player p) => (p.Character.Option & OptionWugRider) != 0;

    /// <summary>clif_skill_damage(src, src, ..., DMGVAL_IGNORE, 1, skill, lv, DMG_SINGLE): the caster's animation.</summary>
    private static void SelfAnimation(MapInstance map, Unit src, int skillId, int lv, long tick) =>
        UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, skillId, lv, DamageType.Single);

    public sealed class AimedBolt() : WeaponSkillImpl(RA_AIMEDBOLT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (FearBreezeOn(src)) ratio += -100 + 800 + 35 * lv;
            else ratio += -100 + 500 + 20 * lv;
            LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            // battle.cpp:1927-1932: the hit frees the target from Warg Bite, Ankle Snare and Electric Shocker
            foreach (var name in new[] { "BITE", "ANKLE", "ELECTRICSHOCKER" })
                if (ScId(map, name) is >= 0 and var id) StatusChange.End(map, target, id);
        }
    }

    private static bool FearBreezeOn(BattleUnit src) =>
        src.Unit.Map is { } map && ScId(map, "FEARBREEZE") is >= 0 and var id && src.Unit.Sc.Has(id);

    public sealed class ArrowStorm() : SplashSkillImpl(RA_ARROWSTORM)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (FearBreezeOn(src)) ratio += -100 + 200 + 250 * lv;
            else ratio += -100 + 200 + 180 * lv;
            LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            base.CastEndPos2(map, src, x, y, lv, tick, flag);
            if (ScId(map, "CAMOUFLAGE") is >= 0 and var camo) StatusChange.End(map, src, camo); // splashSearch
        }
    }

    public sealed class FearBreeze() : StatusSkillImpl(RA_FEARBREEZE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SelfAnimation(map, src, SkillId, lv, tick);
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>RA_SENSITIVEKEEN: hits hidden units around the caster and takes traps apart.</summary>
    public sealed class SensitiveKeen() : WeaponSkillImpl(RA_SENSITIVEKEEN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 50 * lv;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SelfAnimation(map, src, SkillId, lv, tick);
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy;
            SkillAttack.ForEachInRange(map, src, splash, src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f),
                skillUnits: true, hidden: true);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is SkillUnitBl su)
            {
                if (su.Group is { } g && map.Data!.Skills.Get(g.SkillId) is { } sk && sk.Inf2.Contains("IsTrap"))
                {
                    if (!(g.UnitId == SkillUnits.UntUsedTraps || (g.UnitId == SkillUnits.UntAnkleSnare && g.Val2 != 0)))
                    {
                        var nameId = g.ItemId != 0 ? g.ItemId : 1065; // ITEMID_TRAP
                        var item = new Items.InventoryItem { NameId = nameId, Amount = 1, Identify = true };
                        Items.FloorItems.Add(map, map.Data!, item, 1, su.X, su.Y, 0, 0, 0, 4, null, false, null, BlType.Skill);
                    }
                    SkillUnits.DelUnit(map, g, su.Cell);
                }
                return;
            }
            // Only Hits Invisible Targets
            var camo = ScId(map, "CAMOUFLAGE");
            var stealth = ScId(map, "STEALTHFIELD");
            if ((StatusChange.Option(target) & (OptionHide | OptionCloak | OptionChasewalk)) != 0
                || (camo >= 0 && target.Sc.Has(camo)) || (stealth >= 0 && target.Sc.Has(stealth)))
            {
                if (ScId(map, "CLOAKINGEXCEED") is >= 0 and var ce) StatusChange.End(map, target, ce);
                base.CastEndDamageId(map, src, target, lv, tick, flag);
            }
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (map.Random.Next(100) >= 8 * lv) return;
            var biteLv = src is Player sd ? SkillTree.Check(sd, RA_WUGBITE) : map.Data!.Skills.Get(RA_WUGBITE)?.MaxLevel ?? 0;
            UnitSkill.CastEndDamageId(map, src, target, RA_WUGBITE, biteLv, tick, SkillFlag.Animation);
        }
    }

    /// <summary>RA_WUGMASTERY: call the warg or send it away.</summary>
    public sealed class WargMastery() : SkillImpl(RA_WUGMASTERY)
    {
        // skill_check_condition_castbegin (skill.cpp:8778-8783)
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (!WindhawkSkills.FalconBlocksWarg(map, p) && !IsRidingWug(p) && !p.Sc.Has(ShadowChaserSc.Groomy)) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var opt = sd.Character.Option;
            ScriptUnits.SetOption(sd, map.Data!, IsWug(sd) ? opt & ~OptionWug : opt | OptionWug);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>RA_WUGRIDER: get on the warg or off it.</summary>
    public sealed class WargRider() : SkillImpl(RA_WUGRIDER)
    {
        // skill_check_condition_castbegin (skill.cpp:8790-8795)
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (!WindhawkSkills.FalconBlocksWarg(map, p) && (IsRidingWug(p) || IsWug(p))) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var data = map.Data!;
            if (!IsRidingWug(sd) && IsWug(sd))
            {
                ScriptUnits.SetOption(sd, data, sd.Character.Option & ~OptionWug);
                ScriptUnits.SetOption(sd, data, sd.Character.Option | OptionWugRider);
            }
            else if (IsRidingWug(sd))
            {
                ScriptUnits.SetOption(sd, data, sd.Character.Option & ~OptionWugRider);
                ScriptUnits.SetOption(sd, data, sd.Character.Option | OptionWug);
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    private static bool Reachable(MapInstance map, Unit src, Unit target) =>
        PathSearchPort.Search(map.Cells, src.X, src.Y, target.X, target.Y, easy: true) is not null;

    public sealed class WargBite() : WeaponSkillImpl(RA_WUGBITE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 300 + 200 * lv;
            if (lv == 5) ratio += 100;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (Reachable(map, src, target)) base.CastEndDamageId(map, src, target, lv, tick, flag);
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            var sd = src as Player;
            var tooth = sd is not null ? SkillTree.Check(sd, RA_TOOTHOFWUG) : map.Data!.Skills.Get(RA_TOOTHOFWUG)?.MaxLevel ?? 0;
            var rate = 50 + 10 * lv + 2 * (sd is not null ? tooth * 2 : tooth) - Combat.StatusOf(target).Agi / 4;
            if (rate < 50) rate = 50;
            if (ScId(map, "BITE") is >= 0 and var bite)
                StatusChange.ScStart1(map, src, target, bite, rate, lv, UnitSkill.Time(map, SkillId, lv) + (sd is not null ? tooth * 500 : tooth));
        }
    }

    public sealed class WargStrike() : WeaponSkillImpl(RA_WUGSTRIKE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += -100 + 200 * lv;

        /// <summary>skill_check_condition_castbegin (skill.cpp:8784-8789): needs the warg, at side or ridden.</summary>
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (IsWug(p) || IsRidingWug(p)) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd && IsRidingWug(sd))
            {
                // the rider dashes to the cell next to the target on its side
                var dir = SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
                if (Knockback.MovePos(map, src, target.X + PathSearchPort.DirX[dir], target.Y + PathSearchPort.DirY[dir], true, true))
                {
                    Knockback.Blown(map, src);
                    base.CastEndDamageId(map, src, target, lv, tick, flag);
                }
                return;
            }
            if (Reachable(map, src, target)) base.CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>RA_CAMOUFLAGE: start SC_CAMOUFLAGE, or end it when it runs (no requirement taken then).</summary>
    public sealed class Camouflage() : SkillImpl(RA_CAMOUFLAGE)
    {
        [ThreadStatic] private static bool _noConsume;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type < 0) return;
            if (target.Sc.Has(type))
            {
                _noConsume = true; // SKILL_NOCONSUME_REQ
                var ended = StatusChange.End(map, target, type);
                if (ended) UnitSkill.NoDamage(map, src, target, SkillId, lv, true);
                else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)))
                UnitSkill.NoDamage(map, src, target, SkillId, lv, true);
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId, SkillFail.Level);
        }

        public override bool SkipConsume(Unit src) => _noConsume;
    }

    // ---- SC_CAMOUFLAGE ----

    /// <summary>skill_check_camouflage: is there a wall next to the player (other units always count as next to one).</summary>
    public static bool CheckCamouflage(MapInstance map, Unit bl, StatusChangeEntry? sce)
    {
        var wall = true;
        if (bl is Player)
        {
            var i = 0;
            while (i < 8 && map.Cells.Walkable(bl.X + WallDx[i], bl.Y + WallDy[i])) i++;
            if (i == 8) wall = false;
        }
        if (sce is not null)
        {
            if (!wall && sce.Val1 < 3) StatusChange.End(map, bl, RangerSc.Camouflage); // end camouflage
            else StatusChange.Recalc(map, bl);
        }
        return wall;
    }

    private static readonly int[] WallDx = [0, 1, 0, -1, -1, 1, 1, -1], WallDy = [-1, 0, 1, 0, -1, -1, 1, 1];

    /// <summary>SC_CAMOUFLAGE's NoMoveCond: under level 3 the ranger cannot walk (status.cpp:5610-5614).</summary>
    public static bool CamouflageBlocksMove(Unit u) => u.Sc.Get(RangerSc.Camouflage) is { Val1: < 3 };

    /// <summary>status_calc_speed: from level 3 on, camouflage slows by 25 * (5 - lv) % (status.cpp:8110-8111).</summary>
    public static int CamouflageSlow(StatusChanges sc) => sc.Get(RangerSc.Camouflage) is { Val1: > 2 } c ? 25 * (5 - c.Val1) : 0;

    /// <summary>The seconds spent in camouflage, capped to 10 (battle.cpp:3056-3057, 3858-3862): 0 without it.</summary>
    public static int CamouflageSeconds(Unit? u) => u?.Sc.Get(RangerSc.Camouflage) is { } c ? Math.Min(10, c.Val3) : 0;

    /// <summary>status_calc_def / def2: 5 % less DEF a second in camouflage (status.cpp:7822-7823, 7906-7907).</summary>
    public static int CamouflageDef(StatusChanges sc, int def) => sc.Get(RangerSc.Camouflage) is { } c ? def - def * 5 * c.Val3 / 100 : def;

    /// <summary>battle.cpp:5253-5254: an attack ends camouflage, except Sharp Shooting and Arrow Storm.</summary>
    public static void EndCamouflageOnAttack(Unit? src, int skillId)
    {
        if (src?.Map is { } map && skillId is not (382 /* SN_SHARPSHOOTING */ or RA_ARROWSTORM) && src.Sc.Has(RangerSc.Camouflage))
            StatusChange.End(map, src, RangerSc.Camouflage);
    }

    /// <summary>skill.cpp:5165 / 5363: casting a skill ends camouflage, except camouflage itself.</summary>
    public static void EndCamouflageOnSkill(MapInstance map, Unit src, int skillId)
    {
        if (skillId != RA_CAMOUFLAGE && src.Sc.Has(RangerSc.Camouflage)) StatusChange.End(map, src, RangerSc.Camouflage);
    }

    // ---- status hooks (SkillStatusHooks.cs) ----

    /// <summary>status_change_start's checks: camouflage under level 3 needs a wall (status.cpp:10512-10514).</summary>
    public static bool? Check(MapInstance map, Unit bl, int type)
    {
        if (type == RangerSc.Camouflage && bl is Player sd && SkillTree.Check(sd, RA_CAMOUFLAGE) < 3 && !CheckCamouflage(map, bl, null))
            return false;
        return null;
    }

    /// <summary>status_change_start's val setup for the Ranger statuses.</summary>
    public static void StartValues(int type, ref int val3, ref int val4, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case RangerSc.ElectricShocker: // status.cpp:11934-11940
                val4 = (int)Math.Max(1, tick / 1000);
                tickTime = 1000;
                break;
            case RangerSc.Camouflage: // status.cpp:11949-11952
                val4 = (int)(tick / 1000);
                tickTime = 1000;
                break;
            case RangerSc.WugDash: // status.cpp:11953-11961: the start tick is kept, the run has no end time
                tick = StatusChange.Infinite;
                break;
        }
    }

    /// <summary>status_change_timer for the Ranger statuses: the next interval, 0 to end it, null when not ours.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case RangerSc.ElectricShocker: // status.cpp:14641-14647
                if (--e.Val4 >= 0)
                {
                    StatusChange.Charge(map, bl, 0, 5 * e.Val1 * Combat.StatusOf(bl).MaxSp / 100);
                    return 1000;
                }
                return 0;
            case RangerSc.Camouflage: // status.cpp:14649-14655
                if (!StatusChange.Charge(map, bl, 0, 7 - e.Val1)) return 0;
                if (--e.Val4 >= 0) e.Val3++;
                return 1000;
        }
        return null;
    }

    /// <summary>status_change_end (status.cpp:13836-13844): the run stops.</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == RangerSc.WugDash && bl.IsWalking) Combat.StopWalking(map, bl, StopFlag.FixPos);
    }

    // ---- RA_WUGDASH ----

    /// <summary>
    /// The level of a running unit's run (SC_WUGDASH or SC_RUN), 0 when it is not running. unit_set_walkdelay keeps a
    /// running unit going (ud->state.running) and starts the run again when it can move (unit.cpp:2052-2054).
    /// </summary>
    public static int RunningLevel(Unit u) =>
        u.Sc.Get(RangerSc.WugDash)?.Val1 ?? u.Sc.Get(TaekwonSc.Run)?.Val1 ?? 0;

    /// <summary>
    /// unit_resume_running (unit.cpp:1846-1859): a wolf rider starts SC_WUGDASH again, anyone else SC_RUN, in the
    /// direction the unit faces, and a player gets ZC_NOTIFY_PLAYERMOVE (clif_walkok). The status start runs unit_run
    /// (status.cpp:13255-13261, 13294-13301). Difference: rathena uses ud->skill_lv, the level of the last skill; here the
    /// level of the run that was going (the same unless another skill was used while running).
    /// </summary>
    public static void ResumeRunning(MapInstance map, Unit bl, int lv)
    {
        if (bl.Map != map || bl.IsDead) return;
        if (bl is Player sd && IsRidingWug(sd))
        {
            var ok = StatusChange.ScStart4(map, bl, bl, RangerSc.WugDash, 100, lv, (int)bl.Dir, 0, 0, 0);
            UnitSkill.NoDamage(map, bl, bl, RA_WUGDASH, lv, ok);
            if (ok) Run(map, bl);
        }
        else
        {
            var ok = StatusChange.ScStart4(map, bl, bl, TaekwonSc.Run, 100, lv, (int)bl.Dir, 0, 0, 0);
            UnitSkill.NoDamage(map, bl, bl, TaekwonSkills.TK_RUN, lv, ok);
            if (ok) TaekwonSkills.Run(map, bl);
        }
        if (bl is Player p)
            p.Send(new ZcNotifyPlayermove { MoveStartTime = (uint)map.Now, MoveData = new Pos2((ushort)p.X, (ushort)p.Y, (ushort)p.ToX, (ushort)p.ToY, 8, 8) });
    }

    /// <summary>clif_parse_WalkToXY: no walking while running (clif.cpp:11395).</summary>
    public static bool IsRunning(Unit u) => u.Sc.Has(RangerSc.WugDash);

    public sealed class WargDash() : SplashSkillImpl(RA_WUGDASH)
    {
        [ThreadStatic] private static bool _noConsume;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 200; // ATK 300%

        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (IsRidingWug(p)) return true;
            UnitSkill.Fail(p, SkillId); // skill.cpp:8796-8800
            return false;
        }

        public override void BeforeCast(MapInstance map, Unit src, Unit target, int lv, ref int casttime)
        {
            if (src.Sc.Has(RangerSc.WugDash)) casttime = -1; // unit.cpp:2433-2435
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            if (target.Sc.Has(RangerSc.WugDash))
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.End(map, target, RangerSc.WugDash));
                _noConsume = true;
                return;
            }
            if (src is Player sd && IsRidingWug(sd))
            {
                var ok = StatusChange.ScStart4(map, src, target, RangerSc.WugDash, 100, lv, (int)target.Dir, 0, 0, 0);
                UnitSkill.NoDamage(map, src, target, SkillId, lv, ok);
                if (ok) Run(map, target); // status.cpp:13294-13301: the run starts with the status
            }
        }

        public override bool SkipConsume(Unit src) => _noConsume;
    }

    /// <summary>unit_run for SC_WUGDASH: run straight on until a wall or a unit; then hit everything around.</summary>
    // Ported from rathena src/map/unit.cpp:1043-1104 (commit 1c33058), GPL-3.0
    public static bool Run(MapInstance map, Unit bl)
    {
        if (bl.Sc.Get(RangerSc.WugDash) is not { } sce) return false;
        if (!Combat.CanMove(bl, map.Now))
        {
            StatusChange.End(map, bl, RangerSc.WugDash);
            return false;
        }
        int dx = PathSearchPort.DirX[sce.Val2 & 7], dy = PathSearchPort.DirY[sce.Val2 & 7];
        int tx = bl.X, ty = bl.Y, i;
        for (i = 0; i < MapInstance.AreaSize; i++)
        {
            if (!map.Cells.Walkable(tx + dx, ty + dy)) break;
            // if sprinting and there's a PC/Mob/NPC, block the path
            if (map.UnitsInRange(tx + dx, ty + dy, 0).Any(u => u.X == tx + dx && u.Y == ty + dy && !u.IsDead && u is Player or Mob or Npc)) break;
            tx += dx;
            ty += dy;
        }
        // can't run forward
        if ((tx == bl.X && ty == bl.Y) || tx == bl.X + 1 || ty == bl.Y + 1 || tx == bl.X - 1 || ty == bl.Y - 1)
        {
            RunHit(map, bl, sce);
            return false;
        }
        if (map.WalkTo(bl, tx, ty)) return true;
        // there must be an obstacle nearby: attempt walking one cell at a time
        do
        {
            tx -= dx;
            ty -= dy;
        } while (--i > 0 && !map.WalkTo(bl, tx, ty));
        if (i == 0)
        {
            RunHit(map, bl, sce);
            return false;
        }
        return true;
    }

    /// <summary>unit_run_hit for SC_WUGDASH (unit.cpp:1016-1036): stop and hit what is around.</summary>
    private static void RunHit(MapInstance map, Unit bl, StatusChangeEntry sce)
    {
        var lv = sce.Val1;
        StatusChange.End(map, bl, RangerSc.WugDash);
        if (bl is not Player) return;
        Combat.FixPos(map, bl);
        SkillImpls.Get(RA_WUGDASH)?.CastEndDamageId(map, bl, bl, lv, map.Now, SkillFlag.Level);
    }

    /// <summary>unit_walktoxy_timer (unit.cpp:751-753): a running unit at the end of its path keeps running.</summary>
    public static bool KeepRunning(MapInstance map, Unit bl) => IsRunning(bl) && Run(map, bl);

    // ---- SC_FEARBREEZE ----

    /// <summary>battle_calc_multi_attack for SC_FEARBREEZE: a normal bow attack may shoot 2 to 5 arrows.</summary>
    // Ported from rathena src/map/battle.cpp:4276-4310 (commit 1c33058), GPL-3.0
    public static int FearBreezeDiv(Unit? src, int weaponType, IBattleRandom rnd)
    {
        if (src is not Player sd || sd.Sc.Get(RangerSc.FearBreeze) is not { } sce || weaponType != 11 /* W_BOW */) return 1;
        if (Ammo.Equipped(sd) is not { Amount: > 1 } ammo) return 1;
        var chance = rnd.Next(100);
        var div = 1;
        switch (sce.Val1)
        {
            case >= 5 when chance < 4: div = 5; break; // 3 % chance to attack 5 times
            case >= 4 when chance < 7: div = 4; break; // 6 % chance to attack 4 times
            case >= 3 when chance < 10: div = 3; break; // 9 % chance to attack 3 times
            case >= 1 when chance < 13: div = 2; break; // 12 % chance to attack 2 times
        }
        div = Math.Min(div, ammo.Amount);
        sce.Val4 = div - 1;
        return div;
    }

    /// <summary>battle_weapon_attack (battle.cpp:7374-7380): the extra Fear Breeze arrows are used up.</summary>
    public static void ConsumeFearBreezeArrows(MapInstance map, Player sd)
    {
        if (map.Data!.Battle.Get("arrow_decrement", 1) == 0 || sd.Sc.Get(RangerSc.FearBreeze) is not { Val4: > 0 } sce) return;
        if (Ammo.Equipped(sd) is { } ammo && ammo.Amount >= sce.Val4)
        {
            Items.InventoryOps.Delete(sd, map.Data, ammo.Index, sce.Val4);
            sce.Val4 = 0;
        }
    }

    // ---- traps ----

    /// <summary>The Ranger trap units (skill.hpp UNT_MAGENTATRAP .. UNT_CLUSTERBOMB).</summary>
    public static bool IsRangerTrapUnit(int unitId) => unitId is >= SkillUnits.UntMagentaTrap and <= SkillUnits.UntClusterBomb;

    /// <summary>The Ranger traps: castendPos2 places the unit (flag 1 keeps the ammo for the group delete).</summary>
    public class ElementTrap(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    /// <summary>skills/archer/clusterbomb.cpp (rathena 1c33058, GPL-3.0): the weapon part that battle_calc_misc_attack adds
    /// (battle.cpp:6669-6675) runs at ATK 200 + 100 * lv %. Live batch 23: without it ro_server hit about 930 less.</summary>
    public sealed class ClusterBomb() : ElementTrap(RA_CLUSTERBOMB)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 100 + 100 * lv;
    }

    public sealed class FiringTrap() : ElementTrap(RA_FIRINGTRAP)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.Start(map, src, target, RangerSc.Burning, 50 + lv * 10, lv, 1000, src.Id, 0, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class IceboundTrap() : ElementTrap(RA_ICEBOUNDTRAP)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, RangerSc.Freezing, 50 + lv * 10, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    /// <summary>skill_trap_splash for the Ranger trap units (skill.cpp:11393-11430); t passed the trap's target check.</summary>
    public static void TrapSplash(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit t, long tick)
    {
        var data = map.Data!;
        switch (g.UnitId)
        {
            case SkillUnits.UntElectricShocker:
                if (t.Id == ss.Id || t is Mob { Mode: var mode } && (mode & Data.MobMode.StatusImmune) != 0) break;
                if (StatusChange.Start(map, ss, t, RangerSc.ElectricShocker, 10000, g.SkillLv, g.GroupId, 0, 0,
                        UnitSkill.Time2(map, g.SkillId, g.SkillLv), ScStart.NoRateDef))
                {
                    map.MoveBlock(t, u.X, u.Y);
                    Combat.FixPos(map, t);
                    UnitSkill.Damage(map, ss, t, tick, 0, 0, DmgvalIgnore, 1, g.SkillId, g.SkillLv, DamageType.Splash, u.Id);
                }
                break;
            case SkillUnits.UntMagentaTrap or SkillUnits.UntCobaltTrap or SkillUnits.UntMaizeTrap or SkillUnits.UntVerdureTrap:
                // the monster takes the trap's element until its status is calculated again
                if (t is Mob md && md.Data.Class != Data.MobClass.Boss)
                {
                    md.Status.DefEle = data.Skills.Get(g.SkillId)?.GetElement(g.SkillLv) ?? md.Status.DefEle;
                    md.Status.EleLv = g.SkillLv;
                }
                break;
            case SkillUnits.UntFiringTrap or SkillUnits.UntIceboundTrap or SkillUnits.UntClusterBomb:
                if (ss != t) SkillAttack.Attack(map, BattleFlagType.Misc, ss, ss, t, g.SkillId, g.SkillLv, tick, g.Val1 | SkillFlag.Level, u.Id);
                break;
        }
    }

    /// <summary>RA_DETONATOR: set off the caster's traps in the area.</summary>
    public sealed class Detonator() : SkillImpl(RA_DETONATOR)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            // map_foreachinallarea(skill_detonator, ..., BL_SKILL, src): the caster's traps in block order, not in the order
            // they were set (archer/detonator.cpp:14); a trap an earlier one used up is no longer set off
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            foreach (var su in SkillUnitBlocks.InArea(map, x - i, y - i, x + i, y + i))
                if (su.Cell.Alive && su.Group is { } g && SkillUnits.Groups(map).Contains(g))
                    SkillUnits.Detonate(map, g, su.Cell, src);
            SelfAnimation(map, src, SkillId, lv, tick);
        }
    }
}
