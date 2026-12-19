// Shinkiro / Shiranui (SS_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/ninja/skill_factory_ninja.cpp:172-213 (which class each SS_ skill uses);
//   ninja/meltaway.cpp, infiltrate.cpp, nightmareerasion.cpp, mirage.cpp, shadowhunting.cpp, shadowdance.cpp,
//     shadowflash.cpp, huumashurikengrasp.cpp, huumashurikenconstruct.cpp, kunaidistortion.cpp, kunairotation.cpp,
//     kunairefraction.cpp, redflamecannon.cpp, coldbloodedcannon.cpp, thunderingcannon.cpp, goldendragoncannon.cpp,
//     darkeningcannon.cpp, shadownightmare.cpp, kunainightmare.cpp, darkdragonnightmare.cpp, fourcolorscharm.cpp
//     (ratios, splash, SC_NIGHTMARE, the charm bonuses of the four cannons, modifyElement);
//   src/map/skill.cpp:4108-4160 (skill_mirage_cast: every SS_SHINKIROU clone of the caster repeats Kunai Distortion,
//     Shadow Dance and Darkening Cannon with SKILL_ALTDMG_FLAG), 6819-6820 (UNT_FUUMASHOUAKU / UNT_KUNAIKAITEN hit with
//     skill_attack), 8934-8939 (SS_FOUR_CHARM needs a full set of charms), 10948-10958 (skill_attack_area: Huuma
//     Shuriken - Construct sets off a Huuma Shuriken - Grasp unit in its path), 11174-11177 (skill_detonator: Kunai
//     Refraction turns the caster's Kunai Distortion units into Kunai Refraction units), 496-503
//     (skill_pos_maxcount_check: at most ActiveInstance clones);
//   src/map/battle.cpp:1828-1830 (SC_SHADOW_CLOCK: weapon and magic damage taken -15%), 2694-2696 (Kunai Rotation,
//     Kunai Refraction and Kunai Nightmare are BF_LONG), 2710 (Infiltrate is BF_SHORT), 2952-2953 (is_skill_using_arrow:
//     Kunai Refraction and Kunai Rotation use the ammo; WeaponAttack.cs ports only the skill_id 0 case, so not here);
//   src/map/status.cpp:8194-8196 (SC_SHADOW_CLOCK speed +50%).
// The spirit charms are SpiritCharms in NinjaSkills.cs (made by the KO_ charm skills in KagerouOboroSkills.cs).
// Infiltrate moves the caster's clones next to the caster (infiltrate.cpp:61-79, skill_shimiru_check_cell skill.cpp:4160-4172,
// SkillUnits.MoveGroup). The clones' own effect packets are sent from the caster.
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;

namespace RoServer.Core.Skills;

/// <summary>Shinkiro / Shiranui status change ids (enum sc_type at commit 1c33058).</summary>
public static class ShinkiroSc
{
    public const int ShadowClock = 1021, ShinkirouCall = 1022, Nightmare = 1023, FireCharmPower = 1040, WaterCharmPower = 1041,
        WindCharmPower = 1042, GroundCharmPower = 1043;
}

public static class ShinkiroSkills
{
    public const int SS_TOKEDASU = 5476, SS_SHIMIRU = 5477, SS_AKUMUKESU = 5478, SS_SHINKIROU = 5479, SS_KAGEGARI = 5480,
        SS_KAGENOMAI = 5481, SS_KAGEGISSEN = 5482, SS_FUUMASHOUAKU = 5483, SS_FUUMAKOUCHIKU = 5484, SS_KUNAIWAIKYOKU = 5485,
        SS_KUNAIKAITEN = 5486, SS_KUNAIKUSSETSU = 5487, SS_SEKIENHOU = 5488, SS_REIKETSUHOU = 5489, SS_RAIDENPOU = 5490,
        SS_KINRYUUHOU = 5491, SS_ANTENPOU = 5492, SS_KAGEAKUMU = 5493, SS_HITOUAKUMU = 5494, SS_ANKOKURYUUAKUMU = 5495,
        SS_FOUR_CHARM = 5499;

    private const int AltDmg = 0x10;

