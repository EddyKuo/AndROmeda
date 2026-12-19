// Sura skills. Ported from rathena src/map/skills/acolyte/assimilatepower.cpp, cursedcircle.cpp, dragoncombo.cpp,
// earthshaker.cpp, fallenempire.cpp, flashcombo.cpp, gateofhell.cpp, gentletouchcure.cpp, gentletouchquiet.cpp,
// howlingoflion.cpp, knucklearrow.cpp, powervelocity.cpp, raisingdragon.cpp, rampageblaster.cpp, rideinlightening.cpp,
// skynetblow.cpp, tigercannon.cpp, windmill.cpp and skill_factory_acolyte.cpp:326-373 (SR_CRESCENTELBOW,
// SR_GENTLETOUCH_CHANGE / _ENERGYGAIN / _REVITALIZE, SR_LIGHTNINGWALK as StatusSkillImpl, SR_CRESCENTELBOW_AUTOSPELL as
// WeaponSkillImpl) (commit 1c33058), GPL-3.0, with:
//   skill.cpp skill_is_combo 2344-2349, skill_combo_toggle_inf 2384-2393, skill_combo 2436 / 2488-2495 (Skills/MonkSkills.cs),
//     skill_attack 2655-2662 (Knuckle Arrow's wall hit), skill_timerskill 3689-3720 / 3862-3895 (Sky Net Blow, Windmill,
//     Knuckle Arrow, the Flash Combo hits), skill_castend_nodamage_id 4600-4603 (SC_CURSEDCIRCLE_ATKER ends),
//     skill_check_condition_castbegin 8406-8409 / 8416-8422 / 8841-8873, skill_get_requirement 10034-10036 (Gate of Hell
//     SP), skill_delayfix 10410-10411 (Skills/UnitSkill.cs);
//   unit.cpp unit_skilluse_id2 2394-2399 (Gate of Hell / Tiger Cannon instant in the Fallen Empire combo);
//   status.cpp status_damage 1643-1644, status_get_hpbonus 3220-3223, status_get_spbonus 3371-3372, status_calc_regen
//     5450-5453, status_calc_watk 7377-7378 / 7406-7407, status_calc_aspd 8331-8332, status_change_start 12177-12197 /
//     12485-12486, status_change_end 13865-13889 / 15303-15306;
//   battle.cpp battle_status_block_damage 1572-1581 (SC_LIGHTNINGWALK), battle_calc_damage 1940-1947 (SC_GT_ENERGYGAIN),
//     battle_range_type 2688, battle_calc_element_damage 3694-3696, battle_calc_defense_reduction 4773-4774,
//     battle_calc_weapon_final_atk_modifiers 5207-5221 (SC_CRESCENTELBOW), battle_calc_weapon_attack 5677-5693,
//     battle_weapon_attack 7311-7330.
// Coverage: SR_DRAGONCOMBO, SR_SKYNETBLOW, SR_EARTHSHAKER, SR_FALLENEMPIRE, SR_TIGERCANNON, SR_RAMPAGEBLASTER,
// SR_CRESCENTELBOW (+ _AUTOSPELL), SR_CURSEDCIRCLE, SR_LIGHTNINGWALK, SR_KNUCKLEARROW, SR_WINDMILL, SR_RAISINGDRAGON,
// SR_ASSIMILATEPOWER, SR_POWERVELOCITY, SR_GATEOFHELL, SR_GENTLETOUCH_QUIET / _CURE / _ENERGYGAIN / _CHANGE /
// _REVITALIZE, SR_HOWLINGOFLION, SR_RIDEINLIGHTNING, SR_FLASHCOMBO and the Triple Attack - Dragon Combo - Fallen Empire -
// Tiger Cannon / Gate of Hell chain.
// Also (2026-12-15): the Cursed Circle Emperium / Guardian Stone check on GvG maps (skill.cpp:8852-8861, msg 382), Earth
// Shaker's -2 level skill packet (skill.cpp:3009-3011, in SkillAttack.Attack), Crescent Elbow's reflected base from
// the player formula (WeaponAttack.RightHandBaseDamage, battle.cpp:2515-2635), the Flash Combo timers surviving the
// caster's death (skill_cleartimerskill 4056-4066, SkillTimers.Clear).
// Left out: the fourth-job statuses that make the spheres free (SC_FIRST_FAITH_POWER and the others), the SC_GT_CHANGE ATK
// rate (battle.cpp:4585-4586: Renewal player damage is rebuilt from its parts afterwards, so it only reaches monsters,
// which never have it).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Sura sc_type values (status.hpp).</summary>
public static class SuraSc
{
    public const int CrescentElbow = 413, CursedCircleAtker = 414, CursedCircleTarget = 415, LightningWalk = 416, RaisingDragon = 417,
        GtEnergyGain = 418, GtChange = 419, GtRevitalize = 420, FlashCombo = 569, EarthShaker = 699;
}

