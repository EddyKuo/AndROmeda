// Assassin skills. Ported from rathena src/map/skills/thief/cloaking.cpp, enchantpoison.cpp, grimtooth.cpp,
// sonicblow.cpp, throwvenomknife.cpp, venomdust.cpp, venomsplasher.cpp and skill_factory_thief.cpp (AS_POISONREACT),
// skill_check_cloaking (src/map/skill.cpp:11507-11538) and the AS_CLOAKING case of skill_check_condition_castbegin
// (skill.cpp:8380-8391) (commit 1c33058), GPL-3.0.
// Coverage (all 12 AS_ skills, plus AS_SONICACCEL and AS_VENOMKNIFE):
//   AS_CLOAKING (SC_CLOAKING: walk speed, SP drain, wall check on each step and on each walk request),
//   AS_SONICBLOW (+ Sonic Acceleration hit and damage), AS_GRIMTOOTH, AS_ENCHANTPOISON (SC_ENCPOISON: poison element
//   and poison chance of normal attacks), AS_POISONREACT (SC_POISONREACT: Combat.BattleWeaponAttack), AS_VENOMDUST
//   (unit in SkillUnits.cs), AS_SPLASHER (SC_SPLASHER countdown, then the splash), AS_VENOMKNIFE;
//   passives AS_KATAR (WeaponAttack.cs), AS_RIGHT / AS_LEFT (WeaponAttack.LeftRightHands).
// The Assassin link (SC_SPIRIT SL_ASSASIN): Sonic Blow's stun chance here, its damage in Battle/WeaponAttack.cs, its delay in
// UnitSkill.DelayFix. Cloaking Exceed and Shadow Form are Guillotine Cross / Shadow Chaser skills (their own files);
// skill_check_cloaking has no variant for them. Left out: TF_MISS walk speed for Assassins (status_calc_speed has no
// player there).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class AssassinSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new Cloaking());
        add(new EnchantPoison());
        add(new Grimtooth());
        add(new StatusSkillImpl(SkillIds.AS_POISONREACT));
        add(new SonicBlow());
        add(new VenomSplasher());
        add(new VenomDust());
        add(new ThrowVenomKnife());
    }

    private static readonly int[] WallDx = [0, 1, 0, -1, -1, 1, 1, -1], WallDy = [-1, 0, 1, 0, -1, -1, 1, 1];

    /// <summary>skill_check_cloaking: is there a wall next to the unit; with an entry, end or update Cloaking.</summary>
    public static bool CheckCloaking(MapInstance map, Unit bl, StatusChangeEntry? sce)
    {
        var wall = true;
        var bc = map.Data!.Battle;
        if ((bl is Player && (bc.Get("player_cloak_check_type", 1) & 1) != 0)
            || (bl is not Player && (bc.Get("monster_cloak_check_type", 4) & 1) != 0))
        {
            var i = 0;
            while (i < 8 && map.Cells.Walkable(bl.X + WallDx[i], bl.Y + WallDy[i])) i++;
            if (i == 8) wall = false;
        }
        if (sce is not null)
        {
            if (!wall)
            {
                if (sce.Val1 < 3) StatusChange.End(map, bl, Sc.Cloaking); // end cloaking
                else if ((sce.Val4 & 1) != 0) { sce.Val4 &= ~1; StatusChange.Recalc(map, bl); } // remove the wall bonus
            }
            else if ((sce.Val4 & 1) == 0) { sce.Val4 |= 1; StatusChange.Recalc(map, bl); } // add the wall speed bonus
        }
        return wall;
    }

    /// <summary>map_moveblock (map.cpp:587-588): a low level Cloaking ends when it steps away from the walls.</summary>
    public static void OnMoved(MapInstance map, Unit bl)
    {
        if (bl.Sc.Get(Sc.Cloaking) is { Val1: < 3 } && !CheckCloaking(map, bl, null)) StatusChange.End(map, bl, Sc.Cloaking);
    }

    public sealed class Cloaking() : SkillImpl(SkillIds.AS_CLOAKING)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            // check for walls (skill.cpp:8380-8391)
            if (lv < 3 && (map.Data!.Battle.Get("player_cloak_check_type", 1) & 1) != 0)
            {
                var dir = 0;
                while (dir < 8 && map.Cells.Walkable(p.X + PathSearchPort.DirX[dir], p.Y + PathSearchPort.DirY[dir])) dir++;
                if (dir == 8) { UnitSkill.Fail(p, SkillId); return false; }
            }
            return true;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)!.Sc;
            if (target.Sc.Has(type))
            {
                if (StatusChange.End(map, target, type)) UnitSkill.NoDamage(map, src, target, SkillId, -1);
                else if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            if (StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)))
                UnitSkill.NoDamage(map, src, target, SkillId, -1);
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId, SkillFail.Level);
        }
    }

    public sealed class EnchantPoison() : SkillImpl(SkillIds.AS_ENCHANTPOISON)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)!.Sc;
            if (StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)))
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
            else
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv, false);
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
            }
        }
    }

    public sealed class Grimtooth() : SplashSkillImpl(SkillIds.AS_GRIMTOOTH)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 20 * lv;

        // a fake packet will be sent for the first target to be hit
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            base.CastEndDamageId(map, src, target, lv, tick, flag | SkillFlag.Preamble);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (target is Mob m && (m.Mode & MobMode.StatusImmune) == 0)
                StatusChange.ScStart1(map, src, target, Sc.Quagmire, 100, 0, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    public sealed class SonicBlow() : WeaponSkillImpl(SkillIds.AS_SONICBLOW)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            // RENEWAL
            ratio += 100 + 100 * lv;
            if (target.Unit is { } t && Combat.Hp(t) < Combat.MaxHp(t) / 2) ratio += ratio / 2;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, AssassinLinked(map, src, target) ? 4 * lv + 20 : 2 * lv + 10, lv,
                UnitSkill.Time2(map, SkillId, lv)); // the link doubles the stun chance outside GvG / BG (sonicblow.cpp:30-36)

        private static bool AssassinLinked(MapInstance map, Unit src, Unit target) =>
            SoulLinkerSkills.HasSpirit(src, SoulLinkerSkills.SL_ASSASIN)
            && !(map.World is { } w && (WoeBattle.FlagGvg2(w, target.Map?.Name ?? map.Name) || w.MapFlags.On(target.Map?.Name ?? map.Name, MapFlags.Battleground)));

        public override void ModifyHitRate(BattleUnit src, BattleUnit target, int lv, ref int hitRate)
        {
            if (src.Player is { } sd && SkillTree.Check(sd, SkillIds.AS_SONICACCEL) > 0) hitRate += hitRate * 90 / 100; // RENEWAL
        }
    }

    public sealed class ThrowVenomKnife() : WeaponSkillImpl(SkillIds.AS_VENOMKNIFE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 400; // RENEWAL

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart2(map, src, target, Sc.Poison, 100, lv, src.Id, UnitSkill.Time2(map, SkillId, lv));
    }

    public sealed class VenomDust() : SkillImpl(SkillIds.AS_VENOMDUST)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    public sealed class VenomSplasher() : SplashSkillImpl(SkillIds.AS_SPLASHER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 400 + 100 * lv; // RENEWAL
            if (src.Player is { } sd) ratio += 20 * SkillTree.Check(sd, SkillIds.AS_POISONREACT);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            // Renewal dropped the 3/4 HP requirement
            if (target is Mob m && (m.Mode & MobMode.StatusImmune) != 0)
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return;
            }
            var type = map.Data!.Skills.Get(SkillId)!.Sc;
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart4(map, src, target, type, 100, lv, SkillId, src.Id, (int)UnitSkill.Time(map, SkillId, lv), 1000));
        }

        // Venom Splasher uses a different range for searching than for splashing
        protected override int SearchSize(SkillData sk, int lv) => 1;

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart2(map, src, target, Sc.Poison, 100, lv, src.Id, UnitSkill.Time2(map, SkillId, lv));
    }
}