    public static void Register(Action<SkillImpl> add)
    {
        add(new MeltAway());
        add(new Infiltrate());
        add(new NightmareErasion());
        add(new Mirage());
        add(new ShadowHunting());
        add(new ShadowDance());
        add(new ShadowFlash());
        add(new HuumaShurikenGrasp());
        add(new HuumaShurikenConstruct());
        add(new KunaiDistortion());
        add(new KunaiRotation());
        add(new KunaiRefraction());
        add(new Cannon(SS_SEKIENHOU, 600, 1100, 70, ShinkiroSc.FireCharmPower, 8500));
        add(new Cannon(SS_RAIDENPOU, 600, 1100, 70, ShinkiroSc.WindCharmPower, 8500));
        add(new Cannon(SS_KINRYUUHOU, 800, 1500, 15, ShinkiroSc.GroundCharmPower, 5500));
        add(new ColdBloodedCannon());
        add(new DarkeningCannon());
        add(new Nightmare(SS_KAGEAKUMU));
        add(new Nightmare(SS_HITOUAKUMU));
        add(new DarkDragonNightmare());
        add(new FourColorsCharm());
    }

    private static int Lv(BattleUnit u, int skillId) => u.Player is { } sd ? SkillTree.Check(sd, skillId) : 0;
    private static void LvlDmod(BattleUnit src, ref int ratio) => RangerSkills.LvlDmod(src, ref ratio, 100);
    private static int Splash(MapInstance map, int skillId, int lv) => map.Data!.Skills.Get(skillId)!.GetSplash(lv);

    // ---- shared hooks (ExpandedJobHooks calls these) ----

    /// <summary>modifyElement: the Huuma Shuriken skills take the ammo element; -1 = no change.</summary>
    public static int Element(Unit? src, int skillId) =>
        skillId is SS_FUUMASHOUAKU or SS_FUUMAKOUCHIKU && src is Player sd ? sd.Status.Bonus.ArrowEle : -1;

    /// <summary>modifyElement of the magic skills (darkdragonnightmare.cpp): the second hit is fire.</summary>
    public static int MagicElement(int skillId, int mflag, int ele) => skillId == SS_ANKOKURYUUAKUMU && (mflag & AltDmg) != 0 ? EleFire : ele;

    /// <summary>battle_range_type (battle.cpp:2694-2696, 2710): true = BF_LONG, false = BF_SHORT, null = not decided here.</summary>
    public static bool? LongRange(int skillId) => skillId switch
    {
        SS_KUNAIKAITEN or SS_KUNAIKUSSETSU or SS_HITOUAKUMU => true,
        SS_SHIMIRU => false,
        _ => null,
    };

    /// <summary>battle_calc_damage on the target (battle.cpp:1828-1830): SC_SHADOW_CLOCK takes 15% off.</summary>
    public static long TargetDamage(Unit target, long damage, int flag) =>
        (flag & (BfWeapon | BfMagic)) != 0 && target.Sc.Has(ShinkiroSc.ShadowClock) ? damage * 85 / 100 : damage;

    /// <summary>status_calc_speed haste (status.cpp:8194-8196).</summary>
    public static int Haste(StatusChanges sc) => sc.Has(ShinkiroSc.ShadowClock) ? 50 : 0;

    /// <summary>skill_unit_onplace_timer (skill.cpp:6819-6820): UNT_FUUMASHOUAKU, UNT_KUNAIKAITEN.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId is not (SS_FUUMASHOUAKU or SS_KUNAIKAITEN)) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, BattleFlagType.Weapon, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    /// <summary>The caster's SS_SHINKIROU clones (ud->skillunits filtered on the skill).</summary>
    public static IEnumerable<(SkillUnitGroup Group, SkillUnitCell Cell)> Clones(MapInstance map, Unit src) =>
        SkillUnits.Groups(map).Where(g => g.SrcId == src.Id && g.SkillId == SS_SHINKIROU)
            .SelectMany(g => g.Units.Where(c => c.Alive).Take(1).Select(c => (g, c))).ToList();

