// Monster (NPC_*) status, buff and utility skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/npc/skill_factory_npc.cpp (which class each skill maps to) and the per-skill files named on each class
//   below (widesilence.cpp ... widefreeze2.cpp, dragonfear.cpp, powerup.cpp, agilityup.cpp, stoneskin.cpp, antimagic.cpp,
//   attributechange.cpp, *attributechange.cpp, undeadattributechange.cpp, hallucination.cpp, hellpower.cpp, helldignity.cpp,
//   darkblessing.cpp, invisible.cpp, stop.cpp, invincibleoff.cpp, provocation.cpp, revenge.cpp, siegemode.cpp,
//   leash.cpp, wideleash.cpp, changelocation.cpp, lexaeterna2.cpp, npccoluceoheal.cpp, npccursedcircle.cpp,
//   npchowlingofmandragora.cpp, deadlycurse.cpp, deadlycurse2.cpp, decreaseallstats.cpp, increasedgravity.cpp,
//   milleniumshield2.cpp, widecriticalwounds.cpp, widesight.cpp, smoking.cpp) (NPC_WIDESOULDRAIN and NPC_EXPULSION are in
//   Skills/NpcAttackSkills*.cs);
//   src/map/skill.cpp skill_area_sub 3322-3350 (the SD_PREAMBLE packet), skill_castend_nodamage_id 4430-4431 (NPC_SMOKING);
//   src/map/status.cpp status_change_start values 10835-10845 (SC_KEEPING / SC_BARRIER), 11209-11226 (SC_GRADUAL_GRAVITY,
//   SC_ALL_STAT_DOWN, SC_DAMAGE_HEAL), 11737-11772 (SC_ARMOR, SC_SLOWCAST, SC_ARMORCHANGE), 11821-11825 (SC_INVINCIBLE),
//   11898-11902 (SC_NPC_HALLUCINATIONWALK), 12801-12803 (SC_RELIEVE_ON), 12960-12962 (SC_WEAPONBREAKER);
//   status_change_end 13520-13527 (SC_KEEPING / SC_BARRIER), 13790-13804 (SC_STOP); status_change_timer 14378-14382
//   (SC_GRADUAL_GRAVITY); status_calc_str..luk 6813-7162 (SC_ALL_STAT_DOWN), status_calc_hit 7567-7568 (SC_POWERUP),
//   status_calc_flee 7657-7658 / 7675-7678 (SC_NPC_HALLUCINATIONWALK, SC_AGIUP, SC_WIDEWEB), status_calc_def 7759-7760
//   (SC_KEEPING), status_calc_speed 8147-8148 / 8165-8166 / 8219-8220 (SC_AGIUP, SC_INVINCIBLE, SC_ARMOR),
//   status_calc_element(_lv) 8786-8787 / 8814-8815 (SC_CHANGEUNDEAD);
//   src/map/battle.cpp battle_status_block_damage 1638-1652 (SC_DAMAGE_HEAL), battle_calc_damage 1729-1730 (SC_BARRIER),
//   1854-1860 (SC_ARMORCHANGE), 1875-1877 (SC_ARMOR), 2042-2043 (SC_RELIEVE_ON), is_infinite_defense 2910-2912
//   (SC_INVINCIBLE), battle_get_atkpercent 4376-4385 (SC_POWERUP, SC_INVINCIBLE);
//   src/map/skill.cpp skill_castfix_sc 10217-10218 / skill_vfcastfix 10315-10316 (SC_SLOWCAST, players only),
//   skill_additional_effect 1440-1441 (SC_WEAPONBREAKER).
// NPC_MAXPAIN's answer and NPC_IMMUNE_PROPERTY are in Units/MobSkills.cs; SC_INVINCIBLE's ASPD goes through the monster
// aspd_rate (Status/StatusChangeCalc.ApplyMob). invincible.nodamage is in Battle/Combat.StatusDamage.
// Left out (one line each in the report): SC_HELLPOWER's
// no-resurrection, SC_DEADLY_DEFEASANCE's effects,
// SC_NPC_HALLUCINATIONWALK's magic dodge, the EF_HEAL /
// green number packets of SC_DAMAGE_HEAL (0x284 is not generated), SC_RELIEVE_ON's position after the mob DamageTaken rate (it runs in StatusDamage.Reduce here).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>sc_type values (status.hpp) of the monster statuses; NpcStatusSkillTests checks them against the loaded enum.</summary>
public static class NpcSc
{
    public const int Hallucination = 52, Keeping = 66, Barrier = 67, Armor = 104, ChangeUndead = 128, ElementalChange = 165,
        ArmorChange = 252, CriticalWound = 253, MagicMirror = 254, SlowCast = 255, HellPower = 294, Invincible = 295,
        MaxPain = 668, NpcHallucinationWalk = 758, WideWeb = 770, WeaponBreaker = 909, GradualGravity = 913, AllStatDown = 914,
        Regeneration = 153, StomachAche = 427, TearGasSob = 593, EmergencyMove = 756, Burnt = 771,
        DamageHeal = 916, RelieveOn = 927, RelieveOff = 928, PowerUp = 951, AgiUp = 952;
}

