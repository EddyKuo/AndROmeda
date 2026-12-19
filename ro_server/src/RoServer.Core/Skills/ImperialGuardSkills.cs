// Imperial Guard (IG_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/swordman/skill_factory_swordman.cpp:144-171 (which class each IG_ skill uses);
//   swordman/crossrain.cpp, grandjudgement.cpp, guardianshield.cpp, imperialcross.cpp, imperialpressure.cpp,
//   judgementcross.cpp, overslash.cpp, radiantspear.cpp, shieldshooting.cpp, ultimatesacrifice.cpp (ratios and casts);
//   src/map/skills/skill_impl.cpp:87-175 (SkillImplRecursiveDamageSplash, via SplashSkillImpl);
//   src/map/pc.cpp:7406-7426 pc_checkskill_imperial_guard;
//   src/map/status.cpp:4506-4507 (IG_SPEAR_SWORD_M HIT), 4570-4571 (IG_SHIELD_MASTERY RES, in StatusCalcPort.TraitPassives),
//   4898-4902 (SC_HOLY_S bonuses), 7418-7419 (SC_GUARD_STANCE WATK), 7842-7845 (stance DEF), 8563-8564 and 8600-8601
//   (SC_ATTACK_STANCE P.ATK / S.MATK), 12820-12840 (status_change_start values);
//   src/map/battle.cpp:1415-1426 (SC_GUARDIAN_S barrier), 7462-7463 and skill.cpp:3209-3210 (SC_REBOUND_S on Devotion,
//   in Devotion.Redirect); skill.cpp:6807 (UNT_CROSS_RAIN hits from the unit);
//   db/re/status.yml (Guard_Stance / Attack_Stance end each other).
// SC_ULTIMATE_S's revive on death (status.cpp:1740-1750) is in Battle/DeathRevive.cs, with SC_KAIZEL.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>Imperial Guard status change ids (enum sc_type at commit 1c33058).</summary>
public static class ImperialGuardSc
{
    public const int GuardStance = 820, AttackStance = 821, GuardianS = 822, ReboundS = 823, HolyS = 824, UltimateS = 825,
        SpearScar = 826, ShieldPower = 827;
}

