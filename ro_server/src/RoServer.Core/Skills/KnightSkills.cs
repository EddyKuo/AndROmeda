// Knight skills. Ported from rathena src/map/skills/swordman/pierce.cpp, spearstab.cpp, spearboomerang.cpp,
// brandishspear.cpp (RENEWAL), counterattack.cpp, bowlingbash.cpp (RENEWAL), chargeattack.cpp (RENEWAL) and
// skill_factory_swordman.cpp:172-189 (KN_ONEHAND / KN_TWOHANDQUICKEN as StatusSkillImpl) (commit 1c33058), GPL-3.0.
//
// Coverage (Knight, job 7):
//   KN_SPEARMASTERY      done (WeaponAttack.AddMastery; 5 per level when riding, battle.cpp:2349-2357)
//   KN_PIERCE            done (hit count by size; SC_CHARGINGPIERCE_COUNT is a Dragon Knight status, left out)
//   KN_BRANDISHSPEAR     done (Renewal map_foreachindir, ranged; the SC_STRIPWEAPON self-lock after cast in UnitSkill.SelfLock)
//   KN_SPEARSTAB         done
//   KN_SPEARBOOMERANG    done
//   KN_TWOHANDQUICKEN    done (SC_TWOHANDQUICKEN: ASPD, CRIT, HIT; ends when the weapon no longer fits)
//   KN_AUTOCOUNTER       done (SC_AUTOCOUNTER, the counter in Combat.BattleWeaponAttack, crit in WeaponAttack)
//   KN_BOWLINGBASH       done (Renewal splash; 2H sword hit count)
//   KN_RIDING            done (OPTION_RIDING: speed haste 25, +10000 weight, spear size fix; StatusCalcPort)
//   KN_CAVALIERMASTERY   done (riding ASPD penalty 50 - 10 * lv, StatusCalcPort.BaseAspd)
//   KN_CHARGEATK         done (Renewal knockback 2, +2 on PvP maps)
//   KN_ONEHAND           done (SC_ONEHAND, quest skill)
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

public static class KnightSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new Pierce());
        add(new SpearStab());
        add(new SpearBoomerang());
        add(new BrandishSpear());
        add(new StatusSkillImpl(SkillIds.KN_TWOHANDQUICKEN));
        add(new CounterAttack());
        add(new BowlingBash());
        add(new ChargeAttack());
        add(new StatusSkillImpl(SkillIds.KN_ONEHAND));
    }

    public sealed class Pierce() : WeaponSkillImpl(SkillIds.KN_PIERCE)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) =>
            d.Div = d.Div > 0 ? target.Size + 1 : -(target.Size + 1);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 10 * lv;

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) =>
            hitRate += hitRate * 5 * lv / 100;
    }

    public sealed class SpearStab() : SkillImpl(SkillIds.KN_SPEARSTAB)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) => d.Blewcount = 0;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                if (target.Id == SkillAttack.AreaTemp[1]) return;
                if (SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, SkillFlag.Animation) != 0)
                    Knockback.Blown(map, src, target, SkillAttack.AreaTemp[2], -1, BlownFlag.None);
                return;
            }
            int x = target.X, y = target.Y;
            var dir = target.X == src.X && target.Y == src.Y ? (int)target.Dir : SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
            SkillAttack.AreaTemp[1] = target.Id;
            SkillAttack.AreaTemp[2] = map.Data!.Skills.Get(SkillId)!.GetBlewCount(lv);
            // all the enemies between the caster and the target are hit, as well as the target
            if (SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, 0) != 0)
                Knockback.Blown(map, src, target, SkillAttack.AreaTemp[2], -1, BlownFlag.None);
            for (var i = 0; i < 4; i++)
            {
                var f = flag | SkillFlag.BctEnemy | 1;
                SkillAttack.ForEachInArea(map, x, y, x, y, src, f, t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f));
                x += PathSearchPort.DirX[dir];
                y += PathSearchPort.DirY[dir];
            }
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 20 * lv;
    }

    public sealed class SpearBoomerang() : WeaponSkillImpl(SkillIds.KN_SPEARBOOMERANG)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 50 * lv;
    }

    public sealed class BrandishSpear() : SkillImpl(SkillIds.KN_BRANDISHSPEAR)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var s = map.Data!.Skills.Get(SkillId)!;
            var f = flag | SkillFlag.BctEnemy;
            SkillAttack.ForEachInDir(map, src.X, src.Y, target.X, target.Y, s.GetSplash(lv), s.GetMaxCount(lv), 0, src, f,
                t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f));
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += -100 + 400 + 100 * lv + src.Status.Str * 3;
    }

    public sealed class CounterAttack() : SkillImpl(SkillIds.KN_AUTOCOUNTER)
    {
        private const int BfSkillMask = 0x0f00;

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) =>
            d.Flag = (d.Flag & ~BfSkillMask) | BfNormal;

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type >= 0) StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv));
            SkillTimers.Add(map, src, tick + 100, target.Id, 0, 0, SkillId, lv, (int)BattleFlagType.Weapon, flag);
        }

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate) =>
            hitRate += hitRate * 20 / 100;
    }

    public sealed class BowlingBash() : SkillImpl(SkillIds.KN_BOWLINGBASH)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Type == BlType.Pc && src.Status.Weapon == W2hSword)
            {
                if (d.MiscFlag >= 4) d.Div = 4;
                else if (d.MiscFlag >= 2) d.Div = 3;
            }
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 40 * lv;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var s = map.Data!.Skills.Get(SkillId)!;
            if ((flag & 1) != 0)
            {
                var count = SkillAttack.AreaTemp[0];
                SkillAttack.Attack(map, SkillAttack.TypeOf(s), src, src, target, SkillId, lv, tick, count > 0 ? SkillFlag.Animation | count : count);
                return;
            }
            var splash = s.GetSplash(lv);
            SkillAttack.AreaTemp[0] = SkillAttack.ForEachInRange(map, target, splash, src, SkillFlag.BctEnemy, null); // skill_area_sub_count
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, splash, src, f, t => UnitSkill.CastEndDamageId(map, src, t, SkillId, lv, tick, f));
        }
    }

    public sealed class ChargeAttack() : SkillImpl(SkillIds.KN_CHARGEATK)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var path = Combat.PathSearchLong(map.Cells, src.X, src.Y, target.X, target.Y);
            var dist = map.Data!.Skills.Get(SkillId)!.GetBlewCount(lv);
            var dir = target.X == src.X && target.Y == src.Y ? (int)target.Dir : SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
            // teleport to the target (not on WoE grounds)
            if (Knockback.CheckUnitMovePos(map, 5, src, target.X + PathSearchPort.DirX[dir], target.Y + PathSearchPort.DirY[dir], false, true))
                Knockback.Blown(map, src);
            // damage and knockback if the path to the target was a straight one
            if (!path) return;
            if (SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, dist) != 0)
            {
                if (map.World?.MapFlags.On(map.Name, MapFlags.Pvp) == true) dist += 2; // knockback is 4 on PvP maps
                Knockback.Blown(map, src, target, dist, dir, BlownFlag.None);
            }
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 600;
    }
}