public static class NpcStatusSkills
{
    public const int NPC_ATTRICHANGE = 161, NPC_CHANGEWATER = 162, NPC_CHANGEGROUND = 163, NPC_CHANGEFIRE = 164, NPC_CHANGEWIND = 165,
        NPC_CHANGEPOISON = 166, NPC_CHANGEHOLY = 167, NPC_CHANGEDARKNESS = 168, NPC_CHANGETELEKINESIS = 169, NPC_PROVOCATION = 194,
        NPC_SMOKING = 195, NPC_KEEPING = 201, NPC_DARKBLESSING = 203, NPC_BARRIER = 204, NPC_DEFENDER = 205, NPC_HALLUCINATION = 207,
        NPC_REVENGE = 333, NPC_STOP = 342, NPC_WEAPONBRAKER = 343, NPC_CHANGEUNDEAD = 348, NPC_POWERUP = 349, NPC_AGIUP = 350,
        NPC_SIEGEMODE = 351, NPC_INVISIBLE = 353, NPC_DRAGONFEAR = 659, NPC_WIDESILENCE = 663, NPC_WIDEFREEZE = 664,
        NPC_WIDEBLEEDING = 665, NPC_WIDESTONE = 666, NPC_WIDECONFUSE = 667, NPC_WIDESLEEP = 668, NPC_WIDESIGHT = 669,
        NPC_MAGICMIRROR = 671, NPC_SLOWCAST = 672, NPC_EXPULSION = 674, NPC_STONESKIN = 675, NPC_ANTIMAGIC = 676, NPC_WIDECURSE = 677,
        NPC_WIDESTUN = 678, NPC_WIDESOULDRAIN = 680, NPC_HELLPOWER = 683, NPC_WIDEHELLDIGNITY = 684, NPC_INVINCIBLE = 685,
        NPC_INVINCIBLEOFF = 686, NPC_MILLENNIUMSHIELD = 707, NPC_MAXPAIN = 716, NPC_WIDEWEB = 721, NPC_LEX_AETERNA = 727,
        NPC_CHEAL = 729, NPC_SR_CURSEDCIRCLE = 730, NPC_MANDRAGORA = 735, NPC_HALLUCINATIONWALK = 743, NPC_LEASH = 747,
        NPC_WIDELEASH = 748, NPC_WIDECRITICALWOUND = 749, NPC_ALL_STAT_DOWN = 751, NPC_GRADUAL_GRAVITY = 752, NPC_DAMAGE_HEAL = 753,
        NPC_MOVE_COORDINATE = 755, NPC_WIDEBLEEDING2 = 756, NPC_WIDESILENCE2 = 757, NPC_WIDESTUN2 = 758, NPC_WIDESTONE2 = 759,
        NPC_WIDESLEEP2 = 760, NPC_WIDECURSE2 = 761, NPC_WIDECONFUSE2 = 762, NPC_WIDEFREEZE2 = 763, NPC_RELIEVE_ON = 771,
        NPC_RELIEVE_OFF = 772, NPC_DEADLYCURSE = 776, NPC_DEADLYCURSE2 = 779;

    private const int ScStun = 2, ScSilence = 6, ScConfusion = 7, ScBleeding = 9, ScComa = 185;
    private const int ScCursedCircleAtker = 414, ScCursedCircleTarget = 415, ScMandragora = 426, ScDeadlyDefeasance = 791;

    public static void Register(Action<SkillImpl> add)
    {
        foreach (var id in new[] { NPC_WIDESILENCE, NPC_WIDESILENCE2, NPC_WIDECURSE, NPC_WIDECURSE2, NPC_WIDESLEEP, NPC_WIDESLEEP2,
                     NPC_WIDEFREEZE, NPC_WIDEFREEZE2, NPC_WIDEBLEEDING, NPC_WIDEBLEEDING2, NPC_WIDECONFUSE, NPC_WIDECONFUSE2, NPC_WIDESTUN,
                     NPC_WIDESTUN2, NPC_WIDEWEB, NPC_WIDEHELLDIGNITY, NPC_SLOWCAST, NPC_DEADLYCURSE2 })
            add(new WideStatus(id));
        add(new WideStatus(NPC_WIDESTONE, stoneWait: true));
        add(new WideStatus(NPC_WIDESTONE2, stoneWait: true));
        add(new DragonFear());
        add(new WideLeash());
        add(new WideCriticalWounds());
        // the StatusSkillImpl entries of skill_factory_npc.cpp
        foreach (var id in new[] { NPC_BARRIER, NPC_DAMAGE_HEAL, NPC_DEFENDER, NPC_HALLUCINATIONWALK, NPC_INVINCIBLE, NPC_KEEPING,
                     NPC_MAGICMIRROR, NPC_MAXPAIN, NPC_RELIEVE_OFF, NPC_RELIEVE_ON, NPC_WEAPONBRAKER })
            add(new StatusSkillImpl(id));
        add(new SelfStatus2(NPC_POWERUP, (_, _) => (200, 100))); // powerup.cpp
        add(new SelfStatus2(NPC_AGIUP, (_, _) => (50, 100))); // agilityup.cpp
        add(new SelfStatus2(NPC_STONESKIN, (lv, id) => (lv, id))); // stoneskin.cpp
        add(new SelfStatus2(NPC_ANTIMAGIC, (lv, id) => (lv, id))); // antimagic.cpp
        add(new SelfStatus2(NPC_WIDESIGHT, (lv, id) => (lv, id))); // widesight.cpp
        foreach (var id in new[] { NPC_ATTRICHANGE, NPC_CHANGEWATER, NPC_CHANGEGROUND, NPC_CHANGEFIRE, NPC_CHANGEWIND, NPC_CHANGEPOISON,
                     NPC_CHANGEHOLY, NPC_CHANGEDARKNESS, NPC_CHANGETELEKINESIS })
            add(new AttributeChange(id));
        add(new UndeadAttributeChange());
        add(new Hallucination(NPC_HALLUCINATION));
        add(new HellPower());
        add(new DarkBlessing());
        add(new Invisible());
        add(new Stop());
        add(new InvincibleOff());
        add(new Provocation());
        add(new Revenge());
        add(new SiegeMode());
        add(new Leash());
        add(new ChangeLocation());
        add(new LexAeterna2());
        add(new ColuceoHeal());
        add(new CursedCircle());
        add(new HowlingOfMandragora());
        add(new ForcedStatus(NPC_DEADLYCURSE, damagePacket: false)); // deadlycurse.cpp
        add(new ForcedStatus(NPC_ALL_STAT_DOWN, damagePacket: true)); // decreaseallstats.cpp
        add(new ForcedStatus(NPC_GRADUAL_GRAVITY, damagePacket: false)); // increasedgravity.cpp
        add(new MilleniumShield2());
        add(new Smoking());
    }