public static class SuraSkills
{
    public const int SR_DRAGONCOMBO = 2326, SR_SKYNETBLOW = 2327, SR_EARTHSHAKER = 2328, SR_FALLENEMPIRE = 2329, SR_TIGERCANNON = 2330,
        SR_RAMPAGEBLASTER = 2332, SR_CRESCENTELBOW = 2333, SR_CURSEDCIRCLE = 2334, SR_LIGHTNINGWALK = 2335, SR_KNUCKLEARROW = 2336,
        SR_WINDMILL = 2337, SR_RAISINGDRAGON = 2338, SR_ASSIMILATEPOWER = 2340, SR_POWERVELOCITY = 2341,
        SR_CRESCENTELBOW_AUTOSPELL = 2342, SR_GATEOFHELL = 2343, SR_GENTLETOUCH_QUIET = 2344, SR_GENTLETOUCH_CURE = 2345,
        SR_GENTLETOUCH_ENERGYGAIN = 2346, SR_GENTLETOUCH_CHANGE = 2347, SR_GENTLETOUCH_REVITALIZE = 2348, SR_HOWLINGOFLION = 2517,
        SR_RIDEINLIGHTNING = 2518, SR_FLASHCOMBO = 5009;
    private const int ScCloakingExceed = 364, ScShadowForm = 448, ScSvRootTwist = 632, ScCamouflage = 348, ScStealthField = 357;
    private const int MobIdGuardianStone1 = 1907, MobIdGuardianStone2 = 1908, AreaSize = 14;
    private const int FailDuplicate = 19; // USESKILL_FAIL_DUPLICATE

    public static void Register(Action<SkillImpl> add)
    {
        add(new DragonCombo());
        add(new SkyNetBlow());
        add(new EarthShaker());
        add(new FallenEmpire());
        add(new TigerCannon());
        add(new RampageBlaster());
        add(new CrescentElbow());
        add(new WeaponSkillImpl(SR_CRESCENTELBOW_AUTOSPELL));
        add(new CursedCircle());
        add(new StatusSkillImpl(SR_LIGHTNINGWALK));
        add(new KnuckleArrow());
        add(new Windmill());
        add(new RaisingDragon());
        add(new AssimilatePower());
        add(new PowerVelocity());
        add(new GateOfHell());
        add(new GentleTouchQuiet());
        add(new GentleTouchCure());
        add(new StatusSkillImpl(SR_GENTLETOUCH_ENERGYGAIN));
        add(new StatusSkillImpl(SR_GENTLETOUCH_CHANGE));
        add(new StatusSkillImpl(SR_GENTLETOUCH_REVITALIZE));
        add(new HowlingOfLion());
        add(new RideInLightning());
        add(new FlashCombo());
    }

    private static bool InCombo(Unit u, int after) => u.Sc.Get(MonkSc.Combo)?.Val1 == after;

    private static void SelfDamagePacket(MapInstance map, Unit src, int skillId, int lv, long tick) =>
        UnitSkill.Damage(map, src, src, tick, Combat.StatusOf(src).Amotion, 0, -1, 1, skillId, lv, DamageType.Single);

    private static bool IsBoss(Unit u) => u is Mob { Data.Class: MobClass.Boss };

