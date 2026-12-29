// Mage skills. Ported from rathena src/map/skills/mage/sight.cpp, napalmbeat.cpp, safetywall.cpp, soulstrike.cpp,
// coldbolt.cpp, frostdiver.cpp, stonecurse.cpp, fireball.cpp, firewall.cpp, firebolt.cpp, lightningbolt.cpp and
// thunderstorm.cpp (commit 1c33058), GPL-3.0. MG_SRECOVERY is natural SP regen (Status/NaturalHeal.cs).
// The bolts' calculateSkillRatio / modifyDamageData (coldbolt.cpp, firebolt.cpp, lightningbolt.cpp 12-40): x5 under the
// fourth-job technic options, the SC_SPELLFIST ratio and one weapon-like hit when Spell Fist casts them (BF_SHORT);
// Stone Curse adds SC_PETROLOGY_OPTION val3 to its rate (stonecurse.cpp:28-31).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;

namespace RoServer.Core.Skills;

public static class MageSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new Sight());
        add(new NapalmBeat());
        add(new GroundUnit(SkillIds.MG_SAFETYWALL));
        add(new SoulStrike());
        add(new Bolt(SkillIds.MG_COLDBOLT));
        add(new Bolt(SkillIds.MG_FIREBOLT));
        add(new Bolt(SkillIds.MG_LIGHTNINGBOLT));
        add(new FrostDiver());
        add(new StoneCurse());
        add(new FireBall());
        add(new FireWall());
        add(new ThunderStorm());
    }

    public sealed class Sight() : SkillImpl(SkillIds.MG_SIGHT)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv,
                StatusChange.ScStart2(map, src, target, Sc.Sight, 100, lv, SkillId, UnitSkill.Time(map, SkillId, lv)));
    }

    public sealed class NapalmBeat() : SplashSkillImpl(SkillIds.MG_NAPALMBEAT)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += -30 + 10 * lv;
    }

    /// <summary>MG_SAFETYWALL / AL_PNEUMA / MG_THUNDERSTORM: castendPos2 places the unit.</summary>
    public class GroundUnit(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    public sealed class SoulStrike() : SkillImpl(SkillIds.MG_SOULSTRIKE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (src.Unit.Map?.Data is { } data && StatusChange.IsUndead(target.Race, target.DefElement, data.Battle))
                ratio += 5 * lv;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
    }

    /// <summary>MG_COLDBOLT / MG_FIREBOLT / MG_LIGHTNINGBOLT: 100% MATK per hit, one hit per level.</summary>
    // Ported from rathena src/map/skills/mage/coldbolt.cpp, firebolt.cpp, lightningbolt.cpp 12-40 (commit 1c33058), GPL-3.0
    public sealed class Bolt(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);

        /// <summary>The technic option of the bolt's element.</summary>
        private int TechnicOption => SkillId switch
        {
            SkillIds.MG_FIREBOLT => ElementalMasterSpiritSc.FlameTechnicOption,
            SkillIds.MG_COLDBOLT => ElementalMasterSpiritSc.ColdForceOption,
            _ => ElementalMasterSpiritSc.GraceBreezeOption,
        };

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (src.Unit?.Sc is not { Empty: false } sc) return;
            if (sc.Has(TechnicOption)) ratio *= 5;
            // val3 = used bolt level, val1 = used spellfist level
            if (sc.Get(SorcererSc.SpellFist) is { } sf && (mflag & BfShort) != 0)
                ratio += sf.Val3 * 100 + (sf.Val1 * 50 - 50) - 100;
        }

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (src.Unit?.Sc.Has(SorcererSc.SpellFist) != true || (d.MiscFlag & BfShort) == 0) return;
            d.Div = 1; // ad mods, to make it work similar to regular hits
            d.Flag = BfWeapon | BfShort;
        }
    }

    public sealed class FrostDiver() : SkillImpl(SkillIds.MG_FROSTDIVER)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 10 * lv;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (!StatusChange.ScStart1(map, src, target, Sc.Freeze, Math.Min(lv * 3 + 35, lv + 60), lv, UnitSkill.Time2(map, SkillId, lv))
                && src is Player sd)
                UnitSkill.Fail(sd, SkillId);
        }
    }

    public sealed class StoneCurse() : SkillImpl(SkillIds.MG_STONECURSE)
    {
        [ThreadStatic] private static bool _noConsume;

        public override bool SkipConsume(Unit src) => _noConsume;

        // Ported from rathena src/map/skills/mage/stonecurse.cpp:13-46 (commit 1c33058), GPL-3.0
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _noConsume = false;
            var sd = src as Player;
            if (target is Mob m && (m.Mode & MobMode.StatusImmune) != 0)
            {
                if (sd is not null) UnitSkill.Fail(sd, SkillId);
                return;
            }
            var brate = sd?.Sc.Get(ElementalSc.PetrologyOption)?.Val3 ?? 0; // stonecurse.cpp:28-31
            if (StatusChange.StartStoneWait(map, src, target, lv * 4 + 20 + brate, lv, src.Id, UnitSkill.Time2(map, SkillId, lv), UnitSkill.Time(map, SkillId, lv))
                || sd is null)
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
            else
            {
                UnitSkill.Fail(sd, SkillId);
                if (lv > 5) _noConsume = true; // level 6-10 doesn't consume a red gem if it fails (SKILL_NOCONSUME_REQ)
            }
        }
    }

    public sealed class FireBall() : SplashSkillImpl(SkillIds.MG_FIREBALL)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += 40 + 20 * lv; // RENEWAL
            if (mflag == 2) ratio = ratio * 3 / 4; // enemies at the edge of the area take 75%
        }

        protected override long SplashDamage(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player && map.Find(SkillAttack.AreaTemp[1]) is { } orig) flag |= Combat.Distance(orig, target);
            return base.SplashDamage(map, src, target, lv, tick, flag);
        }
    }

    public sealed class FireWall() : SkillImpl(SkillIds.MG_FIREWALL)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio -= 50;

        // Ported from rathena src/map/skills/mage/firewall.cpp:25-31 (commit 1c33058), GPL-3.0
        /// <summary>A target of fire element or an undead is not knocked back: it stands in the wall.</summary>
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (target.DefElement == 3 /* ELE_FIRE */ || Status.StatusChange.IsUndead(target.Race, target.DefElement, target.Unit?.Map?.Data?.Battle ?? new BattleConfig()))
                d.Blewcount = 0;
        }
    }

    public sealed class ThunderStorm() : SkillImpl(SkillIds.MG_THUNDERSTORM)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
        // RENEWAL: no ratio change
    }
}
