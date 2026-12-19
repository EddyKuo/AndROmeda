// Lord Knight skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/swordman/skill_factory_swordman.cpp:230-245 (LK_AURABLADE, LK_BERSERK, LK_CONCENTRATION, LK_PARRYING
//   as StatusSkillImpl), relax.cpp (LK_TENSIONRELAX), spiralpierce.cpp, traumaticblow.cpp (LK_HEADCRUSH), vitalstrike.cpp
//   (LK_JOINTBEAT);
//   src/map/status.cpp: status_change_start values SC_TENSIONRELAX 11332-11341, SC_PARRYING 11343-11345, SC_JOINTBEAT
//   11351-11354, SC_BERSERK 11356-11366, SC_CONCENTRATION 11609-11618; the SC_JOINTBEAT stacking 10795-10799; the
//   SC_BERSERK heal after the calc 13247-13253; status_change_end SC_CONCENTRATION 13714-13716, SC_BERSERK 13718-13729;
//   status_change_timer SC_TENSIONRELAX 14360-14365, SC_BERSERK 14508-14514; status_damage 1640-1642 (Berserk ends at
//   100 HP); status_get_sc_def SC_JOINTBEAT 9780-9782; the calc effects: SC_CONCENTRATION hit 7555-7556, def
//   7800-7801, def2 7884-7885; SC_BERSERK flee 7679-7680, def 7753-7754, def2 7866-7867, mdef 7928-7929, mdef2 7990-7991,
//   speed 8159-8160, ASPD 8282-8283, Max HP 3206-3207; SC_JOINTBEAT def2 7893-7895, speed 8092-8093, ASPD 8307-8312;
//   SC_REGENERATION (the regen block after Berserk) 5442-5449;
//   src/map/battle.cpp: SC_PARRYING 1590-1594, battle_get_atkpercent SC_CONCENTRATION / SC_JOINTBEAT 4368-4373,
//   SC_BERSERK skill ratio 4429-4434, SC_AURABLADE 4917-4925 (RENEWAL), Spiral Pierce's base damage 3987-4020 (RENEWAL).
// The calc hooks for Paladin's statuses and Gospel's random statuses (SC_INCATKRATE ..) are here too, so each shared
// calc function gets one call (Skills/PaladinSkills.cs).
//
// Coverage (Lord Knight, job 4008):
//   LK_AURABLADE      done (SC_AURABLADE: +(3 + lv) * base level per hit, Battle/WeaponAttack.PostDefense)
//   LK_PARRYING       done (SC_PARRYING: 20 + 3 * lv % to block a weapon hit, shown as LK_PARRYING, attack delay)
//   LK_CONCENTRATION  done (SC_CONCENTRATION: ATK % +5 + 2 * lv, HIT +10 * lv, DEF / soft DEF -5 - 2 * lv %, endure lv 1)
//   LK_TENSIONRELAX   done (sits down; SC_TENSIONRELAX triples HP regen while HP is not full, ends on standing up)
//   LK_BERSERK        done (SC_BERSERK: full HP and 0 SP, +200% Max HP, ratio +200, no DEF / MDEF, half FLEE, ASPD 15,
//                     haste 25, infinite endure, 5% Max HP every 10 s, HP 100 at the end, no regen afterwards)
//   LK_SPIRALPIERCE   done (RENEWAL base damage from the weapon weight and size, ratio, Ankle Snare on the target)
//   ML_SPIRALPIERCE   done (mercenary_spiralpierce.cpp: the RENEWAL ratio, the shared base damage branch)
//   LK_HEADCRUSH      done (fails on bosses; 50% bleeding except demons and undead)
//   LK_JOINTBEAT      done (one random break, neck doubles the damage and bleeds; the breaks stack, SC_JOINTBEAT effects)
//   LK_FURY           no implementation in rathena 1c33058 (only the skill_db entry), none here either
// Berserk blocks heals without flag 1 (status_heal, status.cpp:1827-1832) in PlayerCommands.Heal / SkillHelpers.Heal.
// Left out: SC_BERSERK's equipment / item / chat states
// (only NoCast is enforced by the generic states), Spiral Pierce's neutral element and BF_MISC flag for monster casters
// handled only through the flag (modifyElement is not a SkillImpl hook here), mercenaries casting ML_SPIRALPIERCE (its
// impl is registered, but mercenary skills are not ported in Units/MercenaryPort.cs), the
// "Needs more info" pre-Renewal ASPD rates of monsters (aspd_rate is not ported for monsters).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