    public sealed class DragonCombo() : WeaponSkillImpl(SR_DRAGONCOMBO)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 100 + 80 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 1 + lv, lv, UnitSkill.Time(map, SkillId, lv));
    }

    public sealed class SkyNetBlow() : SplashSkillImpl(SR_SKYNETBLOW)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 200 * lv + src.Status.Agi / 6; // !TODO: Confirm AGI bonus
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
            if (SkillAttack.AreaTemp[2] == 0) SelfDamagePacket(map, src, SkillId, lv, tick);
        }
    }

    public sealed class EarthShaker() : WeaponSkillImpl(SR_EARTHSHAKER)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (target is Mob { Guardian: null }) // a mob (boss included) and not a guardian type
                StatusChange.ScStart1(map, src, target, SuraSc.EarthShaker, 100, lv, UnitSkill.Time2(map, SkillId, lv));
            StatusChange.ScStart1(map, src, target, Sc.Stun, 25 + 5 * lv, lv, UnitSkill.Time(map, SkillId, lv));
            StatusChange.End(map, target, ScSvRootTwist);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var t = target.Unit;
            if (t is not null && (StatusChange.IsHiding(t) || t.Sc.Has(ScCamouflage) || t.Sc.Has(ScStealthField) || t.Sc.Has(ScShadowForm)))
            {
                ratio += -100 + 300 * lv; // [(Skill Level x 300) x (Caster Base Level / 100) + (Caster STR x 3)] %
                RangerSkills.LvlDmod(src, ref ratio, 100);
                ratio += src.Status.Str * 3;
            }
            else
            {
                ratio += -100 + 400 * lv; // [(Skill Level x 400) x (Caster Base Level / 100) + (Caster STR x 2)] %
                RangerSkills.LvlDmod(src, ref ratio, 100);
                ratio += src.Status.Str * 2;
            }
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                // by default cloaking skills are removed by aoe skills, so only hiding and Cloaking Exceed here
                base.CastEndDamageId(map, src, target, lv, tick, flag);
                StatusChange.End(map, target, ScCloakingExceed);
                if (target.Sc.Get(ScShadowForm) is { } sf && map.Random.Next(100) < 100 - sf.Val1 * 10) // [100 - (Skill Level x 10)] %
                    StatusChange.End(map, target, ScShadowForm);
                return;
            }
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f), skillUnits: true, hidden: true);
            SelfDamagePacket(map, src, SkillId, lv, tick);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.CastEndDamageId(map, src, src, SkillId, lv, tick, flag);
    }

    public sealed class FallenEmpire() : WeaponSkillImpl(SR_FALLENEMPIRE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 300 * lv; // ATK [(Skill Level x 300 + 100) x Caster Base Level / 150] %
            RangerSkills.LvlDmod(src, ref ratio, 150);
        }

        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => InCombo(p, SR_DRAGONCOMBO); // skill.cpp:8841-8844
    }

    public sealed class TigerCannon() : WeaponSkillImpl(SR_TIGERCANNON)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var s = src.Status;
            var hp = (uint)(s.MaxHp * (10 + lv * 2) / 100);
            var sp = (uint)(s.MaxSp * (5 + lv) / 100);
            if ((mflag & 8) != 0) ratio += -100 + (int)((hp + sp) / 2); // [((Caster consumed HP + SP) / 2) x Caster Base Level / 100] %
            else ratio += -100 + (int)((hp + sp) / 4); // [((Caster consumed HP + SP) / 4) x Caster Base Level / 100] %
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (src.Unit?.Sc.Has(SuraSc.GtRevitalize) == true) ratio += ratio * 30 / 100;
        }

        public override void BeforeCast(MapInstance map, Unit src, Unit target, int lv, ref int casttime)
        {
            if (InCombo(src, SR_FALLENEMPIRE)) casttime = -1; // unit.cpp:2394-2399
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                base.CastEndDamageId(map, src, target, lv, tick, flag | SkillFlag.Animation);
                return;
            }
            if (src is not Player) return;
            // only apply the combo bonus when Tiger Cannon is not used through Flash Combo
            if (InCombo(src, SR_FALLENEMPIRE) && !src.Sc.Has(SuraSc.FlashCombo)) flag |= 8;
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f), skillUnits: true);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, src, SkillId, lv, tick, flag);
        }
    }

    public sealed class GateOfHell() : WeaponSkillImpl(SR_GATEOFHELL)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var sc = src.Unit?.Sc;
            if (sc?.Get(MonkSc.Combo)?.Val1 == SR_FALLENEMPIRE) ratio += -100 + 800 * lv;
            else ratio += -100 + 500 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (sc?.Has(SuraSc.GtRevitalize) == true) ratio += ratio * 30 / 100;
        }

        public override void BeforeCast(MapInstance map, Unit src, Unit target, int lv, ref int casttime)
        {
            if (InCombo(src, SR_FALLENEMPIRE)) casttime = -1; // unit.cpp:2394-2399
        }
    }

    public sealed class RampageBlaster() : SplashSkillImpl(SR_RAMPAGEBLASTER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (target.Unit?.Sc.Has(SuraSc.EarthShaker) == true)
            {
                ratio += 1400 + 550 * lv;
                RangerSkills.LvlDmod(src, ref ratio, 120);
            }
            else
            {
                ratio += 900 + 350 * lv;
                RangerSkills.LvlDmod(src, ref ratio, 150);
            }
            if (src.Unit?.Sc.Has(SuraSc.GtChange) == true) ratio += ratio * 30 / 100;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    public sealed class CrescentElbow() : StatusSkillImpl(SR_CRESCENTELBOW)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (!p.Sc.Has(SuraSc.CrescentElbow)) return true;
            UnitSkill.Fail(p, SkillId, (SkillFail)FailDuplicate); // skill.cpp:8846-8850
            return false;
        }
    }

    public sealed class CursedCircle() : SkillImpl(SR_CURSEDCIRCLE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var time = UnitSkill.Time(map, SkillId, lv);
            if ((flag & 1) != 0)
            {
                if (IsBoss(target)) return;
                if (StatusChange.ScStart2(map, src, target, SuraSc.CursedCircleTarget, 100, lv, src.Id, time))
                {
                    if (target is Mob md) MobAi.UnlockTarget(map, md, map.Now);
                    map.SendArea(src.X, src.Y, new Protocol.ZcBladestop { SrcId = (uint)src.Id, TargetId = (uint)target.Id, Flag = 1 });
                }
                return;
            }
            SelfDamagePacket(map, src, SkillId, lv, tick);
            var limit = src is Player p ? p.SkillState.SpiritBallOld : 15; // assume 15 spheres for non-players
            var count = 0;
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, flag | SkillFlag.BctEnemy | 1, bl =>
            {
                if (count >= limit) return; // map_forcountinrange
                count++;
                UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, flag | SkillFlag.BctEnemy | 1);
            });
            if (src is Player sd) SpiritBalls.Del(map, sd, count);
            UnitSkill.NoDamage(map, src, src, SkillId, lv,
                StatusChange.ScStart2(map, src, src, SuraSc.CursedCircleAtker, 100, lv, count, time));
        }
    }

    public sealed class KnuckleArrow() : SkillImpl(SR_KNUCKLEARROW)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if ((mflag & 4) != 0)
            {
                // ATK [(Skill Level x 150) + (1000 x Target current weight / Maximum weight) + (Target Base Level x 5) x (Caster Base Level / 150)] %
                ratio += -100 + 150 * lv + target.Level * 5;
                if (target.Player is { } tsd && tsd.Status.Weight != 0)
                    ratio += WeightStatus.Percent(tsd); // pc_getpercentweight (skills/acolyte/knucklearrow.cpp:22-23)
                RangerSkills.LvlDmod(src, ref ratio, 150);
            }
            else
            {
                if (target.Unit is { } t && IsBoss(t)) ratio += 400 + 200 * lv;
                else ratio += 400 + 100 * lv; // ATK [(Skill Level x 100 + 500) x Caster Base Level / 100] %
                RangerSkills.LvlDmod(src, ref ratio, 100);
            }
            if (src.Unit?.Sc.Has(SuraSc.GtChange) == true) ratio += ratio * 30 / 100;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // the direction from the target to the caster before the caster is moved to the target
            var dirKa = target.X == src.X && target.Y == src.Y ? (int)target.Dir : SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
            if (Knockback.CheckUnitMovePos(map, 5, src, target.X, target.Y, true, true))
                Knockback.Blown(map, src, src, 1, (dirKa + 4) % 8, BlownFlag.None); // the caster ends one cell next to the target
            SkillTimers.Add(map, src, tick + 300, target.Id, dirKa, 0, SkillId, lv, (int)BattleFlagType.Weapon, flag | SkillFlag.Level | 2);
        }

        /// <summary>skill_timerskill SR_KNUCKLEARROW + skill_attack's wall check (skill.cpp:2655-2662): a target that
        /// could not be pushed all the way takes a second hit 300 / 600 ms later (flag 4).</summary>
        internal static void Timer(MapInstance map, Unit src, Unit target, SkillTimers.Entry skl, long tick)
        {
            int ox = target.X, oy = target.Y;
            var damage = SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, skl.SkillId, skl.SkillLv, tick, skl.Flag | SkillFlag.Level);
            if ((skl.Flag & 4) != 0 || target.IsDead || damage <= 0) return;
            var blew = map.Data!.Skills.Get(skl.SkillId)?.GetBlewCount(skl.SkillLv) ?? 0;
            if (blew <= 0) return;
            // boss and knockback-immune targets stay in place and get no bonus (BLOWN_MD_KNOCKBACK_IMMUNE)
            if (target is Mob m && (m.Mode & MobMode.KnockbackImmune) != 0) return;
            if (Combat.Distance(target.X - ox, target.Y - oy) < blew)
                SkillTimers.Add(map, src, tick + 300 * ((skl.Flag & 2) != 0 ? 1 : 2), target.Id, 0, 0, skl.SkillId, skl.SkillLv,
                    (int)BattleFlagType.Weapon, skl.Flag | 4);
        }
    }

    public sealed class Windmill() : SplashSkillImpl(SR_WINDMILL)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (target is Player)
                SkillTimers.Add(map, src, tick + Combat.StatusOf(src).Amotion, target.Id, 0, 0, SkillId, lv, (int)BattleFlagType.Weapon, 0);
            else if (target is Mob)
                StatusChange.ScStart1(map, src, target, Sc.Stun, 100, lv, 1000 + 1000 * map.Random.Next(3));
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + src.Level + src.Status.Dex; // ATK [(Caster Base Level + Caster DEX) x Caster Base Level / 100] %
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, src, SkillId, lv, tick, flag);
        }

        /// <summary>skill_timerskill SR_WINDMILL (skill.cpp:3862-3870): a standing player is made to sit.</summary>
        internal static void Timer(MapInstance map, Player tsd)
        {
            if (Sitting.IsSitting(tsd)) return;
            Sitting.SetSit(map, tsd);
            Sitting.NotifySit(map, tsd); // skill_sit's skill bonuses are not ported
        }
    }

    public sealed class RaisingDragon() : StatusSkillImpl(SR_RAISINGDRAGON)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var max = 5 + lv;
            StatusChange.ScStart1(map, src, target, MonkSc.ExplosionSpirits, 100, lv, UnitSkill.Time(map, SkillId, lv));
            for (var i = 0; i < max; i++) // don't call more than max available spheres
                SpiritBalls.Add(map, sd, UnitSkill.Time(map, SkillId, lv), max);
            base.CastEndNoDamageId(map, src, target, lv, tick, flag);
        }
    }

    public sealed class AssimilatePower() : SkillImpl(SR_ASSIMILATEPOWER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                var amount = 0;
                var vs = map.World is { } w && w.MapFlags.On(map.Name, MapFlags.Pvp);
                if (target is Player dstsd && (src == dstsd || vs) && !IsGunslinger(map, dstsd)
                    && dstsd.SkillState.SpiritBall > 0)
                {
                    amount = dstsd.SkillState.SpiritBall;
                    SpiritBalls.Del(map, dstsd, dstsd.SkillState.SpiritBall);
                }
                // spirit charms (KO_*) are not ported
                if (amount != 0 && src is Player sd) Items.ItemUse.PercentHeal(map, sd, 0, amount);
                UnitSkill.NoDamage(map, src, target, SkillId, lv, amount != 0);
                return;
            }
            SelfDamagePacket(map, src, SkillId, lv, tick);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.BctSelf | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f));
        }

        private static bool IsGunslinger(MapInstance map, Player p) =>
            map.Data is { } data && data.Jobs.IsJob(data.Jobs.Get(p.Character.Class)?.MapId ?? 0, JobDb.FirstMask, "GUNSLINGER");
    }

    public sealed class PowerVelocity() : SkillImpl(SR_POWERVELOCITY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is not Player dstsd) return;
            if (src is Player sd && dstsd.SkillState.SpiritBall <= 5)
                for (var i = 0; i <= 5; i++)
                {
                    SpiritBalls.Add(map, dstsd, UnitSkill.Time(map, SkillIds.MO_CALLSPIRITS, SkillTree.Check(sd, SkillIds.MO_CALLSPIRITS)), i);
                    SpiritBalls.Del(map, sd, sd.SkillState.SpiritBall);
                }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class GentleTouchQuiet() : WeaponSkillImpl(SR_GENTLETOUCH_QUIET)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            var st = Combat.StatusOf(src);
            // [(Skill Level x 5) + (Caster DEX + Caster Base Level) / 10]
            StatusChange.ScStart1(map, src, target, Sc.Silence, 5 * lv + (st.Dex + Combat.Side(src).Level) / 10, lv, UnitSkill.Time(map, SkillId, lv));
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 100 * lv + src.Status.Dex;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class GentleTouchCure() : SkillImpl(SR_GENTLETOUCH_CURE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is not Mob { Data.Id: MobIdEmperium } and not Mob { Data.Class: MobClass.Battlefield })
                SkillHelpers.Heal(map, target, 120 * lv + Combat.MaxHp(target) * lv / 100, 0);
            var st = Combat.StatusOf(src);
            // rnd_chance((lv * 5 + (DEX + base level) / 4) - rnd_value(1, 10), 100)
            if (!target.Sc.Empty && map.Random.Next(100) < lv * 5 + (st.Dex + Combat.Side(src).Level) / 4 - (1 + map.Random.Next(10)))
            {
                foreach (var t in new[] { Sc.Stone, Sc.Freeze, Sc.Stun, Sc.Poison, Sc.Silence, Sc.Blind, 52 /* SC_HALLUCINATION */ })
                    StatusChange.End(map, target, t);
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class HowlingOfLion() : SplashSkillImpl(SR_HOWLINGOFLION)
    {
        // SC_SWINGDANCE .. SC_UNLIMITEDHUMMINGVOICE (Minstrel / Wanderer songs) and SC_NETHERWORLD
        private static readonly int[] Songs = [393, 394, 395, 396, 397, 398, 412, 399, 400, 401, 402, 403, 404, 405, 406, 407, 408, 409, 410];

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 500 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        protected override long SplashDamage(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            foreach (var t in Songs) StatusChange.End(map, target, t);
            return base.SplashDamage(map, src, target, lv, tick, flag | SkillFlag.Animation);
        }

        protected override bool SplashHitsSkillUnits => false; // splash_target(src)

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    public sealed class RideInLightning() : SplashSkillImpl(SR_RIDEINLIGHTNING)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) =>
            d.Div = src.Player is not null ? Math.Max(1, lv) : 1;

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 40 * lv;
            if (src.Player is { } sd && sd.Status.Weapon == WKnuckle) ratio += 50 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        protected override bool SplashHitsSkillUnits => false; // BL_CHAR
    }

    public sealed class FlashCombo() : SkillImpl(SR_FLASHCOMBO)
    {
        private static readonly int[] Combo = [SR_DRAGONCOMBO, SR_FALLENEMPIRE, SR_TIGERCANNON];
        private static readonly int[] Delay = [0, 750, 1250];

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd) // disable attacking / acting / moving for the skill's duration
            {
                sd.AttackableTime = sd.CanActTick = tick + Delay[2];
                Items.ItemUse.SetCanUseItemTick(sd, tick + Delay[2]);
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart1(map, src, src, SuraSc.FlashCombo, 100, lv, UnitSkill.Time(map, SkillId, lv)));
            for (var i = 0; i < Combo.Length; i++)
                SkillTimers.Add(map, src, tick + Delay[i], target.Id, 0, 0, Combo[i], lv, (int)BattleFlagType.Weapon, flag | SkillFlag.Level);
        }
    }

    // ---- shared switches (Skills/MonkSkills.cs, SkillTimers.cs, UnitSkill.cs) ----

    /// <summary>skill_is_combo for the Sura skills (skill.cpp:2344-2349).</summary>
    public static int IsCombo(int skillId) => skillId switch
    {
        SR_DRAGONCOMBO => 1,
        SR_FALLENEMPIRE or SR_TIGERCANNON or SR_GATEOFHELL => 2,
        _ => 0,
    };

    /// <summary>skill_combo_toggle_inf (skill.cpp:2384-2393).</summary>
    public static void ToggleInf(MapInstance map, Player sd, int skillId, int inf)
    {
        if (skillId == SkillIds.MO_TRIPLEATTACK && SkillTree.Check(sd, SR_DRAGONCOMBO) > 0) Skills.Combo.SkillInfo(map, sd, SR_DRAGONCOMBO, inf);
        else if (skillId == SR_FALLENEMPIRE)
        {
            Skills.Combo.SkillInfo(map, sd, SR_GATEOFHELL, inf);
            Skills.Combo.SkillInfo(map, sd, SR_TIGERCANNON, inf);
        }
    }

    /// <summary>skill_combo's Sura windows (skill.cpp:2488-2495): true when the next combo opens.</summary>
    public static bool OpensCombo(Player sd, int skillId) => skillId switch
    {
        SR_DRAGONCOMBO => SkillTree.Check(sd, SR_FALLENEMPIRE) > 0,
        SR_FALLENEMPIRE => SkillTree.Check(sd, SR_TIGERCANNON) > 0 || SkillTree.Check(sd, SR_GATEOFHELL) > 0,
        _ => false,
    };

    /// <summary>skill_check_condition_castbegin's sphere cases (skill.cpp:8416-8422, 8852-8873). False = fail.</summary>
    public static bool CheckSpheres(Player sd, SkillData s, int lv, ref int req)
    {
        var st = sd.SkillState;
        switch (s.Id)
        {
            case SR_RIDEINLIGHTNING:
                if (st.SpiritBall > 0 && st.SpiritBall < req) st.SpiritBallOld = req = st.SpiritBall;
                else st.SpiritBallOld = req;
                break;
            case SR_CURSEDCIRCLE:
                if (sd.Map is { World: { } w } m && WoeBattle.FlagGvg2(w, m.Name) && NearSiegeStone(m, sd, s.GetSplash(lv)))
                {
                    // You're too close to a stone or emperium to use this skill. (skill.cpp:8853-8861)
                    sd.Send(ScriptUnits.MessagePacket(sd, System.Text.Encoding.Latin1.GetBytes(m.Data!.Msg(382)), true, 0xFF0000));
                    return false;
                }
                if (st.SpiritBall > 0) st.SpiritBallOld = req = st.SpiritBall;
                else { UnitSkill.Fail(sd, s.Id); return false; }
                break;
            case SR_GATEOFHELL:
                if (st.SpiritBall > 0) st.SpiritBallOld = req;
                break;
        }
        return true;
    }

    /// <summary>map_foreachinallrange(mob_count_sub, MOBID_EMPERIUM, MOBID_GUARDIAN_STONE1, MOBID_GUARDIAN_STONE2) (skill.cpp:8854-8855).</summary>
    private static bool NearSiegeStone(MapInstance map, Unit src, int range) =>
        map.UnitsInRange(src.X, src.Y, range, others: false).Any(u => u is Mob { Data.Id: MobIdEmperium or MobIdGuardianStone1 or MobIdGuardianStone2 } && MapInstance.InArea(u.X, u.Y, src.X, src.Y, range));

    /// <summary>skill_get_requirement: Gate of Hell costs 10% less SP in the Fallen Empire combo (skill.cpp:10034-10036).</summary>
    public static int AdjustSp(Player sd, int skillId, int sp) =>
        skillId == SR_GATEOFHELL && InCombo(sd, SR_FALLENEMPIRE) ? sp - sp * 10 / 100 : sp;

    /// <summary>skill_timerskill's Sura cases (skill.cpp:3689-3720, 3862-3895): true when handled.</summary>
    public static bool TimerSkill(MapInstance map, Unit src, Unit target, SkillTimers.Entry skl, long tick)
    {
        switch (skl.SkillId)
        {
            case SR_DRAGONCOMBO or SR_FALLENEMPIRE or SR_TIGERCANNON:
                // the Flash Combo hits: a dead player still lands them (skill.cpp:3704-3720)
                if (src is not Player sd) return true;
                if (target.IsDead) return true;
                if (Combat.Distance(src, target) >= 3) return true;
                UnitSkill.CastEndDamageId(map, src, target, skl.SkillId, SkillTree.Check(sd, skl.SkillId), tick, 0);
                return true;
            case SR_KNUCKLEARROW:
                if (src.IsDead || target.IsDead) return true;
                KnuckleArrow.Timer(map, src, target, skl, tick);
                return true;
            case SR_WINDMILL:
                if (src.IsDead || target.IsDead) return true;
                if (target is Player tsd) Windmill.Timer(map, tsd);
                return true;
        }
        return false;
    }

    /// <summary>skill_castend_nodamage_id: any other no-damage skill ends SC_CURSEDCIRCLE_ATKER (skill.cpp:4600-4603).</summary>
    public static void AfterNoDamage(MapInstance map, Unit src, int skillId)
    {
        if (skillId != SR_CURSEDCIRCLE && skillId != NpcStatusSkills.NPC_SR_CURSEDCIRCLE && src.Sc.Has(SuraSc.CursedCircleAtker)) StatusChange.End(map, src, SuraSc.CursedCircleAtker);
    }

    // ---- status hooks (ThirdJobHooks.cs, ThirdJobExtras.cs) ----

    /// <summary>status_change_start's val setup (status.cpp:12177-12197, 12485-12486).</summary>
    public static void StartValues(Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4)
    {
        var jobLv = bl is Player p ? p.Character.JobLevel : -1;
        switch (type)
        {
            case SuraSc.CrescentElbow:
                val2 = (jobLv >= 0 ? jobLv : 50) / 2 + (50 + 5 * val1);
                break;
            case SuraSc.LightningWalk: // [(Job Level / 2) + (40 + 5 * Skill Level)] %
                val1 = (jobLv >= 0 ? jobLv : 2) / 2 + 40 + 5 * val1;
                break;
            case SuraSc.GtEnergyGain:
                val2 = 10 + 5 * val1; // sphere gain chance
                break;
            case SuraSc.GtChange: // there is no DEF increase as the skill description says
                val2 = val1 * 8; // ATK increase
                val3 = Combat.StatusOf(bl).Agi * val1 / 60; // ASPD increase: [(Target AGI x Skill Level) / 60] %
                break;
            case SuraSc.GtRevitalize: // there is no VIT, ASPD or speed increase as the skill description says
                val2 = 2 * val1; // MaxHP: [(Skill Level * 2)]%
                val3 = val1 * 30 + 50; // natural HP recovery increase: [(Skill Level x 30) + 50] %
                val4 = val1 * 20; // STAT DEF increase
                break;
            case SuraSc.FlashCombo:
                val2 = 20 * val1 + 20; // ATK bonus
                break;
        }
    }

    /// <summary>status_change_end's Sura cases (status.cpp:13865-13889, 15303-15306).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case SuraSc.CursedCircleAtker:
                if (e.Val2 == 0) break;
                // the default area size: the caster could have been knocked back and still has to free the targets
                foreach (var t in map.UnitsInRange(bl.X, bl.Y, AreaSize + 3).Where(u => Combat.CheckDistance(u, bl, AreaSize + 3)).ToList())
                    if (t.Sc.Get(SuraSc.CursedCircleTarget) is { } tce && tce.Val2 == bl.Id)
                    {
                        map.SendArea(t.X, t.Y, new Protocol.ZcBladestop { SrcId = (uint)t.Id, TargetId = (uint)tce.Val2, Flag = 0 }); // status.cpp:15303-15306
                        StatusChange.End(map, t, SuraSc.CursedCircleTarget);
                    }
                break;
            case SuraSc.RaisingDragon:
                if (bl is Player sd && !sd.IsDead)
                {
                    var i = Math.Min(sd.SkillState.SpiritBall, 5);
                    SpiritBalls.Del(map, sd, sd.SkillState.SpiritBall);
                    StatusChange.End(map, bl, MonkSc.ExplosionSpirits);
                    for (; i > 0; i--)
                        SpiritBalls.Add(map, sd, UnitSkill.Time(map, SkillIds.MO_CALLSPIRITS, SkillTree.Check(sd, SkillIds.MO_CALLSPIRITS)), 5);
                }
                break;
            case SuraSc.CursedCircleTarget:
                if (map.Find(e.Val2) is { } src && src.Sc.Get(SuraSc.CursedCircleAtker) is { } atk && --atk.Val2 == 0)
                {
                    map.SendArea(bl.X, bl.Y, new Protocol.ZcBladestop { SrcId = (uint)bl.Id, TargetId = (uint)e.Val2, Flag = 0 });
                    StatusChange.End(map, src, SuraSc.CursedCircleAtker);
                }
                break;
        }
    }

    /// <summary>status_get_hpbonus STATUS_BONUS_RATE (status.cpp:3220-3223).</summary>
    public static int MaxHpRate(StatusChanges sc) => (sc.Get(SuraSc.RaisingDragon)?.Val1 ?? 0) + (sc.Get(SuraSc.GtRevitalize)?.Val2 ?? 0);

    /// <summary>status_get_spbonus STATUS_BONUS_RATE (status.cpp:3371-3372).</summary>
    public static int MaxSpRate(StatusChanges sc) => sc.Get(SuraSc.RaisingDragon)?.Val1 ?? 0;

    /// <summary>status_calc_watk (status.cpp:7377-7378, 7406-7407).</summary>
    public static int Watk(StatusChanges sc) => (sc.Get(SuraSc.GtChange)?.Val2 ?? 0) + (sc.Get(SuraSc.FlashCombo)?.Val2 ?? 0);

    /// <summary>status_calc_aspd(.., false) (status.cpp:8331-8332).</summary>
    public static int AspdBonus(StatusChanges sc) => sc.Get(SuraSc.GtChange)?.Val3 ?? 0;

    /// <summary>status_calc_regen: SC_GT_REVITALIZE raises the HP regen amount (status.cpp:5450-5453).</summary>
    public static int RegenHp(StatusChanges sc, int hp) =>
        sc.Get(SuraSc.GtRevitalize) is { } gt ? hp + Math.Clamp(hp * gt.Val3 / 100, 1, short.MaxValue) : hp;

    /// <summary>battle_calc_defense_reduction: SC_GT_REVITALIZE on the target (battle.cpp:4773-4774).</summary>
    public static int TargetDef1(Unit? target) => target?.Sc.Get(SuraSc.GtRevitalize)?.Val4 ?? 0;

    /// <summary>status_damage: SC_RAISINGDRAGON ends at 1000 HP or less (status.cpp:1643-1644).</summary>
    public static void AfterDamage(MapInstance map, Unit target)
    {
        if (target.Sc.Has(SuraSc.RaisingDragon) && !target.IsDead && Combat.Hp(target) <= 1000) StatusChange.End(map, target, SuraSc.RaisingDragon);
    }

    /// <summary>battle_calc_weapon_attack's skill damage after the critical bonus (battle.cpp:5677-5693).</summary>
    public static long AfterCritAdd(BattleUnit src, BattleUnit target, int skillId, int lv, int mflag)
    {
        switch (skillId)
        {
            case SR_TIGERCANNON: // (Tiger Cannon skill level x 240) + (Target Base Level x 40)
                return (mflag & 8) != 0 ? lv * 500 + target.Level * 40 : lv * 240 + target.Level * 40;
            case SR_GATEOFHELL:
            {
                var s = src.Status;
                double bonus = 1 + lv * 2 / 10;
                long add = s.MaxHp - Combat.Hp(src.Unit!);
                if (src.Unit!.Sc.Get(MonkSc.Combo)?.Val1 == SR_FALLENEMPIRE)
                    return add + (long)(s.MaxSp * bonus) + 40 * src.Level;
                var sp = src.Player?.Character.Sp ?? s.MaxSp;
                return add + (long)(sp * bonus) + 10 * src.Level;
            }
        }
        return 0;
    }

    /// <summary>battle_calc_element_damage: these skills take the weapon element but deal neutral damage (battle.cpp:3694-3696).</summary>
    public static bool ForcedNeutral(int skillId) => skillId is SR_FALLENEMPIRE or SR_CRESCENTELBOW_AUTOSPELL or SR_GATEOFHELL;

    /// <summary>battle_range_type: Rampage Blaster is ranged (battle.cpp:2688).</summary>
    public static bool IsLongRange(int skillId) => skillId == SR_RAMPAGEBLASTER;

    /// <summary>battle_status_block_damage SC_LIGHTNINGWALK (battle.cpp:1572-1581): the target steps next to the attacker
    /// and takes nothing (ATK_DEF).</summary>
    public static bool LightningWalk(Unit? src, Unit target, int flag, IBattleRandom rnd)
    {
        if (src is null || target.Sc.Get(SuraSc.LightningWalk) is not { } sce || (flag & BfMagic) != 0 || (flag & BfLong) == 0) return false;
        if (rnd.Next(100) >= sce.Val1 || target.Map is not { } map) return false;
        var dir = target.X == src.X && target.Y == src.Y ? (int)target.Dir : SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
        if (Knockback.MovePos(map, target, src.X - PathSearchPort.DirX[dir], src.Y - PathSearchPort.DirY[dir], true, true))
        {
            Knockback.Blown(map, target);
            target.Dir = (Dir)dir;
        }
        StatusChange.End(map, target, SuraSc.LightningWalk);
        return true;
    }

    /// <summary>battle_calc_damage SC_GT_ENERGYGAIN (battle.cpp:1940-1947): a player hit by a weapon may gain spheres.</summary>
    public static void EnergyGainOnHit(Unit? target, int flag, IBattleRandom rnd)
    {
        if (target is not Player sd || (flag & BfWeapon) == 0 || sd.Sc.Get(SuraSc.GtEnergyGain) is not { } sce) return;
        if (rnd.Next(100) < sce.Val2) EnergyGain(sd, sce);
    }

    /// <summary>battle_weapon_attack (battle.cpp:7311-7330): a normal attack may give the attacker and the target spheres.</summary>
    public static void EnergyGainOnNormalAttack(MapInstance map, Unit src, Unit target)
    {
        if (src is Player sd && sd.Sc.Get(SuraSc.GtEnergyGain) is { } sce && map.Random.Next(100) < sce.Val2) EnergyGain(sd, sce);
        if (target is Player tsd && tsd.Sc.Get(SuraSc.GtEnergyGain) is { } tce && map.Random.Next(100) < tce.Val2) EnergyGain(tsd, tce);
    }

    private static void EnergyGain(Player sd, StatusChangeEntry sce)
    {
        if (sd.Map is not { } map) return;
        var spheres = 5 + (sd.Sc.Get(SuraSc.RaisingDragon)?.Val1 ?? 0);
        SpiritBalls.Add(map, sd, UnitSkill.Time2(map, SR_GENTLETOUCH_ENERGYGAIN, sce.Val1), spheres);
    }

    /// <summary>battle_calc_weapon_final_atk_modifiers SC_CRESCENTELBOW (battle.cpp:5207-5221): a short-range weapon hit
    /// may be returned. The target still takes the hit; the attacker takes the returned damage.</summary>
    public static void CrescentElbowReturn(MapInstance map, Unit src, Unit target, long damage, int flag, long tick)
    {
        if (target.Sc.Get(SuraSc.CrescentElbow) is not { } sce || (flag & BfShort) == 0 || (flag & BfWeapon) == 0) return;
        if (map.Random.Next(100) >= sce.Val2) return;
        var tside = Combat.Side(target);
        // ATK [{(Target HP / 100) x Skill Level} x Caster Base Level / 125] % + [Received damage x {1 + (Skill Level x 0.2)}]
        var ratio = (int)((long)(Combat.Hp(src) / 100) * sce.Val1 * tside.Level / 125);
        if (ratio > 5000) ratio = 5000; // maximum of 5000% ATK
        // battle_calc_base_damage(target, tstatus, &tstatus->rhw, tsc, sstatus->size, 0): the player formula for a Sura
        long baseDmg = WeaponAttack.RightHandBaseDamage(tside, Combat.Side(src), map.Data!, new MapBattleRandom(map.Random));
        var rdamage = baseDmg * ratio / 100 + damage * (10 + sce.Val1 * 20 / 10) / 10;
        Knockback.Blown(map, target, src, map.Data!.Skills.Get(SR_CRESCENTELBOW_AUTOSPELL)?.GetBlewCount(sce.Val1) ?? 0, (int)src.Dir, BlownFlag.None);
        UnitSkill.Damage(map, target, src, tick, Combat.StatusOf(src).Amotion, 0, rdamage, 1, SR_CRESCENTELBOW_AUTOSPELL, sce.Val1, DamageType.Single);
        Combat.ClifDamage(map, src, target, tick, Combat.StatusOf(src).Amotion + 1000, 0, rdamage / 10, 1, DamageType.Normal, 0, false);
        Combat.BattleDamage(map, target, src, rdamage, 1, DamageLevel.Def, tick); // battle_fix_damage
        Combat.StatusDamage(map, src, target, rdamage / 10, 0);
        StatusChange.End(map, target, SuraSc.CrescentElbow);
    }
}
