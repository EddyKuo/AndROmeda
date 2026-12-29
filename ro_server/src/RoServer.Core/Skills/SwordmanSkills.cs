// Swordman skills. Ported from rathena src/map/skills/swordman/bash.cpp, magnum.cpp, provoke.cpp and
// skill_factory_swordman.cpp (SM_ENDURE as StatusSkillImpl) (commit 1c33058), GPL-3.0.
// SM_SWORD / SM_TWOHAND are masteries (WeaponAttack.AddMastery), SM_RECOVERY is natural regen (Status/NaturalHeal.cs).
// Provoke sets the monster's provoke_flag (provoke.cpp:38-42, Units/MobAi.CanChangeTarget).
// Provoke's Coma check: Combat.CheckComa (battle_check_coma, provoke.cpp:43-45).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class SwordmanSkills
{
    private const int SmFatalBlow = 145; // SM_FATALBLOW (109 is BS_SKINTEMPER)

    public static void Register(Action<SkillImpl> add)
    {
        add(new Bash());
        add(new MagnumBreak());
        add(new Provoke());
        add(new StatusSkillImpl(SkillIds.SM_ENDURE));
    }

    public sealed class Bash() : WeaponSkillImpl(SkillIds.SM_BASH)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 30 * lv; // base 100% + 30% per level

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) =>
            hitRate += hitRate * 5 * lv / 100; // +5% of the final hit rate per level

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (src is Player sd && lv > 5 && SkillTree.Check(sd, SmFatalBlow) > 0)
            {
                // BaseChance gets multiplied with BaseLevel/50.0; 500/50 simplifies to 10
                var stunChance = (lv - 5) * sd.Character.BaseLevel * 10;
                StatusChange.Start(map, src, target, Sc.Stun, stunChance, lv, 0, 0, 0, UnitSkill.Time2(map, SkillId, lv));
            }
        }
    }

    public sealed class MagnumBreak() : SkillImpl(SkillIds.SM_MAGNUM)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (mflag == 1) ratio += 20 * lv; // inner 3x3 circle
            else ratio += 10 * lv;            // outer 5x5 circle
        }

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) =>
            hitRate += hitRate * 10 * lv / 100;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) return;
            // For players, damage depends on distance, so add it to flag if it is > 1
            var distance = src is Player ? Combat.Distance(src, target) : 0;
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick,
                flag | SkillFlag.Animation | distance);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[1] = 0;
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy | 1;
            SkillAttack.ForEachInRange(map, src, splash, src, f, t =>
            {
                if (Combat.BattleCheckRange(src, t, splash)) UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f); // shoot range
            });
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            // RENEWAL: 20% of the weapon ATK becomes fire (SC_SUB_WEAPONPROPERTY, WeaponAttack)
            StatusChange.ScStart4(map, src, src, Sc.SubWeaponProperty, 100, 3 /* ELE_FIRE */, 20, SkillId, 0, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    public sealed class Provoke() : SkillImpl(SkillIds.SM_PROVOKE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit bl, int lv, long tick, int flag)
        {
            var data = map.Data!;
            var ts = Combat.StatusOf(bl);
            if (bl is Mob m0 && (m0.Mode & MobMode.StatusImmune) != 0) return;
            if (StatusChange.IsUndead(ts.Race, ts.DefEle, data.Battle)) return;
            // Official chance is 70% + 3%*skill_lv + srcBaseLevel% - tarBaseLevel%
            var success = StatusChange.ScStart1(map, src, bl, Sc.Provoke, 70 + 3 * lv + SkillHelpers.Level(src) - SkillHelpers.Level(bl), lv,
                UnitSkill.Time(map, SkillId, lv));
            if (!success)
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            UnitSkill.NoDamage(map, src, bl, SkillId, lv);
            UnitSkill.CastCancel(map, bl); // unit_skillcastcancel(bl, 2)
            if (bl is Mob md)
            {
                md.ProvokeFlag = src.Id; // dstmd->state.provoke_flag
                MobAi.Target(map, md, src);
            }
            // Provoke can cause Coma even though it's a nodamage skill (provoke.cpp:43-45)
            if (src is Player csd && Combat.CheckComa(map, csd, bl, (int)BattleFlagType.Misc))
                StatusChange.Start(map, src, bl, ClownSc.Coma, 10000, lv, 0, src.Id, 0, 1); // SC_COMA ends in its start check
        }
    }
}