/// <summary>The Lord Knight sc_type values (status.hpp enum sc_type).</summary>
public static class LordKnightSc
{
    public const int AuraBlade = 108, Parrying = 109, Concentration = 110, TensionRelax = 111, Berserk = 112, JointBeat = 129,
        Regeneration = 153;
}

public static class LordKnightSkills
{
    public const int LK_AURABLADE = 355, LK_PARRYING = 356, LK_CONCENTRATION = 357, LK_TENSIONRELAX = 358, LK_BERSERK = 359,
        LK_FURY = 360, LK_SPIRALPIERCE = 397, LK_HEADCRUSH = 398, LK_JOINTBEAT = 399, ML_SPIRALPIERCE = 8218;

    /// <summary>e_joint_break (status.hpp:2952-2960).</summary>
    public const int BreakAnkle = 0x01, BreakWrist = 0x02, BreakKnee = 0x04, BreakShoulder = 0x08, BreakWaist = 0x10, BreakNeck = 0x20,
        BreakFlags = 0x3F;

    private const int BfWeaponMask = 0x000f;
    private const int WsCartTermination = 485, RgnHp = 1, RgnSp = 2;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(LK_AURABLADE));
        add(new StatusSkillImpl(LK_PARRYING));
        add(new StatusSkillImpl(LK_CONCENTRATION));
        add(new Relax());
        add(new StatusSkillImpl(LK_BERSERK));
        add(new SpiralPierce());
        add(new TraumaticBlow());
        add(new VitalStrike());
        add(new MercenarySpiralPierce());
    }

    /// <summary>ML_SPIRALPIERCE (mercenary_spiralpierce.cpp, RENEWAL): the Lord Knight ratio, no Ankle Snare; the base
    /// damage shares LK_SPIRALPIERCE's branch (battle.cpp:3987-4020, Battle/WeaponAttack.cs).</summary>
    public sealed class MercenarySpiralPierce() : WeaponSkillImpl(ML_SPIRALPIERCE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 50 + 50 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
        }
    }

    /// <summary>LK_TENSIONRELAX (relax.cpp): SC_TENSIONRELAX with val4 = time2 and the duration of time.</summary>
    public sealed class Relax() : SkillImpl(LK_TENSIONRELAX)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.ScStart4(map, src, target, LordKnightSc.TensionRelax, 100, lv, 0, 0,
                UnitSkill.Time2(map, SkillId, lv), UnitSkill.Time(map, SkillId, lv)));
    }

    /// <summary>LK_SPIRALPIERCE (spiralpierce.cpp).</summary>
    public sealed class SpiralPierce() : WeaponSkillImpl(LK_SPIRALPIERCE)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Type != BlType.Pc) d.Flag = (d.Flag & ~(BfRangeMask | BfWeaponMask)) | BfLong | BfMisc;
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 50 + 50 * lv;
            RangerSkills.LvlDmod(src, ref ratio, 100);
            if (src.Unit?.Sc.Get(DragonKnightSc.ChargingPierceCount) is { Val1: >= 10 }) ratio *= 2;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (target is Player || (target is Mob m && (m.Mode & Data.MobMode.StatusImmune) == 0)) // does not work on status immune
                StatusChange.ScStart1(map, src, target, Sc.Ankle, 100, 0, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    /// <summary>LK_HEADCRUSH (traumaticblow.cpp).</summary>
    public sealed class TraumaticBlow() : WeaponSkillImpl(LK_HEADCRUSH)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) => ratio += 40 * lv;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is Mob m && m.Data.Class == Data.MobClass.Boss)
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            base.CastEndDamageId(map, src, target, lv, tick, flag);
        }

        // Headcrush has chance of causing Bleeding status, except on demon and undead element
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            var ts = Combat.StatusOf(target);
            if (!(StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle) || ts.Race == RcDemon))
                StatusChange.ScStart2(map, src, target, Sc.Bleeding, 50, lv, src.Id, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    /// <summary>LK_JOINTBEAT (vitalstrike.cpp).</summary>
    public sealed class VitalStrike() : SkillImpl(LK_JOINTBEAT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 10 * lv - 50;
            // The 2x damage is only for the BREAK_NECK ailment.
            if ((mflag & BreakNeck) != 0 || (target.Unit?.Sc.Get(LordKnightSc.JointBeat) is { } jb && (jb.Val2 & BreakNeck) != 0))
                ratio *= 2;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var str = Combat.StatusOf(target).Str;
            flag = 1 << map.Random.Next(6);
            // Target should always receive double damage if neck is already broken
            if (flag != BreakNeck && target.Sc.Get(LordKnightSc.JointBeat) is { } jb && (jb.Val2 & BreakNeck) != 0) flag = BreakNeck;
            if (SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag) != 0)
                StatusChange.Start(map, src, target, LordKnightSc.JointBeat, (50 * (lv + 1) - 270 * str / 100) * 10, lv, flag & BreakFlags,
                    src.Id, 0, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    // ---- status change hooks (Skills/SkillStatusHooks.cs) ----

    /// <summary>status_get_sc_def's SC_JOINTBEAT case (status.cpp:9780-9782).</summary>
    public static int JointBeatTickDef2(StatusData status) => 1000 * ((status.Luk / 2 + status.Agi / 5) / 2);

    /// <summary>status_change_start's checks for an active SC_JOINTBEAT (status.cpp:10795-10799): the breaks stack.</summary>
    public static bool? Check(Unit bl, int type, ref int val2)
    {
        if (type != LordKnightSc.JointBeat || bl.Sc.Get(type) is not { } old) return null;
        if ((old.Val2 & BreakNeck) != 0) return false; // BREAK_NECK cannot be stacked with new breaks until the status is over.
        val2 |= old.Val2; // Stackable ailments
        return null;
    }

    /// <summary>status_change_start's val setup for the Lord Knight statuses.</summary>
    public static void Start(MapInstance map, Unit? src, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4,
        ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case LordKnightSc.TensionRelax: // status.cpp:11332-11341
                if (bl is Player sd) Sitting.ForceDown(map, sd);
                val2 = 12; // SP cost
                tickTime = 10000; // Decrease at 10secs intervals.
                val3 = (int)(tick / tickTime);
                tick = StatusChange.Infinite; // Duration sent to the client should be infinite
                break;
            case LordKnightSc.Parrying: // status.cpp:11343-11345
                val2 = 20 + val1 * 3; // Block Chance
                break;
            case LordKnightSc.JointBeat: // status.cpp:11351-11354
                if ((val2 & BreakNeck) != 0)
                    StatusChange.ScStart2(map, src, bl, Sc.Bleeding, 100, val1, val3, UnitSkill.Time2(map, LK_JOINTBEAT, val1));
                break;
            case LordKnightSc.Berserk: // status.cpp:11356-11366
                if (val3 == ShadowChaserSc.BloodyLust) StatusChange.ScStart1(map, src, bl, val3, 100, val1, tick);
                else StatusChange.ScStart4(map, src, bl, Sc.Endure, 100, 10, 0, 0, 1, tick);
                // HP healing is performing after the calc_status call. Val2 holds HP penalty
                if (val4 == 0) val4 = UnitSkill.Time2(map, LK_BERSERK, val1);
                if (val4 == 0) val4 = 10000; // Val4 holds damage interval
                val3 = (int)Math.Min(tick / val4, int.MaxValue); // val3 holds skill duration
                tickTime = val4;
                break;
            case LordKnightSc.Concentration: // status.cpp:11609-11618 (RENEWAL)
                val2 = 5 + val1 * 2; // Batk/Watk Increase
                val4 = 5 + val1 * 2; // Def reduction
                val3 = 10 * val1; // Hit Increase
                StatusChange.ScStart1(map, src, bl, Sc.Endure, 100, 1, tick); // Level 1 Endure effect
                break;
        }
    }

    /// <summary>The "1st thing to execute when loading status" switch after the calc (status.cpp:13247-13253).</summary>
    public static void AfterStart(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != LordKnightSc.Berserk) return;
        var maxHp = Combat.MaxHp(bl);
        if (e.Val2 == 0) // Don't heal if already set
        {
            SkillHelpers.Heal(map, bl, maxHp, 0, 1); // this healing must override BERSERK's block
            if (bl is Player p && p.Character.Sp != 0)
            {
                p.Character.Sp = 0; // Damage all SP
                EnterSequence.Par(p, World.Sp.Sp_, 0);
            }
        }
        e.Val2 = 5 * maxHp / 100;
    }

    /// <summary>status_change_end's Lord Knight cases (status.cpp:13714-13729).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case LordKnightSc.Concentration:
                if (bl.Sc.Get(Sc.Endure) is { Val4: 0 }) StatusChange.End(map, bl, Sc.Endure);
                break;
            case LordKnightSc.TensionRelax when bl is Player sd: // status.cpp:13810-13812
                NaturalHeal.TensionRelaxEnded(sd);
                break;
            case LordKnightSc.Berserk:
                // Bloody Lust's full heal is ShadowChaserSkills.BerserkEnded
                if (!(Combat.Hp(bl) > 200 && bl.Sc.Has(ShadowChaserSc.BloodyLust)) && Combat.Hp(bl) > 100 && e.Val2 != 0)
                    SetHp(bl, 100); // If val2 is removed, no HP penalty (dispelled?)
                if (bl.Sc.Get(Sc.Endure) is { } endure && endure.Val4 != 0)
                {
                    endure.Val4 = 0;
                    StatusChange.End(map, bl, Sc.Endure);
                }
                StatusChange.ScStart4(map, bl, bl, LordKnightSc.Regeneration, 100, 10, 0, 0, RgnHp | RgnSp, UnitSkill.Time(map, LK_BERSERK, e.Val1));
                break;
        }
    }

    /// <summary>status_change_timer for SC_TENSIONRELAX and SC_BERSERK: the next interval, 0 to end, null = not handled.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case LordKnightSc.TensionRelax: // status.cpp:14360-14365
                return Combat.MaxHp(bl) > Combat.Hp(bl) && --e.Val3 >= 0 ? 10000 : 0;
            case LordKnightSc.Berserk: // 5% every 10 seconds (status.cpp:14508-14514)
                return --e.Val3 > 0 && StatusChange.Charge(map, bl, e.Val2, 0) && Combat.Hp(bl) > 100 ? e.Val4 : 0;
        }
        return null;
    }

    /// <summary>status_damage (status.cpp:1640-1642): Berserk ends at 100 HP or less.</summary>
    public static void AfterDamage(MapInstance map, Unit target)
    {
        if (target.Sc.Has(LordKnightSc.Berserk) && Combat.Hp(target) <= 100) StatusChange.End(map, target, LordKnightSc.Berserk);
    }

    /// <summary>status_set_hp(bl, hp, 0).</summary>
    private static void SetHp(Unit bl, int hp)
    {
        switch (bl)
        {
            case Player p:
                p.Character.Hp = Math.Min(hp, p.Status.MaxHp);
                EnterSequence.Par(p, World.Sp.Hp, p.Character.Hp);
                break;
            case Mob m:
                m.Hp = Math.Min(hp, m.MaxHp);
                break;
        }
    }

    // ---- battle hooks ----

    /// <summary>battle_status_block_damage's SC_PARRYING (battle.cpp:1590-1594): true = the weapon hit is blocked.</summary>
    public static bool Parry(Unit target, int flag, int skillId, IBattleRandom rnd)
    {
        if (target.Sc.Get(LordKnightSc.Parrying) is not { } sce || (flag & BfWeapon) == 0 || skillId == WsCartTermination) return false;
        if (rnd.Next(100) >= sce.Val2 || target.Map is not { } map) return false;
        UnitSkill.NoDamage(map, target, target, LK_PARRYING, sce.Val1);
        Combat.SetAttackDelay(map, target, map.Now); // DELAY_EVENT_PARRY
        return true;
    }

    /// <summary>SC_AURABLADE (battle.cpp:4917-4925, RENEWAL): ATK added after the defense.</summary>
    public static long AuraBlade(BattleUnit src) =>
        src.Unit?.Sc.Get(LordKnightSc.AuraBlade) is { } ab ? (3L + ab.Val1) * src.Level : 0;

    /// <summary>battle_calc_attack_skill_ratio: SC_BERSERK +200 (battle.cpp:4429-4434, RENEWAL).</summary>
    public static int RatioBonus(StatusChanges sc) => sc.Has(LordKnightSc.Berserk) ? 200 : 0;

    /// <summary>The right hand weapon's weight (Spiral Pierce, battle.cpp:3999-4004).</summary>
    public static int WeaponWeight(World.GameData data, Player sd) =>
        sd.EquippedAt(Data.EquipPos.HandR) is { } w && data.Items.Get(w.NameId) is { Type: Data.ItemType.Weapon } d ? d.Weight : 0;

    // ---- calc hooks (Status/StatusChangeCalc.cs) for the Lord Knight and Paladin statuses ----

    /// <summary>battle_get_atkpercent: SC_CONCENTRATION, SC_JOINTBEAT waist, SC_INCATKRATE (battle.cpp:4368-4375).</summary>
    public static int AtkPercent(StatusChanges sc)
    {
        if (sc.Empty) return 0;
        var p = sc.Get(LordKnightSc.Concentration)?.Val2 ?? 0;
        if (sc.Get(LordKnightSc.JointBeat) is { } jb && (jb.Val2 & BreakWaist) != 0) p -= 25;
        p += sc.Get(PaladinSc.IncAtkRate)?.Val1 ?? 0;
        return p;
    }

    /// <summary>status_calc_str..luk: SC_INCALLSTATUS (status.cpp:6761-7126).</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Get(PaladinSc.IncAllStatus) is not { } all) return;
        s.Str += all.Val1; s.Agi += all.Val1; s.Vit += all.Val1; s.Int += all.Val1; s.Dex += all.Val1; s.Luk += all.Val1;
    }

    /// <summary>status_calc_hit / flee / def / def2 / mdef / mdef2 for the Lord Knight statuses and Gospel's.</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Empty) return;
        if (sc.Get(LordKnightSc.Concentration) is { } conc) // status.cpp:7555-7556, 7800-7801, 7884-7885
        {
            s.Hit += conc.Val3;
            s.Def -= s.Def * conc.Val4 / 100;
            s.Def2 -= s.Def2 * conc.Val4 / 100;
        }
        if (sc.Get(PaladinSc.IncHit) is { } ih) s.Hit += ih.Val1; // status.cpp:7549-7550
        if (sc.Get(PaladinSc.IncFlee) is { } iflee) s.Flee += iflee.Val1; // status.cpp:7631-7632
        if (sc.Get(PaladinSc.IncFleeRate) is { } ifr) s.Flee += s.Flee * ifr.Val1 / 100; // status.cpp:7673-7674
        if (sc.Get(PaladinSc.IncDefRate) is { } idr) s.Def += s.Def * idr.Val1 / 100; // status.cpp:7782-7783
        if (sc.Get(LordKnightSc.JointBeat) is { } jb) // status.cpp:7893-7895
            s.Def2 -= s.Def2 * ((jb.Val2 & BreakShoulder) != 0 ? 50 : 0) / 100 + s.Def2 * ((jb.Val2 & BreakWaist) != 0 ? 25 : 0) / 100;
        if (sc.Has(LordKnightSc.Berserk)) // status.cpp:7679-7680, 7753-7754, 7866-7867, 7928-7929, 7990-7991
        {
            s.Flee -= s.Flee * 50 / 100;
            s.Def = s.Def2 = s.Mdef = s.Mdef2 = 0;
        }
        s.Hit = Math.Clamp(s.Hit, 1, short.MaxValue);
        s.Flee = Math.Clamp(s.Flee, 1, short.MaxValue);
    }

    /// <summary>status_get_hpbonus STATUS_BONUS_RATE: SC_INCMHPRATE, SC_BERSERK +200% (status.cpp:3200-3207).</summary>
    public static int MaxHpRate(StatusChanges sc) => (sc.Get(PaladinSc.IncMhpRate)?.Val1 ?? 0) + (sc.Has(LordKnightSc.Berserk) ? 200 : 0);

    /// <summary>status_calc_speed's slow part: SC_JOINTBEAT ankle / knee, an enemy's SC_GOSPEL (status.cpp:8092-8097).</summary>
    public static int Slow(StatusChanges sc)
    {
        var val = 0;
        if (sc.Get(LordKnightSc.JointBeat) is { } jb && (jb.Val2 & (BreakAnkle | BreakKnee)) != 0)
            val = ((jb.Val2 & BreakAnkle) != 0 ? 50 : 0) + ((jb.Val2 & BreakKnee) != 0 ? 30 : 0);
        if (sc.Get(PaladinSc.Gospel) is { Val4: SkillFlag.BctEnemy }) val = Math.Max(val, 75);
        return val;
    }

    /// <summary>status_calc_speed's haste part: SC_BERSERK (status.cpp:8159-8160).</summary>
    public static int Haste(StatusChanges sc) => sc.Has(LordKnightSc.Berserk) ? 25 : 0;

    /// <summary>status_calc_aspd(fixed): SC_BERSERK raises the bonus to 15 (status.cpp:8282-8283).</summary>
    public static int AspdFixed(StatusChanges sc, int bonus) => bonus < 15 && sc.Has(LordKnightSc.Berserk) ? 15 : bonus;

    /// <summary>status_calc_aspd(!fixed): an enemy's SC_GOSPEL, SC_JOINTBEAT wrist / knee (status.cpp:8301-8312).</summary>
    public static int AspdBonus(StatusChanges sc)
    {
        if (sc.Empty) return 0;
        var bonus = 0;
        if (sc.Get(PaladinSc.Gospel) is { Val4: SkillFlag.BctEnemy }) bonus -= 75;
        if (sc.Get(LordKnightSc.JointBeat) is { } jb)
        {
            if ((jb.Val2 & BreakWrist) != 0) bonus -= 25;
            if ((jb.Val2 & BreakKnee) != 0) bonus -= 10;
        }
        return bonus;
    }
}