    /// <summary>skill_mirage_cast (skill.cpp:4108-4160): each clone repeats the skill with SKILL_ALTDMG_FLAG.</summary>
    public static bool MirageCast(MapInstance map, Unit src, int skillId, int lv, int x, int y, long tick, int flag)
    {
        if (src is not Player || (flag & 1) != 0) return false;
        var data = map.Data!;
        foreach (var (_, su) in Clones(map, src))
        {
            switch (skillId)
            {
                case SS_KUNAIWAIKYOKU:
                {
                    if (Combat.Distance(x - su.X, y - su.Y) > SkillTree.Range2(src, data.Skills.Get(skillId)!, lv, data)) continue;
                    UnitSkill.PosEffect(map, src, skillId, lv, x, y, tick);
                    var range = Splash(map, skillId, lv);
                    var f = flag | SkillFlag.BctEnemy | AltDmg | 1;
                    SkillAttack.ForEachInArea(map, x - range, y - range, x + range, y + range, src, f,
                        bl => UnitSkill.CastEndDamageId(map, src, bl, skillId, lv, tick, f));
                    break;
                }
                case SS_KAGENOMAI or SS_ANTENPOU:
                {
                    UnitSkill.PosEffect(map, src, skillId, lv, su.X, su.Y, tick); // clif_skill_nodamage from the clone
                    var range = Splash(map, skillId, lv);
                    var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | SkillFlag.Animation | AltDmg | 1;
                    SkillAttack.ForEachInArea(map, su.X - range, su.Y - range, su.X + range, su.Y + range, src, f,
                        bl => UnitSkill.CastEndDamageId(map, src, bl, skillId, lv, tick, f));
                    break;
                }
            }
        }
        return true;
    }

    // ---- skills ----

    /// <summary>The area hit of the ground skills: skill_castend_damage_id with BCT_ENEMY | 1 on every char.</summary>
    private static void AreaHit(MapInstance map, Unit src, int skillId, int lv, int x, int y, int size, long tick, int flag)
    {
        var f = flag | SkillFlag.BctEnemy | 1;
        SkillAttack.ForEachInArea(map, x - size, y - size, x + size, y + size, src, f,
            bl => UnitSkill.CastEndDamageId(map, src, bl, skillId, lv, tick, f));
    }