public static class ImperialGuardSkills
{
    public const int IG_GUARD_STANCE = 5255, IG_GUARDIAN_SHIELD = 5256, IG_REBOUND_SHIELD = 5257, IG_SHIELD_MASTERY = 5258,
        IG_SPEAR_SWORD_M = 5259, IG_ATTACK_STANCE = 5260, IG_ULTIMATE_SACRIFICE = 5261, IG_HOLY_SHIELD = 5262,
        IG_GRAND_JUDGEMENT = 5263, IG_JUDGEMENT_CROSS = 5264, IG_SHIELD_SHOOTING = 5265, IG_OVERSLASH = 5266, IG_CROSS_RAIN = 5267,
        IG_RADIANT_SPEAR = 6503, IG_IMPERIAL_CROSS = 6504, IG_IMPERIAL_PRESSURE = 6505;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(IG_GUARD_STANCE, true));
        add(new StatusSkillImpl(IG_ATTACK_STANCE, true));
        add(new StatusSkillImpl(IG_HOLY_SHIELD));
        add(new StatusSkillImpl(IG_REBOUND_SHIELD));
        add(new PartyBuff(IG_GUARDIAN_SHIELD, false));
        add(new PartyBuff(IG_ULTIMATE_SACRIFICE, true));
        add(new GrandJudgement());
        add(new JudgementCross());
        add(new ShieldShooting());
        add(new OverSlash());
        add(new CrossRain());
        add(new RadiantSpear());
        add(new ImperialCross());
        add(new ImperialPressure());
    }

    /// <summary>pc_checkskill_imperial_guard: flag&amp;1 Shield Mastery with a shield, flag&amp;2 Spear and Sword Mastery
    /// with a one-handed sword or a spear.</summary>
    public static int CheckImperialGuard(Player? sd, int flag)
    {
        if (sd is null) return 0;
        var count = 0;
        if ((flag & 1) != 0 && sd.Status.HasShield) count += SkillTree.Check(sd, IG_SHIELD_MASTERY);
        if ((flag & 2) != 0 && sd.Status.Weapon is W1hSword or W1hSpear or W2hSpear) count += SkillTree.Check(sd, IG_SPEAR_SWORD_M);
        return count;
    }

    private static int Lv(BattleUnit src, int skillId) => src.Player is { } sd ? SkillTree.Check(sd, skillId) : 0;
    private static void LvlDmod(BattleUnit src, ref int ratio) => RangerSkills.LvlDmod(src, ref ratio, 100);

    /// <summary>The Grand Judgement / Judgement Cross / Overslash tail: + (both masteries)% of the ratio.</summary>
    private static void MasteryBonus(BattleUnit src, ref int ratio)
    {
        if (CheckImperialGuard(src.Player, 3) is var i and > 0) ratio += ratio * i / 100;
    }

    /// <summary>status_change_start values (status.cpp:12820-12840).</summary>
    public static void StartValues(Unit bl, int type, int val1, ref int val2, ref int val3, ref long tick)
    {
        switch (type)
        {
            case ImperialGuardSc.GuardStance:
                val2 = 50 + 50 * val1; // DEF increase
                val3 = 50 * val1; // ATK decrease
                tick = StatusChange.Infinite;
                break;
            case ImperialGuardSc.GuardianS:
                var st = Combat.Side(bl).Status;
                val2 = st.MaxHp * 30 / 100 * (25 * val1) / 100 + 15 * st.Sta; // barrier HP
                break;
            case ImperialGuardSc.ReboundS:
                val2 = Math.Min(10 * val1, 99); // less damage taken through Devotion
                break;
            case ImperialGuardSc.AttackStance:
                val2 = 40 * val1; // DEF decrease
                val3 = 3 * val1; // P.ATK / S.MATK increase
                tick = StatusChange.Infinite;
                break;
            case ImperialGuardSc.HolyS:
                val2 = 5 + 2 * val1; // damage reduction / holy damage increase
                break;
        }
    }

    /// <summary>db/re/status.yml EndOnStart: Guard Stance and Attack Stance end each other.</summary>
    public static int EndOnStart(int type) => type switch
    {
        ImperialGuardSc.GuardStance => ImperialGuardSc.AttackStance,
        ImperialGuardSc.AttackStance => ImperialGuardSc.GuardStance,
        _ => -1,
    };

    /// <summary>status_calc_watk: SC_GUARD_STANCE (status.cpp:7418-7419).</summary>
    public static int Watk(StatusChanges sc) => sc.Get(ImperialGuardSc.GuardStance) is { } g ? -g.Val3 : 0;

    /// <summary>status_calc_def (7842-7845) and status_calc_patk / smatk (8563-8564, 8600-8601).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Get(ImperialGuardSc.GuardStance) is { } g) s.Def += g.Val2;
        if (sc.Get(ImperialGuardSc.AttackStance) is { } a)
        {
            s.Def -= a.Val2;
            s.Patk += a.Val3;
            s.Smatk += a.Val3;
        }
    }

    /// <summary>status_calc_pc: SC_HOLY_S (status.cpp:4898-4902).</summary>
    public static void PcBonus(StatusChanges sc, BonusState b)
    {
        if (sc.Get(ImperialGuardSc.HolyS) is not { } h) return;
        b.SubEle[EleDark] += h.Val2;
        b.SubEle[EleUndead] += h.Val2;
        b.MagicAtkEle[EleHoly] += h.Val2;
    }

    /// <summary>status_calc_pc: IG_SPEAR_SWORD_M HIT (status.cpp:4506-4507).</summary>
    public static void CalcPlayer(Player p, StatusData s)
    {
        if (CheckImperialGuard(p, 2) is var i and > 0) s.Hit += i * 3;
    }

    /// <summary>battle_status_block_damage, SC_GUARDIAN_S (battle.cpp:1415-1426): the barrier takes the damage; a weapon
    /// hit only lets through what the barrier could not hold.</summary>
    public static void GuardianShield(MapInstance map, Unit target, int flag, ref long damage)
    {
        if (target.Sc.Get(ImperialGuardSc.GuardianS) is not { } sce || damage <= 0) return;
        Units.Disguise.SpecialEffect(map, target, (int)EfGuard3);
        sce.Val2 -= (int)Math.Clamp(damage, int.MinValue, int.MaxValue);
        if ((flag & BfWeapon) != 0) damage = sce.Val2 >= 0 ? 0 : -sce.Val2;
        if (sce.Val2 <= 0) StatusChange.End(map, target, ImperialGuardSc.GuardianS);
    }

    private const int EfGuard3 = 675; // clif_specialeffect EF_GUARD3 ("not official but we gotta show some way")

    /// <summary>battle_damage / skill_attack on Devotion: SC_REBOUND_S on the Crusader cuts the damage (battle.cpp:7462-7463).</summary>
    public static long ReboundShield(Unit devoter, long damage) =>
        devoter.Sc.Get(ImperialGuardSc.ReboundS) is { } r ? damage - damage * r.Val2 / 100 : damage;

    /// <summary>modifyElement: Imperial Pressure is holy under SC_GUARD_STANCE (imperialpressure.cpp).</summary>
    public static int Element(BattleUnit src, int skillId, int ele) =>
        skillId == IG_IMPERIAL_PRESSURE && src.Unit?.Sc.Has(ImperialGuardSc.GuardStance) == true ? EleHoly : ele;

    /// <summary>skill_unit_onplace_timer, UNT_CROSS_RAIN (skill.cpp:6807): a plain skill_attack from the unit.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId != IG_CROSS_RAIN) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    /// <summary>guardianshield.cpp / ultimatesacrifice.cpp: alone (or flag&amp;1) the status on the target; in a party the
    /// status on every member in the splash area. Ultimate Sacrifice drops the caster to 1 HP first.</summary>
    public sealed class PartyBuff(int skillId, bool sacrifice) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sd = src as Player;
            var sk = map.Data!.Skills.Get(SkillId)!;
            if (sd is null || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                UnitSkill.NoDamage(map, target, target, SkillId, lv,
                    StatusChange.ScStart1(map, src, target, sk.Sc, 100, lv, UnitSkill.Time(map, SkillId, lv)));
                return;
            }
            if (sacrifice && Combat.Hp(src) is var hp and > 1) Combat.StatusDamage(map, null, src, hp - 1, 0); // status_set_hp(src, 1, 0)
            PriestSkills.ForEachPartyMember(map, sd, sk.GetSplash(lv),
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }

    /// <summary>A SplashSkillImpl whose splashSearch shows clif_skill_nodamage first and may start a status on the caster.</summary>
    public abstract class Splash(int skillId, bool selfStatus = false) : SplashSkillImpl(skillId)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (selfStatus)
                StatusChange.ScStart1(map, src, src, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>IG_GRAND_JUDGEMENT (grandjudgement.cpp): SC_SPEAR_SCAR on the caster, then the splash.</summary>
    public sealed class GrandJudgement() : Splash(IG_GRAND_JUDGEMENT, selfStatus: true)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 250 + 1500 * lv + 10 * src.Status.Pow;
            if (target.Race is RcPlant or RcInsect) ratio += 100 + 150 * lv;
            LvlDmod(src, ref ratio);
            MasteryBonus(src, ref ratio);
        }
    }

    /// <summary>IG_JUDGEMENT_CROSS (judgementcross.cpp): a single magic hit.</summary>
    public sealed class JudgementCross() : SkillImpl(IG_JUDGEMENT_CROSS)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1950 * lv + 10 * src.Status.Spl;
            if (target.Race is RcPlant or RcInsect) ratio += 150 * lv;
            LvlDmod(src, ref ratio);
            MasteryBonus(src, ref ratio);
        }
    }

    /// <summary>IG_SHIELD_SHOOTING (shieldshooting.cpp): SC_SHIELD_POWER on the caster, then the splash.</summary>
    public sealed class ShieldShooting() : Splash(IG_SHIELD_SHOOTING, selfStatus: true)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1000 + 3500 * lv + 10 * src.Status.Pow;
            ratio += lv * 150 * Lv(src, IG_SHIELD_MASTERY);
            if (src.Player is { } sd && sd.EquippedAt(Data.EquipPos.HandL) is { } it
                && sd.Map?.Data?.Items.Get(it.NameId) is { Type: Data.ItemType.Armor } d)
            {
                ratio += d.Weight * 7 / 6 / 10;
                ratio += it.Refine * 100;
            }
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>IG_OVERSLASH (overslash.cpp): the enemies around the target are counted; 2+ make it 5 hits, 4+ 7 hits.</summary>
    public sealed class OverSlash() : Splash(IG_OVERSLASH)
    {
        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            base.BeforeSplashSearch(map, src, target, lv, tick);
            SkillAttack.AreaTemp[0] = SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src,
                SkillFlag.BctEnemy, null);
        }

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (d.MiscFlag >= 4) d.Div = 7;
            else if (d.MiscFlag >= 2) d.Div = 5;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 260 * lv;
            ratio += Lv(src, IG_SPEAR_SWORD_M) * 60 * lv;
            ratio += 7 * src.Status.Pow;
            LvlDmod(src, ref ratio);
            MasteryBonus(src, ref ratio);
        }
    }

    /// <summary>IG_CROSS_RAIN (crossrain.cpp): a ground unit that hits whoever stands in it.</summary>
    public sealed class CrossRain() : SkillImpl(IG_CROSS_RAIN)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, 0); // flag |= 1 only keeps the ammo; skill_unitsetting gets 0 (crossrain.cpp:15-17)

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var m = Lv(src, IG_SPEAR_SWORD_M);
            ratio += src.Unit?.Sc.Has(ImperialGuardSc.HolyS) == true ? -100 + (650 + 15 * m) * lv : -100 + (450 + 10 * m) * lv;
            ratio += 7 * src.Status.Spl;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>IG_RADIANT_SPEAR (radiantspear.cpp).</summary>
    public sealed class RadiantSpear() : Splash(IG_RADIANT_SPEAR)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 3500 + 1150 * lv;
            ratio += Lv(src, IG_SPEAR_SWORD_M) * 50;
            ratio += 5 * src.Status.Pow;
            if (src.Unit?.Sc.Has(ImperialGuardSc.SpearScar) == true) ratio += 250 * lv;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>IG_IMPERIAL_CROSS (imperialcross.cpp): a single weapon hit.</summary>
    public sealed class ImperialCross() : WeaponSkillImpl(IG_IMPERIAL_CROSS)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1650 + 1350 * lv;
            ratio += Lv(src, IG_SPEAR_SWORD_M) * 25;
            ratio += 5 * src.Status.Pow;
            if (src.Unit?.Sc.Has(ImperialGuardSc.SpearScar) == true) ratio += 100 + 300 * lv;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>IG_IMPERIAL_PRESSURE (imperialpressure.cpp): a magic splash, holy under SC_GUARD_STANCE.</summary>
    public sealed class ImperialPressure() : Splash(IG_IMPERIAL_PRESSURE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 3750 + 2650 * lv;
            ratio += 7 * src.Status.Spl;
            ratio += 50 * Lv(src, IG_SPEAR_SWORD_M);
            LvlDmod(src, ref ratio);
        }
    }
}
