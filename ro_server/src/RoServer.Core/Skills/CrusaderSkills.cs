// Crusader skills. Ported from rathena src/map/skills/swordman/holycross.cpp, smite.cpp, shieldboomerang.cpp,
// shieldreflect.cpp, resistantsouls.cpp and skill_factory_swordman.cpp (CR_AUTOGUARD, CR_DEFENDER, CR_SHRINK,
// CR_SPEARQUICKEN) (commit 1c33058), GPL-3.0.
// Coverage (10 of 14 CR_ skills of the Crusader tree):
//   CR_HOLYCROSS, CR_SHIELDCHARGE, CR_SHIELDBOOMERANG (ratio and the forced neutral element; WeaponAttack.cs),
//   CR_AUTOGUARD (SC_AUTOGUARD: ATK_MISS in Battle/StatusDamage.cs), CR_DEFENDER (SC_DEFENDER: long range weapon
//   reduction, walk speed, ASPD), CR_REFLECTSHIELD (SC_REFLECTSHIELD: StatusDamage.Reflect), CR_PROVIDENCE
//   (SC_PROVIDENCE: holy / demon resist in StatusCalcPort), CR_SPEARQUICKEN (ASPD, CRIT, FLEE), CR_SHRINK (stun on a
//   guard, RENEWAL); the Shield Boomerang base damage (4 * refine + shield
//   weight / 10 as weapon ATK, battle.cpp:4056-4077, Battle/WeaponAttack.cs); passive CR_TRUST (+200 MaxHP per level, holy resist; Status/StatusCalcPort.cs).
// CR_DEVOTION is in Skills/Devotion.cs.
// CR_GRANDCROSS / NPC_GRANDDARKNESS (grandcross.cpp; skill.cpp:4443-4445 places it on the caster's cell, the 29-cell layout
//   14186-14200, val1 hits per cell 6246-6249 / 6886-6891 / 12472-12476, the self-locks STRIPSHIELD + ANKLE 5118-5138 in
//   UnitSkill.CastEndId; battle.cpp:6172-6204 / 6244-6257 the damage in MagicAttack.cs). The caster is hit only when the
//   skill has INF2_TARGETSELF (battle.cpp:8050-8054): NPC_GRANDDARKNESS has it, CR_GRANDCROSS does not in db/re at 1c33058.
// applyCounterAdditionalEffects (grandcross.cpp:12-18: the self hit only triggers "when hit by physical attack" autospells).
// The Crusader link (SC_SPIRIT SL_CRUSADER): Shield Boomerang always hits and deals +100% (Battle/WeaponAttack.cs), half
// delay (UnitSkill.DelayFix). Left out: Dark Crow (SC_DARKCROW is a third-job status).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

public static class CrusaderSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(SkillIds.CR_AUTOGUARD, endIfRunning: true));
        add(new StatusSkillImpl(SkillIds.CR_DEFENDER, endIfRunning: true));
        add(new HolyCross());
        add(new ResistantSouls());
        add(new StatusSkillImpl(SkillIds.CR_REFLECTSHIELD)); // SC_DARKCROW does not exist yet
        add(new Devotion.Sacrifice());
        add(new ShieldBoomerang());
        add(new Smite());
        add(new StatusSkillImpl(SkillIds.CR_SHRINK, endIfRunning: true));
        add(new StatusSkillImpl(SkillIds.CR_SPEARQUICKEN));
        add(new GrandCross(SkillIds.CR_GRANDCROSS));
        add(new GrandCross(SkillIds.NPC_GRANDDARKNESS));
    }

    public sealed class GrandCross(int skillId) : SkillImpl(skillId)
    {
        /// <summary>grandcross.cpp:12-18: on the caster itself only "when hit by physical attack" autospells trigger.</summary>
        public override void ApplyCounterAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, ref int attackType)
        {
            if (src != target || SkillId != SkillIds.CR_GRANDCROSS) return;
            attackType |= 0x0001; // BF_WEAPON
            attackType &= ~0x0002; // BF_MAGIC
        }

        // skill.cpp:4443-4445: a self skill with a unit is placed on the caster's cell
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src == target) UnitSkill.CastEndPos2(map, src, src.X, src.Y, SkillId, lv, tick, 0);
        }

        // flag |= 1 keeps the ammo; the unit itself is placed with flag 0
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        // blind on undead and demons, not on players
        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (target is Player) return;
            var ts = Combat.StatusOf(target);
            if (StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle) || ts.Race == RcDemon)
                StatusChange.ScStart1(map, src, target, Sc.Blind, 100, lv, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    public sealed class HolyCross() : WeaponSkillImpl(SkillIds.CR_HOLYCROSS)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += src.Player is not null && src.Status.Weapon == W2hSpear ? 70 * lv : 35 * lv; // RENEWAL

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Blind, 3 * lv, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class ResistantSouls() : SkillImpl(SkillIds.CR_PROVIDENCE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // check they are not another crusader
            if (src is Player sd && target is Player dstsd
                && map.Data!.Jobs.IsJob(map.Data.Jobs.Get(dstsd.Character.Class)?.MapId ?? 0, JobDb.SecondMask, "CRUSADER"))
            {
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            var type = map.Data!.Skills.Get(SkillId)!.Sc;
            UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }
    }

    public sealed class ShieldBoomerang() : WeaponSkillImpl(SkillIds.CR_SHIELDBOOMERANG)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += -100 + lv * 80; // RENEWAL
    }

    public sealed class Smite() : WeaponSkillImpl(SkillIds.CR_SHIELDCHARGE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 20 * lv;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 15 + lv * 5, lv, UnitSkill.Time2(map, SkillId, lv));
    }
}