    /// <summary>The self-centred splash: clif_skill_nodamage, then skill_castend_damage_id on everyone around.</summary>
    private static void SplashAround(MapInstance map, Unit src, Unit target, int skillId, int lv, long tick, int flag)
    {
        UnitSkill.NoDamage(map, src, target, skillId, lv);
        var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
        SkillAttack.ForEachInRange(map, target, Splash(map, skillId, lv), src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, skillId, lv, tick, f));
    }

    /// <summary>A skill whose damage step is skill_attack with the database type when flag & 1.</summary>
    public abstract class FlagHit(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0) SkillAttack.Attack(map, SkillAttack.TypeOf(map.Data!.Skills.Get(SkillId)!), src, src, target, SkillId, lv, tick, flag);
        }

        protected void StartSc2(MapInstance map, Unit src, Unit target, int lv) =>
            StatusChange.ScStart1(map, src, target, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    /// <summary>SS_TOKEDASU (meltaway.cpp): a ground splash, SC_SHADOW_CLOCK, and the caster slides towards the spot.</summary>
    public sealed class MeltAway() : FlagHit(SS_TOKEDASU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 700 * lv;
            ratio += 5 * src.Status.Con;
            LvlDmod(src, ref ratio);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            AreaHit(map, src, SkillId, lv, x, y, Splash(map, SkillId, lv), tick, flag);
            StartSc2(map, src, src, lv);
            var dir = src.X == x && src.Y == y ? (int)src.Dir : SkillUnits.CalcDir(src.X, src.Y, x, y);
            src.Dir = (Dir)dir; // unit_setdir
            Knockback.Blown(map, src, src, map.Data!.Skills.Get(SkillId)!.GetBlewCount(lv), dir, BlownFlag.IgnoreNoKnockback | BlownFlag.DontSendPacket);
            Knockback.Blown(map, src); // clif_blown
        }
    }

    /// <summary>SS_SHIMIRU (infiltrate.cpp): jump next to the target, hit it and gain SC_SHADOW_CLOCK.</summary>
    public sealed class Infiltrate() : SkillImpl(SS_SHIMIRU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 700 * lv;
            ratio += 5 * src.Status.Con;
            LvlDmod(src, ref ratio);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src.X != target.X || src.Y != target.Y)
            {
                var dir = SkillUnits.CalcDir(src.X, src.Y, target.X, target.Y);
                // the cell behind the target as seen from the caster (DIR_NORTH 0, DIR_WEST 2, DIR_SOUTH 4, DIR_EAST 6)
                var dx = dir is > 0 and < 4 ? -1 : dir > 4 ? 1 : 0;
                var dy = dir is > 2 and < 6 ? -1 : dir == 1 || dir < 2 ? 1 : 0;
                if (SkillAttack.CheckTarget(src, target, SkillFlag.BctEnemy) && Knockback.MovePos(map, src, target.X + dx, target.Y + dy, true, true))
                {
                    target.Dir = (Dir)(dir < 4 ? dir + 4 : dir - 4);
                    Knockback.Blown(map, src); // clif_blown
                }
                else
                {
                    if (src is Player sd) UnitSkill.Fail(sd, SkillId, (SkillFail)111); // USESKILL_FAIL_TARGET_SHADOW_SPACE
                    return;
                }
            }
            MoveClones(map, src);
            SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
            StatusChange.ScStart1(map, src, src, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, UnitSkill.Time2(map, SkillId, lv));
        }

        /// <summary>
        /// infiltrate.cpp:61-79: for each of the caster's unit groups, aim its first cell at the caster's cell and shift by
        /// rnd()%3-1 per axis (at most 1000 times) until skill_shimiru_check_cell finds the cell free of characters and other
        /// clones; only SS_SHINKIROU groups are then moved (the others still use up the random numbers). A cell off the map
        /// counts as taken here (rathena would move the clone there).
        /// </summary>
        public static void MoveClones(MapInstance map, Unit src)
        {
            foreach (var g in SkillUnits.Groups(map).Where(g => g.SrcId == src.Id).ToList())
            {
                if (g.Units.Count == 0) continue;
                var su = g.Units[0];
                int dx = src.X - su.X, dy = src.Y - su.Y;
                for (var count = 0; count < 1000; count++)
                {
                    if (!Taken(map, su.X + dx, su.Y + dy)) break;
                    dx += map.Random.Next(3) - 1;
                    dy += map.Random.Next(3) - 1;
                }
                if (g.SkillId == SS_SHINKIROU) SkillUnits.MoveGroup(map, g, dx, dy);
            }
        }

        /// <summary>skill_shimiru_check_cell over BL_CHAR|BL_SKILL: a character or an SS_SHINKIROU unit on the cell.</summary>
        private static bool Taken(MapInstance map, int x, int y)
        {
            if (!map.Cells.InBounds(x, y)) return true;
            if (map.UnitsInRange(x, y, 0).Any(u => u.X == x && u.Y == y && u is Player or Mob or Companion)) return true;
            return SkillUnits.FindOnCell(map, x, y, SS_SHINKIROU) is not null;
        }
    }

    /// <summary>SS_AKUMUKESU (nightmareerasion.cpp): ends SC_NIGHTMARE on the enemies around.</summary>
    public sealed class NightmareErasion() : SkillImpl(SS_AKUMUKESU)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                StatusChange.End(map, target, ShinkiroSc.Nightmare);
                return;
            }
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
            SkillAttack.ForEachInRange(map, target, Splash(map, SkillId, lv), src, f, bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f));
        }
    }

    /// <summary>SS_SHINKIROU (mirage.cpp): SC_SHINKIROU_CALL and a clone unit; at most ActiveInstance clones (skill.cpp:496-503).</summary>
    public sealed class Mirage() : SkillImpl(SS_SHINKIROU)
    {
        public override bool CheckCastEndPos(MapInstance map, Player p, int x, int y, int lv)
        {
            var max = map.Data!.Skills.Get(SkillId)!.GetMaxCount(lv);
            if ((map.Data.Battle.Get("land_skill_limit", 9) & 1) == 0 || max <= 0 || Clones(map, p).Count() < max) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
            StatusChange.ScStart1(map, src, src, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, UnitSkill.Time(map, SkillId, lv));
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
        }
    }

    /// <summary>SS_KAGEGARI (shadowhunting.cpp): a ground splash that leaves SC_NIGHTMARE.</summary>
    public sealed class ShadowHunting() : FlagHit(SS_KAGEGARI)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 600 + 900 * lv;
            ratio += Lv(src, SS_KAGEGISSEN) * 5 * lv;
            ratio += 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StartSc2(map, src, target, lv);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            AreaHit(map, src, SkillId, lv, x, y, Splash(map, SkillId, lv), tick, flag);
    }

    /// <summary>SS_KAGENOMAI (shadowdance.cpp): a self-centred splash the clones repeat.</summary>
    public sealed class ShadowDance() : FlagHit(SS_KAGENOMAI)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 750 + 900 * lv;
            ratio += Lv(src, SS_KAGEGARI) * 70 * lv;
            ratio += 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
            if ((mflag & AltDmg) != 0) ratio = ratio * 3 / 10;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            MirageCast(map, src, SkillId, lv, 0, 0, tick, flag | SkillFlag.BctWos);
            SplashAround(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>SS_KAGEGISSEN (shadowflash.cpp): SkillImplRecursiveDamageSplash.</summary>
    public sealed class ShadowFlash() : SplashSkillImpl(SS_KAGEGISSEN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1500 + 950 * lv;
            ratio += Lv(src, SS_KAGENOMAI) * 150 * lv;
            ratio += 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
            if ((mflag & AltDmg) != 0) ratio = ratio * 3 / 10;
        }
    }

    /// <summary>SS_FUUMASHOUAKU (huumashurikengrasp.cpp): a unit that hits and leaves SC_NIGHTMARE.</summary>
    public sealed class HuumaShurikenGrasp() : SkillImpl(SS_FUUMASHOUAKU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 850 + 350 * lv;
            ratio += Lv(src, SS_FUUMAKOUCHIKU) * 5 * lv;
            ratio += 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, UnitSkill.Time2(map, SkillId, lv));

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick); // the ammo goes at once (flag 0)
    }

    /// <summary>SS_FUUMAKOUCHIKU (huumashurikenconstruct.cpp): a line to the spot; Grasp units in it burst (skill.cpp:10948-10958).</summary>
    public sealed class HuumaShurikenConstruct() : WeaponSkillImpl(SS_FUUMAKOUCHIKU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 900 + 1750 * lv;
            if ((mflag & AltDmg) != 0) ratio += 200;
            ratio += Lv(src, SS_FUUMASHOUAKU) * 100 * lv;
            ratio += 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            var splash = sk.GetSplash(lv);
            var length = sk.GetMaxCount(lv);
            SkillAttack.AreaTemp[1] = 0;
            SkillAttack.ForEachInDir(map, src.X, src.Y, x, y, splash, length, 0, src, SkillFlag.BctEnemy,
                t => SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, t, SkillId, lv, tick, flag)); // skill_attack_area
            foreach (var g in SkillUnits.Groups(map).Where(g => g.SkillId == SS_FUUMASHOUAKU).ToList())
                foreach (var u in g.Units.Where(u => u.Alive && InDir(map, src.X, src.Y, x, y, splash, length, u.X, u.Y)).ToList())
                {
                    var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | AltDmg | 1;
                    SkillAttack.ForEachInArea(map, u.X - splash, u.Y - splash, u.X + splash, u.Y + splash, src, f,
                        bl => UnitSkill.CastEndDamageId(map, src, bl, SkillId, lv, tick, f));
                    SkillUnits.DelUnit(map, g, u);
                }
        }
    }

    /// <summary>The band of map_foreachindir (map.cpp:1453-1585) for one cell, the way SkillAttack.ForEachInDir picks units.</summary>
    private static bool InDir(MapInstance map, int x0, int y0, int x1, int y1, int range, int length, int x, int y)
    {
        var dir = SkillUnits.CalcDirXy(x0, y0, x1, y1, 6);
        var dx = PathSearchPort.DirX[dir];
        var dy = PathSearchPort.DirY[dir];
        if (range < 0 || length < 1) return false;
        var diagonal = dir % 2 == 1;
        int mx0 = x0, my0 = y0, mx1 = x0 + dx * (length - 1), my1 = y0 + dy * (length - 1);
        if (mx0 > mx1) (mx0, mx1) = (mx1, mx0);
        if (my0 > my1) (my0, my1) = (my1, my0);
        var side = (dir + 2) % 8;
        mx0 -= Math.Abs(range * PathSearchPort.DirX[side]);
        my0 -= Math.Abs(range * PathSearchPort.DirY[side]);
        mx1 += Math.Abs(range * PathSearchPort.DirX[side]);
        my1 += Math.Abs(range * PathSearchPort.DirY[side]);
        if (x < mx0 || x > mx1 || y < my0 || y > my1) return false;
        if (diagonal)
        {
            var rx = (x - x0) * dx;
            var ry = (y - y0) * dy;
            if (rx + ry < 0 || rx + ry > 2 * (length - 1)) return false;
            if (Math.Abs(rx - ry) > 2 * range) return false;
        }
        return Combat.PathSearchLong(map.Cells, x0, y0, x, y);
    }

    /// <summary>SS_KUNAIWAIKYOKU (kunaidistortion.cpp): a ground splash the clones repeat, and a unit for Kunai Refraction.</summary>
    public sealed class KunaiDistortion() : FlagHit(SS_KUNAIWAIKYOKU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 300 + 600 * lv;
            ratio += Lv(src, SS_KUNAIKUSSETSU) * 10 * lv;
            ratio += 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
            if ((mflag & AltDmg) != 0) ratio = ratio * 3 / 10;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StartSc2(map, src, target, lv);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            MirageCast(map, src, SkillId, lv, x, y, tick, flag | SkillFlag.BctWos);
            AreaHit(map, src, SkillId, lv, x, y, Splash(map, SkillId, lv), tick, flag);
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, SkillUnits.UnitNoConsumeAmmo); // kunaidistortion.cpp:41
        }
    }

    /// <summary>SS_KUNAIKAITEN (kunairotation.cpp): SC_SHADOW_CLOCK and two units, Rotation (hits) and Distortion.</summary>
    public sealed class KunaiRotation() : SkillImpl(SS_KUNAIKAITEN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1000 + 1350 * lv;
            ratio += Lv(src, SS_KUNAIWAIKYOKU) * 100 * lv;
            ratio += 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            StatusChange.ScStart1(map, src, src, map.Data!.Skills.Get(SkillId)!.Sc, 100, lv, UnitSkill.Time2(map, SkillId, lv));
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, SkillUnits.UnitNoConsumeAmmo); // kunairotation.cpp:26-27
            SkillUnits.Place(map, src, SS_KUNAIWAIKYOKU, lv, x, y, tick, SkillUnits.UnitNoConsumeAmmo);
        }
    }

    /// <summary>SS_KUNAIKUSSETSU (kunairefraction.cpp, skill.cpp:11174-11177): the caster's Distortion units turn into
    /// Refraction units (a Dummyskill unit that hits) at the level of this cast.</summary>
    public sealed class KunaiRefraction() : SkillImpl(SS_KUNAIKUSSETSU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 300 + 450 * lv;
            ratio += Lv(src, SS_KUNAIKAITEN) * 10 * lv;
            ratio += 5 * src.Status.Pow;
            LvlDmod(src, ref ratio);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            // map_foreachinallrange(skill_detonator, src, splash, BL_SKILL, src, skill_lv) (ninja/kunairefraction.cpp:27): the
            // caster's units in block order; a Kunai Waikyoku unit becomes a Kunai Kussetsu (skill.cpp:11173-11176), the
            // caster's detonable traps go off as under RA_DETONATOR (11145-11171)
            var range = Splash(map, SkillId, lv);
            foreach (var su in SkillUnitBlocks.InArea(map, src.X - range, src.Y - range, src.X + range, src.Y + range))
            {
                if (!su.Cell.Alive || su.Group is not { } g || g.SrcId != src.Id || !SkillUnits.Groups(map).Contains(g)) continue;
                if (g.SkillId != SS_KUNAIWAIKYOKU)
                {
                    SkillUnits.Detonate(map, g, su.Cell, src);
                    continue;
                }
                var u = su.Cell;
                SkillUnits.DelUnit(map, g, u);
                SkillUnits.Place(map, src, SkillId, lv, u.X, u.Y, tick, SkillUnits.UnitNoConsumeAmmo); // skill.cpp:11176
            }
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    /// <summary>SS_SEKIENHOU / SS_RAIDENPOU / SS_KINRYUUHOU (redflamecannon.cpp, thunderingcannon.cpp, goldendragoncannon.cpp):
    /// SkillImplRecursiveDamageSplash; the clones answer with Darkening Cannon; a charm status adds a flat ratio.</summary>
    public sealed class Cannon(int skillId, int baseRatio, int perLv, int antenpou, int charm, int charmBonus) : SplashSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + baseRatio + perLv * lv;
            ratio += antenpou * Lv(src, SS_ANTENPOU) * lv;
            ratio += 5 * src.Status.Spl;
            if (src.Unit.Sc.Has(charm)) ratio += charmBonus;
            LvlDmod(src, ref ratio);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            MirageCast(map, src, SS_ANTENPOU, lv, 0, 0, tick, SkillFlag.BctWos);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>SS_REIKETSUHOU (coldbloodedcannon.cpp): a ground splash, not on Land Protector.</summary>
    public sealed class ColdBloodedCannon() : FlagHit(SS_REIKETSUHOU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 450 + 950 * lv;
            ratio += 40 * Lv(src, SS_ANTENPOU) * lv;
            ratio += 5 * src.Status.Spl;
            if (src.Unit.Sc.Has(ShinkiroSc.WaterCharmPower)) ratio += 7000;
            LvlDmod(src, ref ratio);
        }

        private bool _protected;

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            MirageCast(map, src, SS_ANTENPOU, lv, 0, 0, tick, flag | SkillFlag.BctWos);
            _protected = SkillUnits.FindOnCell(map, x, y, SkillIds.SA_LANDPROTECTOR) is not null; // CELL_CHKLANDPROTECTOR
            if (_protected)
            {
                if (src is Player sd) UnitSkill.Fail(sd, SkillId);
                return; // flag |= SKILL_NOCONSUME_REQ
            }
            AreaHit(map, src, SkillId, lv, x, y, Splash(map, SkillId, lv), tick, flag);
        }

        public override bool SkipConsume(Unit src) => _protected;
    }

    /// <summary>SS_ANTENPOU (darkeningcannon.cpp): a self-centred splash the clones repeat; SC_NIGHTMARE on the hit.</summary>
    public sealed class DarkeningCannon() : FlagHit(SS_ANTENPOU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 450 + 950 * lv;
            ratio += 5 * src.Status.Spl;
            LvlDmod(src, ref ratio);
            if ((mflag & AltDmg) != 0) ratio = ratio * 3 / 10;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StartSc2(map, src, target, lv);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            MirageCast(map, src, SkillId, lv, 0, 0, tick, flag | SkillFlag.BctWos);
            SplashAround(map, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>SS_KAGEAKUMU / SS_HITOUAKUMU (shadownightmare.cpp, kunainightmare.cpp): +50% on SC_NIGHTMARE targets, which it ends.</summary>
    public sealed class Nightmare(int skillId) : FlagHit(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 22500;
            ratio += 5 * src.Status.Pow;
            if (target.Unit.Sc.Has(ShinkiroSc.Nightmare)) ratio += ratio / 2;
            LvlDmod(src, ref ratio);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.End(map, target, ShinkiroSc.Nightmare);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SplashAround(map, src, target, SkillId, lv, tick, flag);
    }

    /// <summary>SS_ANKOKURYUUAKUMU (darkdragonnightmare.cpp): a second fire hit on SC_NIGHTMARE targets.</summary>
    public sealed class DarkDragonNightmare() : SkillImpl(SS_ANKOKURYUUAKUMU)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 17500 * lv;
            ratio += 5 * src.Status.Spl;
            LvlDmod(src, ref ratio);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.End(map, target, ShinkiroSc.Nightmare);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) == 0) return;
            SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag);
            if (target.Sc.Has(ShinkiroSc.Nightmare)) // checked after the first hit, as rathena does
                SkillAttack.Attack(map, BattleFlagType.Magic, src, src, target, SkillId, lv, tick, flag | AltDmg);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SplashAround(map, src, target, SkillId, lv, tick, flag);
    }

    /// <summary>SS_FOUR_CHARM (fourcolorscharm.cpp, skill.cpp:8934-8939): ten charms of one element give that element's
    /// *_CHARM_POWER status; the charms stay.</summary>
    public sealed class FourColorsCharm() : SkillImpl(SS_FOUR_CHARM)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (SpiritCharms.Type(p) != SpiritCharms.TypeNone && SpiritCharms.Count(p) >= SpiritCharms.Max) return true;
            UnitSkill.Fail(p, SkillId, (SkillFail)20); // USESKILL_FAIL_SUMMON_NONE
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            var type = SpiritCharms.Type(sd) switch
            {
                SpiritCharms.TypeFire => ShinkiroSc.FireCharmPower,
                SpiritCharms.TypeWater => ShinkiroSc.WaterCharmPower,
                SpiritCharms.TypeLand => ShinkiroSc.GroundCharmPower,
                SpiritCharms.TypeWind => ShinkiroSc.WindCharmPower,
                _ => -1,
            };
            if (type >= 0)
                UnitSkill.NoDamage(map, src, target, SkillId, lv,
                    StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv)));
        }
    }
}
