// Archer skills. Ported from rathena src/map/skills/archer/concentration.cpp, doublestrafe.cpp and
// arrowshower.cpp (commit 1c33058), GPL-3.0. AC_OWL / AC_VULTURE are passives (StatusCalcPort, WeaponAttack).
// Arrows are required and used up in Skills/Ammo.cs; Arrow Shower's knockback direction is Knockback.AttackBlow
// (skill.cpp:2641-2647); Improve Concentration reveals hidden traps (SkillUnits.RevealTraps).
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class ArcherSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new Concentration());
        add(new DoubleStrafe());
        add(new ArrowShower());
    }

    public sealed class Concentration() : SkillImpl(SkillIds.AC_CONCENTRATION)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart1(map, src, target, Sc.Concentrate, 100, lv, UnitSkill.Time(map, SkillId, lv)));
            SkillUnits.RevealTraps(map, splash, src.X, src.Y); // concentration.cpp:19
            // status_change_timer_sub(SC_CONCENTRATE): reveal hidden units around
            foreach (var u in map.UnitsInRange(src.X, src.Y, splash))
                if (u != src && Combat.CheckDistance(src, u, splash) && StatusChange.IsHiding(u))
                {
                    StatusChange.End(map, u, Sc.Hiding);
                    StatusChange.End(map, u, Sc.Cloaking);
                }
        }
    }

    public sealed class DoubleStrafe() : WeaponSkillImpl(SkillIds.AC_DOUBLE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 10 * (lv - 1);
    }

    public sealed class ArrowShower() : SplashSkillImpl(SkillIds.AC_SHOWER)
    {
        // arrowshower.cpp:19-23: the shot ends the caster's Camouflage
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            StatusChange.End(map, src, RangerSc.Camouflage);
            base.CastEndPos2(map, src, x, y, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 50 + 10 * lv; // RENEWAL
    }
}
