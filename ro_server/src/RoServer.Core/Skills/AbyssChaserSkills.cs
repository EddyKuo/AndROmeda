// Abyss Chaser skills. Ported from rathena src/map/skills/thief/abyssdagger.cpp, abyssflame.cpp (ABC_ABYSS_FLAME and
// _ATK), abysssquare.cpp, chainreactionshot.cpp (and _ATK), chasingbreak.cpp, chasingshot.cpp, deftstab.cpp,
// frenzyshot.cpp, fromtheabyss.cpp (and _ATK), hitandsliding.cpp, omegaabyssstrike.cpp, stripshadow.cpp, unluckyrush.cpp
// and skill_factory_thief.cpp:102-135 (ABC_ABYSS_SLAYER is a StatusSkillImpl) (commit 1c33058), GPL-3.0, with:
//   status.cpp: the passives 4763-4790 (ABC_DAGGER_AND_BOW_M + ATK by size with a dagger or bow, ABC_MAGIC_SWORD_M + MATK
//   by size with a dagger or one-handed sword); start values 12871-12888 (SC_SHADOW_STRIP -25 % RES / MRES on monsters,
//   SC_ABYSSFORCEWEAPON makes 5 abyss spheres and refills one every Duration2, SC_ABYSS_SLAYER P.ATK / S.MATK / HIT);
//   SC_SHADOW_STRIP taking off a player's shadow gear 10434-10452; the end 14022-14025 and the timer 15155-15163 of
//   SC_ABYSSFORCEWEAPON; HIT 7597-7598, P.ATK 8557-8558, S.MATK 8594-8595, RES 8637-8638, MRES 8661-8662.
//   pc.cpp: pc_addabyssball / pc_delabyssball 1057-1072 (clif_abyssball: ZC_SPIRITS with the sphere count, clif.cpp:1509-1521),
//   pc_dead 9909-9910, pc_isequip 1955 (no shadow gear under SC_SHADOW_STRIP).
//   skill.cpp: skill_strip_equip 2126-2185 (ABC_STRIP_SHADOW: 50 * (lv + 3) + 2 * DEX difference out of 1000, shadow gear,
//   SC_PROTECTSHADOWEQUIP blocks), skill_unit_onplace_timer 7560-7569 (UNT_ABYSS_SQUARE hits twice while the caster
//   stands in it). battle.cpp: 2705-2706 (Unlucky Rush, Chasing Break are melee), battle_weapon_attack 7615-7638 (with
//   SC_ABYSSFORCEWEAPON a normal attack may spend a sphere on ABC_FROM_THE_ABYSS_ATK (25 %) and may drop an Abyss Square
//   under the target (20 %)).
// skill_dummy2skill_id is in SkillDummy.cs and the DMG_SPLASH packet of ABC_FROM_THE_ABYSS_ATK (skill.cpp:3116-3118) in
// SkillAttack.Attack. Left out: showing the abyss spheres to players who come into view later (clif.cpp:1715, 5007, 9874), the ammo of the ground skills being
// spent when the group goes (flag |= 1).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>The Abyss Chaser sc_type values (status.hpp).</summary>
public static class AbyssChaserSc
{
    public const int ProtectShadowEquip = 854, ShadowStrip = 861, AbyssDagger = 862, AbyssForceWeapon = 863, AbyssSlayer = 864,
        Chasing = 1039, HandicapstateMisfortune = 781;
}