    private static int ScOf(MapInstance map, int skillId) => map.Data!.Skills.Get(skillId)?.Sc ?? -1;

    /// <summary>
    /// The else branch the wide skills share: clif_skill_nodamage on the target, then map_foreachinallrange(skill_area_sub,
    /// target, splash, BL_CHAR, ..., flag|BCT_ENEMY|SD_PREAMBLE|1, skill_castend_nodamage_id).
    /// </summary>
    private static void WideArea(MapInstance map, Unit src, Unit target, int skillId, int lv, long tick, int flag)
    {
        SkillAttack.AreaTemp[2] = 0; // for SD_PREAMBLE
        UnitSkill.NoDamage(map, src, target, skillId, lv);
        var f = flag | SkillFlag.BctEnemy | SkillFlag.Preamble | 1;
        // skill_area_sub sends the SD_PREAMBLE packet to the first target (SkillAttack.ForEachInArea, skill.cpp:3341-3345)
        SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(skillId)!.GetSplash(lv), src, f,
            bl => UnitSkill.CastEndNoDamageId(map, src, bl, skillId, lv, tick, f), preamble: (skillId, lv, tick));
    }

    /// <summary>
    /// NPC_WIDESILENCE(2), WIDECURSE(2), WIDESLEEP(2), WIDEFREEZE(2), WIDEBLEEDING(2), WIDECONFUSE(2), WIDESTUN(2), WIDEWEB,
    /// WIDEHELLDIGNITY, SLOWCAST, DEADLYCURSE2: sc_start2(skill's status, 100, lv, src id, time2) on every enemy around.
    /// NPC_WIDESTONE(2) start SC_STONEWAIT with skill_get_time as the wait.
    /// </summary>
    // Ported from rathena src/map/skills/npc/widesilence.cpp castendNoDamageId (and the 20 files written the same way;
    // widepetrify.cpp / widepetrify2.cpp pass the delay) (commit 1c33058), GPL-3.0
    public sealed class WideStatus(int skillId, bool stoneWait = false) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                var time2 = UnitSkill.Time2(map, SkillId, lv);
                if (stoneWait) StatusChange.StartStoneWait(map, src, target, 100, lv, src.Id, time2, UnitSkill.Time(map, SkillId, lv));
                else StatusChange.ScStart2(map, src, target, ScOf(map, SkillId), 100, lv, src.Id, time2);
                return;
            }
            WideArea(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>NPC_DRAGONFEAR: one of stun, silence, confusion or bleeding, trying the next when the target resists.</summary>
    // Ported from rathena src/map/skills/npc/dragonfear.cpp (commit 1c33058), GPL-3.0
    public sealed class DragonFear() : SkillImpl(NPC_DRAGONFEAR)
    {
        private static readonly int[] Scs = [ScStun, ScSilence, ScConfusion, ScBleeding];

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                int i, j;
                j = i = map.Random.Next(Scs.Length);
                while (!StatusChange.ScStart2(map, src, target, Scs[i], 100, lv, src.Id, UnitSkill.Time2(map, SkillId, i + 1)))
                {
                    i++;
                    if (i == Scs.Length) i = 0;
                    if (i == j) break;
                }
                return;
            }
            WideArea(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>NPC_WIDELEASH: pulls every enemy around onto the caster's cell.</summary>
    // Ported from rathena src/map/skills/npc/wideleash.cpp (commit 1c33058), GPL-3.0
    public sealed class WideLeash() : SkillImpl(NPC_WIDELEASH)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                if (!Knockback.CheckUnitMovePos(map, 0, target, src.X, src.Y, true, true)) return; // SKILL_NOCONSUME_REQ
                Knockback.Blown(map, target);
                return;
            }
            WideArea(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>NPC_WIDECRITICALWOUND: a splash weapon hit around the caster that gives SC_CRITICALWOUND.</summary>
    // Ported from rathena src/map/skills/npc/widecriticalwounds.cpp (commit 1c33058), GPL-3.0
    public sealed class WideCriticalWounds() : SplashSkillImpl(NPC_WIDECRITICALWOUND)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, NpcSc.CriticalWound, 100, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.CastEndDamageId(map, src, src, SkillId, lv, tick, flag);
    }

    /// <summary>
    /// clif_skill_nodamage(sc_start2(src, target, skill's status, 100, val1, val2, skill_get_time)): NPC_POWERUP (200, 100),
    /// NPC_AGIUP (50, 100), NPC_STONESKIN / NPC_ANTIMAGIC / NPC_WIDESIGHT (lv, skill id).
    /// </summary>
    // Ported from rathena src/map/skills/npc/powerup.cpp, agilityup.cpp, stoneskin.cpp, antimagic.cpp, widesight.cpp (commit 1c33058), GPL-3.0
    public sealed class SelfStatus2(int skillId, Func<int, int, (int Val1, int Val2)> vals) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var (v1, v2) = vals(lv, SkillId);
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, ScOf(map, SkillId), 100, v1, v2, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>NPC_ATTRICHANGE and NPC_CHANGE*: SC_ELEMENTALCHANGE with val1 = lv, val2 = the skill's element.</summary>
    // Ported from rathena src/map/skills/npc/attributechange.cpp, fireattributechange.cpp, waterattributechange.cpp,
    // earthattributechange.cpp, windattributechange.cpp, poisonattributechange.cpp, holyattributechange.cpp,
    // shadowattributechange.cpp, ghostattributechange.cpp (commit 1c33058), GPL-3.0
    public sealed class AttributeChange(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, sk.Sc, 100, lv, Math.Max(sk.GetElement(lv), 0), UnitSkill.Time(map, SkillId, lv)));
        }
    }

    /// <summary>NPC_CHANGEUNDEAD: a weapon hit (+20% hit rate) with a 10% a level chance of SC_CHANGEUNDEAD.</summary>
    // Ported from rathena src/map/skills/npc/undeadattributechange.cpp (commit 1c33058), GPL-3.0
    public sealed class UndeadAttributeChange() : WeaponSkillImpl(NPC_CHANGEUNDEAD)
    {
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, NpcSc.ChangeUndead, 10 * lv, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) => hitRate += hitRate * 20 / 100;
    }

    /// <summary>NPC_HALLUCINATION: sc_start(skill's status, 20% a level, lv, time2).</summary>
    // Ported from rathena src/map/skills/npc/hallucination.cpp (commit 1c33058), GPL-3.0
    public class Hallucination(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart1(map, src, target, ScOf(map, SkillId), lv * 20, lv, UnitSkill.Time2(map, SkillId, lv)));
    }

    /// <summary>NPC_HELLPOWER: a WeaponSkillImpl whose no-damage part is the same as NPC_HALLUCINATION's.</summary>
    // Ported from rathena src/map/skills/npc/hellpower.cpp (commit 1c33058), GPL-3.0
    public sealed class HellPower() : WeaponSkillImpl(NPC_HELLPOWER)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart1(map, src, target, ScOf(map, SkillId), lv * 20, lv, UnitSkill.Time2(map, SkillId, lv)));
    }

    /// <summary>NPC_DARKBLESSING: SC_COMA at 50 + 5% a level.</summary>
    // Ported from rathena src/map/skills/npc/darkblessing.cpp (commit 1c33058), GPL-3.0
    public sealed class DarkBlessing() : SkillImpl(NPC_DARKBLESSING)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, ScOf(map, SkillId) is var sc and >= 0 ? sc : ScComa, 50 + lv * 5, lv, lv,
                    UnitSkill.Time2(map, SkillId, lv)));
    }

    /// <summary>NPC_INVISIBLE: SC_CLOAKING with val4 6 ("infinite cloak": attacks and skills do not end it).</summary>
    // Ported from rathena src/map/skills/npc/invisible.cpp (commit 1c33058), GPL-3.0
    public sealed class Invisible() : SkillImpl(NPC_INVISIBLE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart4(map, src, target, ScOf(map, SkillId), 100, lv, 0, 0, 6, UnitSkill.Time(map, SkillId, lv)));
    }

    /// <summary>NPC_STOP: SC_STOP on the target (val2 = caster) and, when it lands, on the caster (val2 = target).</summary>
    // Ported from rathena src/map/skills/npc/stop.cpp (commit 1c33058), GPL-3.0
    public sealed class Stop() : SkillImpl(NPC_STOP)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = ScOf(map, SkillId);
            var time = UnitSkill.Time(map, SkillId, lv);
            var ok = StatusChange.ScStart2(map, src, target, type, 100, lv, src.Id, time);
            UnitSkill.NoDamage(map, src, target, SkillId, lv, ok);
            if (ok) StatusChange.ScStart2(map, src, src, type, 100, lv, target.Id, time);
        }
    }

    /// <summary>NPC_INVINCIBLEOFF: ends SC_INVINCIBLE.</summary>
    // Ported from rathena src/map/skills/npc/invincibleoff.cpp (commit 1c33058), GPL-3.0
    public sealed class InvincibleOff() : SkillImpl(NPC_INVINCIBLEOFF)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            StatusChange.End(map, target, NpcSc.Invincible);
        }
    }

    /// <summary>NPC_PROVOCATION: the monster drops its target.</summary>
    // Ported from rathena src/map/skills/npc/provocation.cpp (commit 1c33058), GPL-3.0
    public sealed class Provocation() : SkillImpl(NPC_PROVOCATION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (src is Mob md) MobAi.UnlockTarget(map, md, tick);
        }
    }

    /// <summary>NPC_REVENGE: a slave targets whoever is targeting its master.</summary>
    // Ported from rathena src/map/skills/npc/revenge.cpp (commit 1c33058), GPL-3.0
    public sealed class Revenge() : SkillImpl(NPC_REVENGE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Mob { MasterId: > 0 } md) return;
            if (map.Find(md.MasterId) is not { } mbl || HomunSkills.GetTargeted(map, mbl) is not { } tbl) return;
            md.ProvokeFlag = tbl.Id;
            MobAi.Target(map, md, tbl);
        }
    }

    /// <summary>NPC_SIEGEMODE: not implemented in rathena either, only the packet.</summary>
    // Ported from rathena src/map/skills/npc/siegemode.cpp (commit 1c33058), GPL-3.0
    public sealed class SiegeMode() : SkillImpl(NPC_SIEGEMODE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>NPC_LEASH: pulls the target onto the caster's cell.</summary>
    // Ported from rathena src/map/skills/npc/leash.cpp (commit 1c33058), GPL-3.0
    public sealed class Leash() : SkillImpl(NPC_LEASH)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (!Knockback.CheckUnitMovePos(map, 0, target, src.X, src.Y, true, true)) return;
            Knockback.Blown(map, target);
        }
    }

    /// <summary>NPC_MOVE_COORDINATE: the target moves to the caster's cell; a caster that is not a boss takes the target's.</summary>
    // Ported from rathena src/map/skills/npc/changelocation.cpp (commit 1c33058), GPL-3.0
    public sealed class ChangeLocation() : SkillImpl(NPC_MOVE_COORDINATE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            int px = target.X, py = target.Y;
            if (!Knockback.CheckUnitMovePos(map, 0, target, src.X, src.Y, true, true)) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, lv, DamageType.Single);
            Knockback.Blown(map, target);
            // if caster is not a boss, switch coordinates with the target
            if (src is Mob { Data.Class: MobClass.Boss }) return;
            if (!Knockback.CheckUnitMovePos(map, 0, src, px, py, true, true)) return;
            Knockback.Blown(map, src);
        }
    }

    /// <summary>NPC_LEX_AETERNA: PR_LEXAETERNA lv 1 on every enemy in the area.</summary>
    // Ported from rathena src/map/skills/npc/lexaeterna2.cpp (commit 1c33058), GPL-3.0
    public sealed class LexAeterna2() : SkillImpl(NPC_LEX_AETERNA)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, f,
                bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillIds.PR_LEXAETERNA, 1, tick, f));
        }
    }

    /// <summary>NPC_CHEAL: heals the monsters around (party side) like Heal lv 10, but not undead ones or berserking ones.</summary>
    // Ported from rathena src/map/skills/npc/npccoluceoheal.cpp (commit 1c33058), GPL-3.0
    public sealed class ColuceoHeal() : SkillImpl(NPC_CHEAL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                var ts = Combat.StatusOf(target);
                if (StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle) || target.Sc.Has(LordKnightSc.Berserk)) return;
                var i = MagicAttack.Heal(Combat.Side(src), Combat.Side(target), map.Data!, new MapBattleRandom(map.Random), SkillIds.AL_HEAL, 10, heal: true);
                if (target is Mob tm && (tm.Mode & MobMode.StatusImmune) != 0) i = 0; // status_isimmune
                UnitSkill.NoDamage(map, src, target, SkillId, i);
                SkillHelpers.Heal(map, target, NinjaGunHooks.HealOrDamage(target, i), 0); // SC_AKAITSUKI
                return;
            }
            // map_foreachinallrange(..., BL_MOB, ..., flag|BCT_PARTY|1)
            var f = flag | SkillFlag.BctParty | 1;
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f, bl =>
            {
                if (bl is Mob) UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f);
            });
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>NPC_SR_CURSEDCIRCLE: like SR_CURSEDCIRCLE at a 50% chance, with 15 "spirit spheres" for monsters.</summary>
    // Ported from rathena src/map/skills/npc/npccursedcircle.cpp (commit 1c33058), GPL-3.0
    public sealed class CursedCircle() : SkillImpl(NPC_SR_CURSEDCIRCLE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var time = UnitSkill.Time(map, SkillId, lv);
            if ((flag & 1) != 0)
            {
                if (target is Mob { Data.Class: MobClass.Boss }) return;
                if (StatusChange.ScStart2(map, src, target, ScOf(map, SkillId) is var t and >= 0 ? t : ScCursedCircleTarget, 50, lv, src.Id, time))
                {
                    if (target is Mob md) MobAi.UnlockTarget(map, md, map.Now);
                    map.SendArea(src.X, src.Y, new Protocol.ZcBladestop { SrcId = (uint)src.Id, TargetId = (uint)target.Id, Flag = 1 });
                }
                return;
            }
            UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, lv, DamageType.Single);
            var limit = src is Player p ? p.SkillState.SpiritBallOld : 15; // assume 15 spiritballs in non-characters
            var count = 0;
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f, bl =>
            {
                if (count >= limit) return; // map_forcountinrange
                count++;
                UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f);
            });
            if (src is Player sd) SpiritBalls.Del(map, sd, count);
            UnitSkill.NoDamage(map, src, src, SkillId, lv,
                StatusChange.ScStart2(map, src, src, ScCursedCircleAtker, 50, lv, count, time));
        }
    }

    /// <summary>NPC_MANDRAGORA: players around may get SC_MANDRAGORA and lose 25 + 5% a level of their SP.</summary>
    // Ported from rathena src/map/skills/npc/npchowlingofmandragora.cpp (commit 1c33058), GPL-3.0
    public sealed class HowlingOfMandragora() : SkillImpl(NPC_MANDRAGORA)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = ScOf(map, SkillId) is var t and >= 0 ? t : ScMandragora;
            if ((flag & 1) != 0)
            {
                var ts = Combat.StatusOf(target);
                var rate = Math.Max(10, 20 * lv - (ts.Vit + ts.Luk) / 5);
                // don't activate if target is a monster or zap SP if target already has Mandragora active
                if (target is Mob || target.Sc.Has(type)) return;
                if (map.Random.Next(100) < rate)
                {
                    StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv));
                    if (target is Player tp) SkillHelpers.Heal(map, target, 0, -(tp.Character.MaxSp * (25 + 5 * lv) / 100)); // status_zap
                }
                return;
            }
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, f,
                bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f));
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    /// <summary>
    /// status_change_start(src, target, skill's status, 10000, lv, 0, 0, 0, time, NOAVOID|NOTICKDEF|NORATEDEF):
    /// NPC_DEADLYCURSE, NPC_GRADUAL_GRAVITY, and NPC_ALL_STAT_DOWN (which also shows a dummy hit).
    /// </summary>
    // Ported from rathena src/map/skills/npc/deadlycurse.cpp, increasedgravity.cpp, decreaseallstats.cpp (commit 1c33058), GPL-3.0
    public sealed class ForcedStatus(int skillId, bool damagePacket) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = ScOf(map, SkillId);
            if (type < 0 && SkillId == NPC_DEADLYCURSE) type = ScDeadlyDefeasance;
            StatusChange.Start(map, src, target, type, 10000, lv, 0, 0, 0, UnitSkill.Time(map, SkillId, lv),
                ScStart.NoAvoid | ScStart.NoTickDef | ScStart.NoRateDef);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (damagePacket)
                UnitSkill.Damage(map, src, target, tick, Combat.StatusOf(src).Amotion, 0, DmgvalIgnore, 1, SkillId, lv, DamageType.Single);
        }
    }

    /// <summary>NPC_MILLENNIUMSHIELD: SC_MILLENNIUMSHIELD; the packet only when it starts.</summary>
    // Ported from rathena src/map/skills/npc/milleniumshield2.cpp (commit 1c33058), GPL-3.0
    public sealed class MilleniumShield2() : SkillImpl(NPC_MILLENNIUMSHIELD)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (StatusChange.ScStart1(map, src, target, ScOf(map, SkillId), 100, lv, UnitSkill.Time(map, SkillId, lv)))
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>NPC_SMOKING: a self skill that ends in skill_castend_damage_id (skill.cpp:4430-4431): misc damage 3 on itself.</summary>
    // Ported from rathena src/map/skills/npc/smoking.cpp (commit 1c33058), GPL-3.0
    public sealed class Smoking() : SkillImpl(NPC_SMOKING)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.CastEndDamageId(map, src, target, SkillId, lv, tick, flag);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
    }

    // ---- status hooks (called from StatusChange / StatusChangeCalc / StatusDamage / SkillStatusHooks) ----

    /// <summary>status_change_start's value setup for the monster statuses.</summary>
    public static void StartValues(MapInstance map, Unit bl, int type, ref int val1, ref int val2, ref int val3, ref int val4, ref long tick,
        ref int tickTime)
    {
        switch (type)
        {
            case NpcSc.Keeping or NpcSc.Barrier: // status.cpp:10835-10845 (every unit here has a unit_data)
            {
                var endtick = map.Now + tick;
                bl.AttackableTime = endtick;
                bl.CanActTick = endtick;
                bl.CanMoveTick = endtick;
                bl.EndureTick = endtick;
                val4 = (int)Math.Min(tick - tickTime, int.MaxValue); // remaining time
                break;
            }
            case NpcSc.GradualGravity: // status.cpp:11209-11213
                val2 = 10 * val1;
                tickTime = 1000; // status_get_sc_interval (status.cpp:9578-9582)
                val4 = (int)Math.Min(tick - tickTime, int.MaxValue); // remaining time
                break;
            case NpcSc.AllStatDown: // status.cpp:11214-11219
                val2 = 20 * val1;
                if (val1 < (map.Data?.Skills.Get(NPC_ALL_STAT_DOWN)?.MaxLevel ?? 5)) val2 -= 10;
                break;
            case NpcSc.DamageHeal: // status.cpp:11220-11232
                val2 = val1 switch { 1 => BfWeapon, 2 => BfMagic, 3 => BfMisc, _ => val2 };
                break;
            case NpcSc.Armor: // status.cpp:11737-11742, NPC_DEFENDER
                val2 = 8; // damage will be divided by this value
                val3 = BfLong; // range
                val4 = BfWeapon | BfMisc; // type
                break;
            case NpcSc.SlowCast: // status.cpp:11762-11764
                val2 = 20 * val1; // cast rate
                break;
            case NpcSc.ArmorChange: // status.cpp:11766-11779
                if (val2 == NPC_ANTIMAGIC) { val2 = -20; val3 = 20; } // boost mdef
                else { val2 = 20; val3 = -20; } // boost def
                val1 = 1 + (val1 - 1) % 5; // Level 6 ~ 10 use effect of level 1 ~ 5
                val2 *= val1; // 20% per level
                val3 *= val1;
                break;
            case NpcSc.CriticalWound: // status.cpp:11751-11756
                val1 = 1 + (val1 - 1) % 5; // Level 6 ~ 10 use effect of level 1 ~ 5
                val2 = 20 * val1; // Heal effectiveness decrease
                break;
            case NpcSc.Regeneration: // status.cpp:11451-11458; a val4 blocks regen rather than increase it
                val2 = val1 == 1 ? 2 : val1; // HP Regerenation rate
                val3 = val1; // SP Regeneration Rate
                break;
            case NpcSc.Burnt: // status.cpp:12568-12575 (NPC_FIRESTORM)
                val3 = 10;
                val4 = (int)(tick / 1000);
                tickTime = 1000;
                break;
            case NpcSc.StomachAche: // status.cpp:12312-12316
                val2 = 8; // SP consume.
                val4 = (int)(tick / 10000);
                tickTime = 10000;
                break;
            case NpcSc.TearGasSob: // status.cpp:12308-12311
                val4 = (int)(tick / 3000);
                tickTime = 3000;
                break;
            case SoulReaperSc.SoulCurse: // battle.cpp:687-700: + 100 % shadow damage, + 20 % on a boss; kept here for AttrRatio, which
                val2 = bl is Mob { Data.Class: MobClass.Boss } ? 20 : 100; // does not always know the target
                break;
            case NpcSc.EmergencyMove: // status.cpp:12704-12706
                val2 = 25; // Movement speed increase
                break;
            case NpcSc.Invincible: // status.cpp:11821-11825
                val2 = 100; // ATKpercent increase
                val3 = 50; // speed increase
                val4 = 700; // ASPD increase
                break;
            case NpcSc.NpcHallucinationWalk: // status.cpp:11898-11902
                val2 = 50 * val1; // flee
                val3 = 10 * val1; // evasion rate of magical attacks
                break;
            case NpcSc.RelieveOn: // status.cpp:12801-12803
                val2 = Math.Min(10 * val1, 99); // % damage received reduced
                break;
            case NpcSc.WeaponBreaker: // status.cpp:12960-12962
                val2 = val1 * 2 * 100; // chance to break weapon
                break;
        }
    }

    /// <summary>status_change_end for SC_KEEPING / SC_BARRIER (status.cpp:13520-13527) and SC_STOP (13790-13804).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case NpcSc.Keeping or NpcSc.Barrier:
                bl.AttackableTime = map.Now;
                bl.CanActTick = map.Now;
                bl.CanMoveTick = map.Now;
                bl.EndureTick = map.Now;
                break;
            case Sc.Stop when e.Val2 != 0:
                if (map.Find(e.Val2) is { } tbl && tbl.Sc.Get(Sc.Stop) is { } tsce && tsce.Val2 == bl.Id) StatusChange.End(map, tbl, Sc.Stop);
                break;
        }
    }

    /// <summary>status_change_timer SC_GRADUAL_GRAVITY (status.cpp:14378-14382): max HP * val2 % each second.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        switch (e.Type)
        {
            case NpcSc.Burnt: // status.cpp:15115-15128: 2000 HP a second, never the last one
                if (--e.Val4 < 0) return 0;
                Combat.StatusDamage(map, null, bl, Math.Min(2000, Combat.Hp(bl) - 1), 0);
                return bl.Sc.Get(e.Type) == e ? 1000 : 0;
            case NpcSc.TearGasSob: // status.cpp:14894-14900
                if (--e.Val4 < 0) return 0;
                map.SendArea(bl.X, bl.Y, new RoServer.Protocol.ZcEmotion { Gid = bl.Id, Type = 28 /* ET_CRY (clif.hpp:292) */ });
                return 3000;
            case NpcSc.StomachAche: // status.cpp:14901-14912: SP down and forced to sit
                if (--e.Val4 < 0) return 0;
                StatusChange.Charge(map, bl, 0, e.Val2);
                if (bl is Player sd && !Sitting.IsSitting(sd)) Sitting.SetSit(map, sd);
                return 10000;
            case NpcSc.GradualGravity: break;
            default: return null;
        }
        if (e.Val4 >= 0) Combat.StatusDamage(map, null, bl, (long)Combat.MaxHp(bl) * e.Val2 / 100, 0); // status_zap
        if (bl.Sc.Get(e.Type) != e || bl.IsDead) return 0;
        // status.cpp:15218-15223: with an interval and at least 100 ms left, wait for the next one
        if (e.Val4 < 100) return 0;
        var next = Math.Min(e.Val4, 1000);
        e.Val4 -= 1000;
        return next;
    }

    /// <summary>status_calc_str..luk: SC_ALL_STAT_DOWN takes val2 off every stat.</summary>
    public static void Stats(StatusChanges sc, StatusData s)
    {
        if (sc.Get(NpcSc.AllStatDown) is not { } asd) return;
        s.Str -= asd.Val2; s.Agi -= asd.Val2; s.Vit -= asd.Val2; s.Int -= asd.Val2; s.Dex -= asd.Val2; s.Luk -= asd.Val2;
    }

    /// <summary>status_calc_hit / status_calc_flee: SC_POWERUP, SC_NPC_HALLUCINATIONWALK, SC_AGIUP, SC_WIDEWEB.</summary>
    public static void HitFlee(StatusChanges sc, StatusData s)
    {
        if (sc.Get(NpcSc.PowerUp) is { } pu) s.Hit += s.Hit * pu.Val2 / 100;
        if (sc.Get(NpcSc.NpcHallucinationWalk) is { } hw) s.Flee += hw.Val2;
        if (sc.Get(NpcSc.AgiUp) is { } au) s.Flee += s.Flee * au.Val2 / 100;
        if (sc.Has(NpcSc.WideWeb) && !sc.Has(ProfessorSc.SpiderWeb)) s.Flee -= s.Flee * 50 / 100; // one 50% for both
    }

    /// <summary>status_calc_def: SC_KEEPING returns 90 (status.cpp:7759-7760).</summary>
    public static void Def(StatusChanges sc, StatusData s)
    {
        if (sc.Has(NpcSc.Keeping) && !BardSkills.NoDef(sc)) s.Def = 90;
    }

    /// <summary>status_calc_element / _lv: SC_CHANGEUNDEAD makes the unit undead 1.</summary>
    public static bool ChangeUndead(StatusChanges sc, StatusData s)
    {
        if (!sc.Has(NpcSc.ChangeUndead)) return false;
        s.DefEle = EleUndead;
        s.EleLv = 1;
        return true;
    }

    /// <summary>status_calc_speed GetMoveHasteValue1: SC_AGIUP val1, SC_INVINCIBLE val3.</summary>
    public static int Haste(StatusChanges sc) =>
        Math.Max(sc.Get(NpcSc.AgiUp)?.Val1 ?? 0, sc.Get(NpcSc.Invincible)?.Val3 ?? 0);

    /// <summary>status_calc_speed: SC_ARMOR (NPC_DEFENDER) keeps the speed at 200 or slower.</summary>
    public static int SpeedFloor(StatusChanges sc, int speed) => sc.Has(NpcSc.Armor) ? Math.Max(speed, 200) : speed;

    /// <summary>battle_get_atkpercent: SC_POWERUP val1, SC_INVINCIBLE val2.</summary>
    public static int AtkPercent(StatusChanges sc) => (sc.Get(NpcSc.PowerUp)?.Val1 ?? 0) + (sc.Get(NpcSc.Invincible)?.Val2 ?? 0);

    /// <summary>is_infinite_defense: SC_INVINCIBLE (battle.cpp:2910-2912).</summary>
    public static bool Invincible(Unit? target) => target is not null && target.Sc.Has(NpcSc.Invincible);

    /// <summary>battle_calc_damage: SC_BARRIER makes every hit 1 damage a hit (battle.cpp:1729-1730).</summary>
    public static bool Barrier(Unit target) => target.Sc.Has(NpcSc.Barrier);

    private const int EfHeal = 312, EfGreenNumber = 657; // e_special_effects (script.hpp:1078, 1423)

    /// <summary>clif_specialeffect_value (clif.cpp:9739-9754): AREA, then the -id copy to a disguised player.</summary>
    internal static void EffectValue(MapInstance map, Unit bl, int effectId, int num)
    {
        var p = new Protocol.ZcNotifyEffect3 { Id = (uint)bl.Id, EffectId = effectId, Num = num };
        map.SendArea(bl.X, bl.Y, p);
        Units.Disguise.SendCopy(bl, p, c => c.Id = Units.Disguise.SelfId(bl));
    }

    /// <summary>battle_status_block_damage: SC_DAMAGE_HEAL turns hits of its type into healing (battle.cpp:1638-1652).</summary>
    public static bool DamageHeal(Unit target, int flag, ref long damage)
    {
        if (target.Sc.Get(NpcSc.DamageHeal) is not { } sce || damage <= 0 || (flag & sce.Val2) == 0 || target.Map is not { } map) return false;
        var heal = (int)Math.Min(damage, int.MaxValue);
        EffectValue(map, target, (flag & BfWeapon) != 0 ? EfHeal : 1143, heal);
        EffectValue(map, target, EfGreenNumber, heal);
        SkillHelpers.Heal(map, target, heal, 0);
        damage = 0;
        return true;
    }

    /// <summary>battle_calc_damage's tsc reductions: SC_ARMORCHANGE (1854-1860), SC_ARMOR (1875-1877), SC_RELIEVE_ON (2042-2043).</summary>
    public static long TargetDamage(Unit target, long damage, int flag)
    {
        var sc = target.Sc;
        if (sc.Get(NpcSc.ArmorChange) is { } ac)
        {
            // on official servers SC_ARMORCHANGE does not change DEF/MDEF but rather increases/decreases the damage
            if ((flag & BfWeapon) != 0) damage -= damage * ac.Val2 / 100;
            else if ((flag & BfMagic) != 0) damage -= damage * ac.Val3 / 100;
        }
        if (sc.Get(NpcSc.Armor) is { } ar && (ar.Val3 & flag) != 0 && (ar.Val4 & flag) != 0) damage /= ar.Val2; // NPC_DEFENDER
        if (sc.Get(NpcSc.RelieveOn) is { } rel && !sc.Has(NpcSc.RelieveOff)) damage = Math.Max(damage - damage * rel.Val2 / 100, 1);
        return damage;
    }

    /// <summary>battle_attr_fix (RENEWAL): what the target's statuses add to the ratio of an element; fire burns a wide web away.</summary>
    // Ported from rathena src/map/battle.cpp:612-625, 687-700 (commit 1c33058), GPL-3.0
    public static int AttrRatio(StatusChanges? tsc, Unit? target, int atkElem)
    {
        const int EleFire = 3, EleDark = 7;
        if (tsc is null || tsc.Empty) return 0;
        if (atkElem == EleDark) return tsc.Get(SoulReaperSc.SoulCurse)?.Val2 ?? 0;
        if (atkElem != EleFire) return 0;
        var add = tsc.Has(NpcSc.Burnt) ? 400 : 0;
        if (tsc.Has(NpcSc.WideWeb))
        {
            add += 100;
            if (target?.Map is { } map) StatusChange.End(map, target, NpcSc.WideWeb);
        }
        return add;
    }

    /// <summary>skill_vfcastfix: SC_SLOWCAST is a negative VARCAST_REDUCTION (skill.cpp:10315-10316).</summary>
    public static int VarCastReduction(StatusChanges sc) => -(sc.Get(NpcSc.SlowCast)?.Val2 ?? 0);

    /// <summary>skill_additional_effect: SC_WEAPONBREAKER adds val2 to the target weapon break rate (skill.cpp:1440-1441).</summary>
    public static int WeaponBreakRate(StatusChanges sc) => sc.Get(NpcSc.WeaponBreaker)?.Val2 ?? 0;
}