public static class AbyssChaserSkills
{
    public const int ABC_DAGGER_AND_BOW_M = 5311, ABC_MAGIC_SWORD_M = 5312, ABC_STRIP_SHADOW = 5313, ABC_ABYSS_DAGGER = 5314,
        ABC_UNLUCKY_RUSH = 5315, ABC_CHAIN_REACTION_SHOT = 5316, ABC_FROM_THE_ABYSS = 5317, ABC_ABYSS_SLAYER = 5318,
        ABC_ABYSS_STRIKE = 5319, ABC_DEFT_STAB = 5320, ABC_ABYSS_SQUARE = 5321, ABC_FRENZY_SHOT = 5322,
        ABC_CHAIN_REACTION_SHOT_ATK = 5382, ABC_FROM_THE_ABYSS_ATK = 5383, ABC_HIT_AND_SLIDING = 6512, ABC_CHASING_BREAK = 6513,
        ABC_CHASING_SHOT = 6514, ABC_ABYSS_FLAME = 6515, ABC_ABYSS_FLAME_ATK = 6522;
    public const int MaxAbyssBall = 5; // pc.hpp:48

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(ABC_ABYSS_SLAYER));
        add(new AbyssDagger());
        add(new AbyssFlame());
        add(new AbyssFlameAttack());
        add(new AbyssSquare());
        add(new AbyssStrike());
        add(new ChainReactionShot());
        add(new ChainReactionShotAttack());
        add(new Chasing(ABC_CHASING_BREAK, 7, (s, lv) => 1550 + 450 * lv + 5 * s.Status.Pow, lv => 200 + 50 * lv));
        add(new Chasing(ABC_CHASING_SHOT, 3, (s, lv) => 1750 + 850 * lv + 5 * s.Status.Con, lv => 250 * lv));
        add(new DeftStab());
        add(new FrenzyShot());
        add(new FromTheAbyss());
        add(new FromTheAbyssAttack());
        add(new HitAndSliding());
        add(new StripShadow());
        add(new UnluckyRush());
    }

    private static int MagicSword(BattleUnit u) => u.Unit is Player sd ? SkillTree.Check(sd, ABC_MAGIC_SWORD_M) : 0;
    private static bool HasChasing(BattleUnit u) => u.Unit?.Sc.Has(AbyssChaserSc.Chasing) == true;

    /// <summary>A skill whose castend shows its animation first (clif_skill_nodamage in splashSearch / castendDamageId).</summary>
    public class Splash(int skillId, Func<BattleUnit, BattleUnit, int, int> ratio) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            r += -100 + ratio(src, target, lv);
            RangerSkills.LvlDmod(src, ref r, 100);
        }
    }

    /// <summary>ABC_ABYSS_DAGGER: a splash; its castendNoDamageId puts SC_ABYSS_DAGGER on the target first.</summary>
    public sealed class AbyssDagger() : Splash(ABC_ABYSS_DAGGER, (s, _, lv) => 350 + 1400 * lv + 5 * s.Status.Pow)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            StatusChange.ScStart1(map, src, target, AbyssChaserSc.AbyssDagger, 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>ABC_ABYSS_FLAME: a magic hit on everyone around the caster, then ABC_ABYSS_FLAME_ATK on the target.</summary>
    public sealed class AbyssFlame() : SkillImpl(ABC_ABYSS_FLAME)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
                return;
            }
            var f = (flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1) & ~SkillFlag.BctSelf;
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f), skillUnits: true);
            UnitSkill.CastEndDamageId(map, src, target, ABC_ABYSS_FLAME_ATK, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 820 * lv + 10 * src.Status.Spl + 30 * lv * MagicSword(src);
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    public sealed class AbyssFlameAttack() : Splash(ABC_ABYSS_FLAME_ATK, (s, _, lv) => 500 * lv + 10 * s.Status.Spl + 15 * lv * MagicSword(s))
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>ABC_ABYSS_SQUARE: a ground unit (UNT_ABYSS_SQUARE, UnitOnPlace); two hits (miscflag 2) while the caster is in it.</summary>
    public sealed class AbyssSquare() : MageSkills.GroundUnit(ABC_ABYSS_SQUARE)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (d.MiscFlag == 2) d.Div = 2;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 900 * lv + 50 * MagicSword(src) * lv + 5 * src.Status.Spl;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>ABC_ABYSS_STRIKE: a UNT_DUMMYSKILL ground unit (the generic case hits); more on demons and angels.</summary>
    public sealed class AbyssStrike() : MageSkills.GroundUnit(ABC_ABYSS_STRIKE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 2650 * lv + 10 * src.Status.Spl;
            if (target.Status.Race is RcDemon or RcAngel) ratio += 200 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>ABC_CHAIN_REACTION_SHOT: a splash, and ABC_CHAIN_REACTION_SHOT_ATK around the target 200 ms + amotion later.</summary>
    public sealed class ChainReactionShot() : Splash(ABC_CHAIN_REACTION_SHOT, (s, _, lv) => 850 * lv + 15 * s.Status.Con)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            var later = tick + 200 + Combat.StatusOf(src).Amotion;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(ABC_CHAIN_REACTION_SHOT_ATK)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, ABC_CHAIN_REACTION_SHOT_ATK, lv, later, f), skillUnits: true);
        }
    }

    public sealed class ChainReactionShotAttack() : WeaponSkillImpl(ABC_CHAIN_REACTION_SHOT_ATK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += lv == 4 ? -100 + 11500 : -100 + 950 + 2650 * lv;
            ratio += 15 * src.Status.Con;
            if (HasChasing(src)) ratio += 1100 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>ABC_CHASING_BREAK / ABC_CHASING_SHOT: the caster steps next to the target, then a splash; SC_CHASING adds
    /// to the ratio and sets the hit count.</summary>
    public sealed class Chasing(int skillId, int chasingDiv, Func<BattleUnit, int, int> ratio, Func<int, int> chasingAdd) : SplashSkillImpl(skillId)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (HasChasing(src)) d.Div = chasingDiv;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int r, int mflag)
        {
            r += -100 + ratio(src, lv);
            if (HasChasing(src)) r += chasingAdd(lv);
            RangerSkills.LvlDmod(src, ref r, 100);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            var dir = (int)Dir.NorthEast;
            if (target.X != src.X || target.Y != src.Y) dir = SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
            if (Knockback.CheckUnitMovePos(map, 0, src, target.X + PathSearchPort.DirX[dir], target.Y + PathSearchPort.DirY[dir], true, true))
                Knockback.Blown(map, src);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    public sealed class DeftStab() : Splash(ABC_DEFT_STAB, (s, _, lv) => 700 + 550 * lv + 7 * s.Status.Pow)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>ABC_FRENZY_SHOT: 5 % a level to hit three times.</summary>
    public sealed class FrenzyShot() : WeaponSkillImpl(ABC_FRENZY_SHOT)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit?.Map is { } map && map.Random.Next(100) < 5 * lv) d.Div = 3;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 350 + 825 * lv + 15 * src.Status.Con;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>ABC_FROM_THE_ABYSS: SC_ABYSSFORCEWEAPON (val2 the caster).</summary>
    public sealed class FromTheAbyss() : SkillImpl(ABC_FROM_THE_ABYSS)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, AbyssChaserSc.AbyssForceWeapon, 100, lv, src.Id, UnitSkill.Time(map, SkillId, lv)));
    }

    public sealed class FromTheAbyssAttack() : Splash(ABC_FROM_THE_ABYSS_ATK, (s, _, lv) => 150 + 650 * lv + 5 * s.Status.Spl);

    /// <summary>ABC_HIT_AND_SLIDING: the caster slides back (level + distance) cells, then hits; SC_CHASING on a hit.</summary>
    public sealed class HitAndSliding() : WeaponSkillImpl(ABC_HIT_AND_SLIDING)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit is Player { Status.Weapon: WBow }) d.Flag |= BfLong;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var back = lv + Combat.Distance(src, target);
            var dir = (int)Dir.NorthEast;
            if (target.X != src.X || target.Y != src.Y) dir = SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
            if (Knockback.CheckUnitMovePos(map, 0, src, target.X + PathSearchPort.DirX[dir] * back, target.Y + PathSearchPort.DirY[dir] * back, true, true))
            {
                Knockback.Blown(map, src);
                src.Dir = (Dir)SkillUnits.CalcDir(src.X, src.Y, target.X, target.Y); // face the target
                base.CastEndDamageId(map, src, target, lv, tick, flag);
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 3500 * lv + 5 * src.Status.Pow;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, src, AbyssChaserSc.Chasing, 100, lv, UnitSkill.Time(map, SkillId, lv));
    }

    public sealed class StripShadow() : SkillImpl(ABC_STRIP_SHADOW)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var ok = Strip(map, src, target, lv);
            UnitSkill.NoDamage(map, src, target, SkillId, lv, ok);
            if (src is Player sd && !ok) UnitSkill.Fail(sd, SkillId);
        }
    }

    /// <summary>skill_strip_equip for ABC_STRIP_SHADOW (skill.cpp:2126-2185).</summary>
    public static bool Strip(MapInstance map, Unit src, Unit target, int lv)
    {
        var sstatus = Combat.StatusOf(src);
        var tstatus = Combat.StatusOf(target);
        var rate = 50 * (lv + 3) + 2 * (sstatus.Dex - tstatus.Dex);
        if (map.Random.Next(1000) >= rate) return false;
        long time = UnitSkill.Time(map, ABC_STRIP_SHADOW, lv);
        if (target is not Player) time += 15000;
        time += Math.Max(1, lv + 500 * (sstatus.Dex - tstatus.Dex));
        if (target.Sc.Has(AbyssChaserSc.ProtectShadowEquip)) return false;
        return StatusChange.ScStart1(map, src, target, AbyssChaserSc.ShadowStrip, 100, lv, time);
    }

    /// <summary>ABC_UNLUCKY_RUSH: jump next to the target, hit, then a chance of SC_HANDICAPSTATE_MISFORTUNE.</summary>
    public sealed class UnluckyRush() : WeaponSkillImpl(ABC_UNLUCKY_RUSH)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (Knockback.CheckUnitMovePos(map, 5, src, target.X, target.Y, false, true))
                Knockback.Blown(map, src, src, 1, (SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y) + 4) % 8, BlownFlag.None);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 300 * lv + 5 * src.Status.Pow;
            if (HasChasing(src)) ratio += 2500 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, AbyssChaserSc.HandicapstateMisfortune, 30 + 10 * lv, lv, UnitSkill.Time(map, SkillId, lv));
    }

    // ---- abyss spheres ----

    /// <summary>pc_addabyssball (pc.cpp:1057-1061).</summary>
    public static void AddAbyssBall(MapInstance map, Player sd, int count = 1)
    {
        sd.SkillState.AbyssBall = Math.Clamp(sd.SkillState.AbyssBall + count, 0, MaxAbyssBall);
        SendAbyssBall(map, sd);
    }

    /// <summary>pc_delabyssball (pc.cpp:1068-1072).</summary>
    public static void DelAbyssBall(MapInstance map, Player sd, int count = 1)
    {
        sd.SkillState.AbyssBall = Math.Clamp(sd.SkillState.AbyssBall - count, 0, MaxAbyssBall);
        SendAbyssBall(map, sd);
    }

    /// <summary>clif_abyssball (clif.cpp:1509-1521): ZC_SPIRITS with the sphere count, to the area.</summary>
    private static void SendAbyssBall(MapInstance map, Player sd) =>
        map.SendArea(sd.X, sd.Y, new Protocol.ZcSpirits { Aid = (uint)sd.Id, Num = (short)sd.SkillState.AbyssBall });

    /// <summary>pc_dead (pc.cpp:9909-9910).</summary>
    public static void OnDead(MapInstance map, Player sd)
    {
        if (sd.SkillState.AbyssBall != 0) DelAbyssBall(map, sd, sd.SkillState.AbyssBall);
    }

    // ---- hooks (ThirdJobHooks2.cs) ----

    /// <summary>status_change_start's SC_SHADOW_STRIP check (status.cpp:10434-10452): a player loses every shadow gear piece,
    /// or the status fails. Null = go on.</summary>
    public static bool? Check(MapInstance map, Unit bl, int type, long tick, ScStart flag)
    {
        if (type != AbyssChaserSc.ShadowStrip) return null;
        if (bl is Player sd && (flag & ScStart.Loaded) == 0)
        {
            if ((sd.Status.Bonus.UnstripableEquip & ShadowGear) != 0) return false;
            var any = false;
            foreach (var pos in new[] { EquipPos.ShadowArmor, EquipPos.ShadowWeapon, EquipPos.ShadowShield, EquipPos.ShadowShoes,
                         EquipPos.ShadowAccR, EquipPos.ShadowAccL })
                if (sd.EquippedAt(pos) is { } it)
                {
                    Items.InventoryOps.Unequip(sd, map.Data!, it);
                    any = true;
                }
            if (!any) return false;
        }
        if (tick == 1) return true;
        return null;
    }

    private const int ShadowGear = (int)(EquipPos.ShadowArmor | EquipPos.ShadowWeapon | EquipPos.ShadowShield | EquipPos.ShadowShoes
        | EquipPos.ShadowAccR | EquipPos.ShadowAccL);

    /// <summary>pc_isequip (pc.cpp:1955): no shadow gear while SC_SHADOW_STRIP runs.</summary>
    public static bool CanWear(Player sd, ItemData d) => (((int)d.Locations & ShadowGear) == 0) || !sd.Sc.Has(AbyssChaserSc.ShadowStrip);

    /// <summary>status_change_start values (status.cpp:12871-12888).</summary>
    public static void StartValues(MapInstance map, Unit bl, int type, int val1, ref int val2, ref int val3, ref int val4, long tick, ref int tickTime)
    {
        switch (type)
        {
            case AbyssChaserSc.ShadowStrip:
                if (bl is not Player) val2 = 25;
                break;
            case AbyssChaserSc.AbyssForceWeapon:
                if (bl is Player sd) AddAbyssBall(map, sd, MaxAbyssBall);
                tickTime = Math.Max(500, UnitSkill.Time2(map, ABC_FROM_THE_ABYSS, val1)); // the regen interval
                val4 = (int)Math.Min(tick - tickTime, int.MaxValue); // the time left
                break;
            case AbyssChaserSc.AbyssSlayer:
                val2 = 10 + 2 * val1; // P.ATK / S.MATK
                val3 = 100 + 20 * val1; // HIT
                break;
        }
    }

    /// <summary>status_change_timer (status.cpp:15155-15163): a sphere back every interval.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != AbyssChaserSc.AbyssForceWeapon) return null;
        var interval = 0;
        if (e.Val4 >= 0)
        {
            if (bl is Player sd && sd.SkillState.AbyssBall < MaxAbyssBall) AddAbyssBall(map, sd);
            interval = Math.Max(500, UnitSkill.Time2(map, ABC_FROM_THE_ABYSS, e.Val1));
        }
        if (interval > 0 && e.Val4 >= 100)
        {
            var next = Math.Min(e.Val4, interval);
            e.Val4 -= interval;
            return next;
        }
        return 0;
    }

    /// <summary>status_change_end (status.cpp:14022-14025).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type == AbyssChaserSc.AbyssForceWeapon && bl is Player sd) DelAbyssBall(map, sd, sd.SkillState.AbyssBall);
    }

    /// <summary>status_calc_hit 7597-7598, patk 8557-8558, smatk 8594-8595, res 8637-8638, mres 8661-8662.</summary>
    public static void Derived(StatusChanges sc, StatusData s, bool isPc)
    {
        if (sc.Get(AbyssChaserSc.AbyssSlayer) is { } a)
        {
            s.Hit += a.Val3;
            s.Patk = Math.Clamp(s.Patk + a.Val2, 0, short.MaxValue);
            s.Smatk = Math.Clamp(s.Smatk + a.Val2, 0, short.MaxValue);
        }
        if (!isPc && sc.Get(AbyssChaserSc.ShadowStrip) is { } st)
        {
            s.Res -= s.Res * st.Val2 / 100;
            s.Mres -= s.Mres * st.Val2 / 100;
        }
    }

    /// <summary>status_calc_pc: the ABC_ masteries (status.cpp:4763-4790); left_cardfix_to_right is on, so only the right hand.</summary>
    public static void CalcPlayer(Player p, StatusData s)
    {
        var w = s.Weapon;
        if (SkillTree.Check(p, ABC_DAGGER_AND_BOW_M) is var dbm and > 0 && w is WDagger or WBow or WDoubleDd or WDoubleDs or WDoubleDa)
        {
            dbm = Math.Min(dbm, 10);
            s.Bonus.RightWeapon.AddSize[0] += dbm; // 1..10
            s.Bonus.RightWeapon.AddSize[1] += dbm + (dbm + 1) / 2; // 2, 3, 5, 6, 8 ..
            s.Bonus.RightWeapon.AddSize[2] += 2 * dbm;
        }
        if (SkillTree.Check(p, ABC_MAGIC_SWORD_M) is var msm and > 0 && w is WDagger or W1hSword or WDoubleDd or WDoubleSs or WDoubleDs or WDoubleDa or WDoubleSa)
        {
            msm = Math.Min(msm, 10);
            var add = msm + (msm + 1) / 2;
            for (var size = 0; size < 3; size++) s.Bonus.MagicAddSize[size] += add;
        }
    }

    /// <summary>battle.cpp:2705-2706: melee although cast from range.</summary>
    public static bool ShortRangeSkill(int skillId) => skillId is ABC_UNLUCKY_RUSH or ABC_CHASING_BREAK;

    /// <summary>skill_unit_onplace_timer (skill.cpp:7560-7569): UNT_ABYSS_SQUARE. True when handled.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId != ABC_ABYSS_SQUARE) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        var flag = Combat.Distance(ss.X - u.X, ss.Y - u.Y) <= u.Range ? 2 : 0; // the caster stands in it: two hits
        SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick, flag, u.Id);
        return true;
    }

    /// <summary>battle_weapon_attack (battle.cpp:7615-7638): SC_ABYSSFORCEWEAPON autocasts after a normal attack.</summary>
    public static void AfterWeaponHit(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src is not Player sd || sd.Sc.Get(AbyssChaserSc.AbyssForceWeapon) is not { } sce) return;
        if (sd.SkillState.AbyssBall > 0 && map.Random.Next(100) < 25)
        {
            DelAbyssBall(map, sd);
            UnitSkill.CastEndDamageId(map, src, target, ABC_FROM_THE_ABYSS_ATK, sce.Val1, tick, 0);
            ThirdJobExtras.AutocastAfter(map, src, ABC_FROM_THE_ABYSS_ATK, sce.Val1, tick);
        }
        if (map.Random.Next(100) < 20 && !target.IsDead && SkillTree.Check(sd, ABC_ABYSS_SQUARE) is var lv and > 0)
        {
            UnitSkill.CastEndPos2(map, src, target.X, target.Y, ABC_ABYSS_SQUARE, lv, tick, 0);
            ThirdJobExtras.AutocastAfter(map, src, ABC_ABYSS_SQUARE, lv, tick);
        }
    }
}
