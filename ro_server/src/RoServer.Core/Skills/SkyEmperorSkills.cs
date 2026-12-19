// Sky Emperor (SKE_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/taekwon/skill_factory_taekwon.cpp:167-193 (SKE_ENCHANTING_SKY is a plain StatusSkillImpl);
//   taekwon/risingsun.cpp, noonblast.cpp, sunsetblast.cpp, risingmoon.cpp, midnightkick.cpp, dawnbreak.cpp, skysun.cpp,
//     skymoon.cpp, allinthesky.cpp, starlightkick.cpp (ratios, the sun and moon steps, the moves);
//   src/map/skill.cpp:9004-9027 (skill_check_condition_castbegin: Noon Blast, Sunset Blast, Midnight Kick and Dawn Break
//     need their sun or moon step, or SC_SKY_ENCHANT);
//   src/map/battle.cpp:2711 (SKE_STAR_LIGHT_KICK is BF_SHORT), 3127-3147 (is_attack_critical: Noon Blast only crits under
//     SC_NOON_SUN, Sunset Blast under SC_SUNSET_SUN, both under SC_SKY_ENCHANT);
//   db/re/status.yml Rising_Sun .. Sky_Enchant (the Fail / EndOnStart lists, read by StatusChange from the status db).
//   taekwon/twinklinggalaxy.cpp, starburst.cpp, starcannon.cpp (the galaxy, its timer skills, Star Burst and Star Cannon);
//   src/map/skill.cpp:3985-4004 (skill_timerskill: the galaxy and cannon stars fall on random cells), 4754-4790
//     (skill_castend_id_check: Star Burst and Star Cannon need the caster's galaxy, USESKILL_FAIL_NEED_TWINKLING_GALAXY),
//     6816-6822 (UNT_STAR_BURST hits like a trap unit);
//   src/map/status.cpp:4508-4509 (SKE_WAR_BOOK_MASTERY HIT with a book; its P.ATK is in StatusCalcPort), 9601 (SC_STAR_BURST
//     interval 300), 13007-13010 (its start values), 15207-15223 (every interval a Star Burst unit on the target).
// Star Burst's failure sets SKILL_NOCONSUME_REQ in rathena; Star Burst has no item cost, so taking the type-2
// requirements anyway changes nothing here.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.RaceType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>Sky Emperor status change ids (enum sc_type at commit 1c33058).</summary>
public static class SkyEmperorSc
{
    public const int RisingSun = 1012, NoonSun = 1013, SunsetSun = 1014, RisingMoon = 1015, MidnightMoon = 1016,
        DawnMoon = 1017, StarBurst = 1018, SkyEnchant = 1019;
}

public static class SkyEmperorSkills
{
    public const int SKE_SKY_MASTERY = 5463, SKE_WAR_BOOK_MASTERY = 5464, SKE_RISING_SUN = 5465, SKE_NOON_BLAST = 5466,
        SKE_SUNSET_BLAST = 5467, SKE_RISING_MOON = 5468, SKE_MIDNIGHT_KICK = 5469, SKE_DAWN_BREAK = 5470,
        SKE_TWINKLING_GALAXY = 5471, SKE_STAR_BURST = 5472, SKE_STAR_CANNON = 5473, SKE_ALL_IN_THE_SKY = 5474,
        SKE_ENCHANTING_SKY = 5475, SKE_SKY_SUN = 5502, SKE_SKY_MOON = 5503, SKE_STAR_LIGHT_KICK = 5504;

    private const SkillFail FailCondition = (SkillFail)23; // USESKILL_FAIL_CONDITION
    private const SkillFail FailNeedGalaxy = (SkillFail)102; // USESKILL_FAIL_NEED_TWINKLING_GALAXY (clif.hpp useskill_fail_cause)

    public static void Register(Action<SkillImpl> add)
    {
        add(new RisingSun());
        add(new Splash(SKE_NOON_BLAST, lv => 1750 + 1550 * lv, 5));
        add(new Splash(SKE_SUNSET_BLAST, lv => 1200 + 500 * lv, 5));
        add(new RisingMoon());
        add(new SelfSplash(SKE_MIDNIGHT_KICK, lv => 850 + 1700 * lv, 5, SkyEmperorSc.MidnightMoon, lv => 950 + 300 * lv));
        add(new SelfSplash(SKE_DAWN_BREAK, lv => 750 + 850 * lv, 5, SkyEmperorSc.DawnMoon, lv => 200 + 200 * lv));
        add(new SelfSplash(SKE_SKY_SUN, lv => 250 + 1650 * lv, 7, 0, null));
        add(new Splash(SKE_SKY_MOON, lv => 1250 + 500 * lv, 9));
        add(new AllInTheSky());
        add(new StarLightKick());
        add(new StatusSkillImpl(SKE_ENCHANTING_SKY));
        add(new TwinklingGalaxy());
        add(new StarBurst());
        add(new StarCannon());
    }

    private static int Lv(BattleUnit src, int skillId) => src.Player is { } p ? SkillTree.Check(p, skillId) : 0;

    /// <summary>The common ratio: base + Sky Mastery * k * lv + 5 POW, then RE_LVL_DMOD(100).</summary>
    private static void Ratio(BattleUnit src, int lv, int baseRatio, int mastery, ref int ratio)
    {
        ratio += -100 + baseRatio;
        ratio += Lv(src, SKE_SKY_MASTERY) * mastery * lv;
        ratio += 5 * src.Status.Pow;
        RangerSkills.LvlDmod(src, ref ratio, 100);
    }

    /// <summary>skill_check_condition_castbegin (skill.cpp:9004-9027): the sun or moon step each finisher needs.</summary>
    public static bool CastBeginAllowed(Status.StatusChanges sc, int skillId) => skillId switch
    {
        SKE_NOON_BLAST => sc.Has(SkyEmperorSc.RisingSun) || sc.Has(SkyEmperorSc.NoonSun) || sc.Has(SkyEmperorSc.SkyEnchant),
        SKE_SUNSET_BLAST => sc.Has(SkyEmperorSc.SunsetSun) || sc.Has(SkyEmperorSc.NoonSun) || sc.Has(SkyEmperorSc.SkyEnchant),
        SKE_MIDNIGHT_KICK => sc.Has(SkyEmperorSc.RisingMoon) || sc.Has(SkyEmperorSc.MidnightMoon) || sc.Has(SkyEmperorSc.SkyEnchant),
        SKE_DAWN_BREAK => sc.Has(SkyEmperorSc.DawnMoon) || sc.Has(SkyEmperorSc.MidnightMoon) || sc.Has(SkyEmperorSc.SkyEnchant),
        _ => true,
    };

    private static bool CheckStep(Player p, int skillId)
    {
        if (CastBeginAllowed(p.Sc, skillId)) return true;
        UnitSkill.Fail(p, skillId, FailCondition);
        return false;
    }

    /// <summary>is_attack_critical (battle.cpp:3127-3147): the blasts only crit under their sun step or Sky Enchant.</summary>
    public static bool NoCritical(Unit? src, int skillId) => skillId switch
    {
        SKE_NOON_BLAST => src is null || !(src.Sc.Has(SkyEmperorSc.NoonSun) || src.Sc.Has(SkyEmperorSc.SkyEnchant)),
        SKE_SUNSET_BLAST => src is null || !(src.Sc.Has(SkyEmperorSc.SunsetSun) || src.Sc.Has(SkyEmperorSc.SkyEnchant)),
        _ => false,
    };

    /// <summary>battle_range_type (battle.cpp:2711): Star Light Kick is melee despite its 7-cell range.</summary>
    public static bool ShortRange(int skillId) => skillId == SKE_STAR_LIGHT_KICK;

    /// <summary>SKE_RISING_SUN: hit, then the next sun step (Rising Sun, Noon Sun, Sunset Sun).</summary>
    public sealed class RisingSun() : SkillImpl(SKE_RISING_SUN)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, 500 + 600 * lv, 5, ref ratio);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
            var sc = src.Sc;
            var time = UnitSkill.Time(map, SkillId, lv);
            if (!sc.Has(SkyEmperorSc.RisingSun) && !sc.Has(SkyEmperorSc.NoonSun) && !sc.Has(SkyEmperorSc.SunsetSun))
                StatusChange.ScStart1(map, src, src, SkyEmperorSc.RisingSun, 100, lv, time);
            else if (!sc.Has(SkyEmperorSc.NoonSun) && !sc.Has(SkyEmperorSc.SunsetSun))
                StatusChange.ScStart1(map, src, src, SkyEmperorSc.NoonSun, 100, lv, time);
            else if (!sc.Has(SkyEmperorSc.SunsetSun))
                StatusChange.ScStart1(map, src, src, SkyEmperorSc.SunsetSun, 100, lv, time);
        }
    }

    /// <summary>A targeted splash (Noon Blast, Sunset Blast, Sky Moon): clif_skill_nodamage, then the splash.</summary>
    public sealed class Splash(int skillId, Func<int, int> baseRatio, int mastery) : SplashSkillImpl(skillId)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => CheckStep(p, SkillId);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, baseRatio(lv), mastery, ref ratio);

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick) =>
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
    }

    /// <summary>A splash around the caster (Midnight Kick, Dawn Break, Sky Sun), with a bonus under a moon step or Sky Enchant.</summary>
    public sealed class SelfSplash(int skillId, Func<int, int> baseRatio, int mastery, int bonusSc, Func<int, int>? bonus) : SplashSkillImpl(skillId)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => CheckStep(p, SkillId);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var b = baseRatio(lv);
            var sc = src.Unit?.Sc;
            if (bonus is not null && sc is not null && (sc.Has(bonusSc) || sc.Has(SkyEmperorSc.SkyEnchant))) b += bonus(lv);
            Ratio(src, lv, b, mastery, ref ratio);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            CastEndDamageId(map, src, target, lv, tick, flag);
        }

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            if (SkillId == SKE_SKY_SUN) UnitSkill.NoDamage(map, src, target, SkillId, lv); // skysun.cpp splashSearch
        }
    }

    /// <summary>SKE_RISING_MOON: the next moon step (Rising Moon, Midnight Moon, Dawn Moon), then the splash around the caster.</summary>
    public sealed class RisingMoon() : SplashSkillImpl(SKE_RISING_MOON)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, 700 + 450 * lv, 5, ref ratio);

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var sc = src.Sc;
            var time = UnitSkill.Time(map, SkillId, lv);
            if (!sc.Has(SkyEmperorSc.RisingMoon) && !sc.Has(SkyEmperorSc.MidnightMoon) && !sc.Has(SkyEmperorSc.DawnMoon))
                StatusChange.ScStart1(map, src, src, SkyEmperorSc.RisingMoon, 100, lv, time);
            else if (!sc.Has(SkyEmperorSc.MidnightMoon) && !sc.Has(SkyEmperorSc.DawnMoon))
                StatusChange.ScStart1(map, src, src, SkyEmperorSc.MidnightMoon, 100, lv, time);
            else if (!sc.Has(SkyEmperorSc.DawnMoon))
                StatusChange.ScStart1(map, src, src, SkyEmperorSc.DawnMoon, 100, lv, time);
            else if (sc.Has(SkyEmperorSc.RisingSun))
                StatusChange.End(map, target, SkyEmperorSc.DawnMoon);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            CastEndDamageId(map, src, target, lv, tick, flag);
        }
    }

    /// <summary>SKE_ALL_IN_THE_SKY: a player target loses all AP, the caster moves onto it, 3 hits on demi-humans and demons.
    /// No RE_LVL_DMOD.</summary>
    public sealed class AllInTheSky() : SkillImpl(SKE_ALL_IN_THE_SKY)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += -100 + 250 + 1200 * lv + 5 * src.Status.Pow;

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (target.Race is RcDemihuman or RcDemon) d.Div = 3;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target is Player tp) ApPort.Zap(tp, tp.Character.Ap);
            if (Knockback.MovePos(map, src, target.X, target.Y, true, true))
                map.SendArea(src.X, src.Y, new RoServer.Protocol.ZcFastmove { Aid = (uint)src.Id, X = (ushort)src.X, Y = (ushort)src.Y }); // clif_snap
            SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
        }
    }

    /// <summary>SKE_STAR_LIGHT_KICK: the caster steps next to the target and kicks it, then the splash.</summary>
    public sealed class StarLightKick() : SplashSkillImpl(SKE_STAR_LIGHT_KICK)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, 400 + 200 * lv, 5, ref ratio);

        protected override void BeforeSplashSearch(MapInstance map, Unit src, Unit target, int lv, long tick)
        {
            var dir = (int)Dir.NorthEast;
            if (target.X != src.X || target.Y != src.Y) dir = SkillUnits.CalcDir(target.X, target.Y, src.X, src.Y);
            if (Knockback.CheckUnitMovePos(map, 0, src, target.X + PathSearchPort.DirX[dir], target.Y + PathSearchPort.DirY[dir], true, true))
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv);
                Knockback.Blown(map, src);
                SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, 0);
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId, (SkillFail)10); // USESKILL_FAIL
        }
    }
    /// <summary>status_calc_pc: SKE_WAR_BOOK_MASTERY HIT with a book (status.cpp:4508-4509).</summary>
    public static void CalcPlayer(Player p, StatusData s)
    {
        if (s.Weapon == WBook && SkillTree.Check(p, SKE_WAR_BOOK_MASTERY) is var lv and > 0) s.Hit += lv * 3;
    }

    // ---- the galaxy ----

    /// <summary>The caster's Twinkling Galaxy groups whose unit is within the galaxy's unit range of (x, y).</summary>
    private static List<SkillUnitGroup> GalaxiesNear(MapInstance map, Unit src, int x, int y)
    {
        var sk = map.Data!.Skills.Get(SKE_TWINKLING_GALAXY);
        return SkillUnits.Groups(map).Where(g => g.SrcId == src.Id && g.SkillId == SKE_TWINKLING_GALAXY
            && g.Units.FirstOrDefault() is { } su && Combat.Distance(x - su.X, y - su.Y) <= (sk?.GetUnitRange(g.SkillLv) ?? 0)).ToList();
    }

    /// <summary>skill_castend_id_check (skill.cpp:4754-4790): Star Burst and Star Cannon need a galaxy near the caster.</summary>
    private static SkillFail? NeedGalaxy(Unit src) =>
        src.Map is { } map && GalaxiesNear(map, src, src.X, src.Y).Count > 0 ? null : FailNeedGalaxy;

    /// <summary>time / unit interval timer skills, one every interval from now (twinklinggalaxy.cpp, starcannon.cpp).</summary>
    private static void AddStars(MapInstance map, Unit src, int skillId, int lv, int x, int y, long tick, int flag)
    {
        var sk = map.Data!.Skills.Get(skillId)!;
        if (sk.UnitInterval <= 0) return;
        for (var i = 0; i < sk.GetTime(lv) / sk.UnitInterval; i++)
            SkillTimers.Add(map, src, tick + (long)i * sk.UnitInterval, 0, x, y, skillId, lv, 0, flag);
    }

    /// <summary>The galaxy goes: its timer skills and its unit group.</summary>
    private static void EndGalaxy(MapInstance map, Unit src, SkillUnitGroup g)
    {
        SkillTimers.Remove(src, SKE_TWINKLING_GALAXY);
        SkillUnits.DelGroup(map, g);
    }

    /// <summary>SKE_TWINKLING_GALAXY: a field on the caster; a star falls every interval.</summary>
    public sealed class TwinklingGalaxy() : SkillImpl(SKE_TWINKLING_GALAXY)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, 250 + 600 * lv, 3, ref ratio);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0) SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            AddStars(map, src, SkillId, lv, x, y, tick, flag);
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
        }
    }

    /// <summary>SKE_STAR_BURST: uses up a galaxy near the target and puts SC_STAR_BURST on it.</summary>
    public sealed class StarBurst() : SkillImpl(SKE_STAR_BURST)
    {
        public override SkillFail? CheckTarget(Unit src, Unit target) => NeedGalaxy(src);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, 500 + 400 * lv, 3, ref ratio);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
                return;
            }
            if (GalaxiesNear(map, src, target.X, target.Y).FirstOrDefault() is { } g)
            {
                EndGalaxy(map, src, g);
                StatusChange.ScStart2(map, src, target, SkyEmperorSc.StarBurst, 100, lv, src.Id, UnitSkill.Time2(map, SkillId, lv));
                UnitSkill.CastEndPos2(map, src, target.X, target.Y, SkillId, lv, tick, 0);
                return;
            }
            if (src is Player sd) UnitSkill.Fail(sd, SkillId);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
    }

    /// <summary>SKE_STAR_CANNON: turns the galaxy near the cell into a cannon field.</summary>
    public sealed class StarCannon() : SkillImpl(SKE_STAR_CANNON)
    {
        public override SkillFail? CheckTarget(Unit src, Unit target) => NeedGalaxy(src);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            Ratio(src, lv, 150 + 650 * lv, 5, ref ratio);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0) SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
        }

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            foreach (var g in GalaxiesNear(map, src, x, y))
            {
                EndGalaxy(map, src, g);
                AddStars(map, src, SkillId, lv, x, y, tick, flag);
                SkillUnits.Place(map, src, SkillId, lv, x, y, tick);
            }
        }
    }

    /// <summary>skill_timerskill (skill.cpp:3985-4004): a galaxy star, or lv / 4 + 1 cannon stars, on random cells of the
    /// field; each hits the enemies in its splash. True when handled.</summary>
    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick)
    {
        if (skl.SkillId is not (SKE_TWINKLING_GALAXY or SKE_STAR_CANNON)) return false;
        var sk = map.Data!.Skills.Get(skl.SkillId)!;
        var area = sk.GetUnitRange(skl.SkillLv);
        var splash = sk.GetSplash(skl.SkillLv);
        var stars = skl.SkillId == SKE_STAR_CANNON ? skl.SkillLv / 4 + 1 : 1;
        var f = skl.Flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
        for (var i = 0; i < stars; i++)
        {
            var x = skl.X - area + map.Random.Next(area * 2 + 1);
            var y = skl.Y - area + map.Random.Next(area * 2 + 1);
            SkillAttack.ForEachInArea(map, x - splash, y - splash, x + splash, y + splash, src, f,
                bl => UnitSkill.CastEndDamageId(map, src, bl, skl.SkillId, skl.SkillLv, tick, f));
        }
        return true;
    }

    /// <summary>skill_unit_onplace_timer UNT_STAR_BURST (skill.cpp:6816-6822): skill_attack from the unit. True when handled.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId != SKE_STAR_BURST) return false;
        var sk = map.Data!.Skills.Get(g.SkillId)!;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillUnits.TargetFlag(sk)) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, SkillAttack.TypeOf(sk), ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    /// <summary>status_change_start for SC_STAR_BURST (status.cpp:9601, 13007-13010): every 300 ms, val4 = the time left.</summary>
    public static void StartValues(int type, ref int val4, long tick, ref int tickTime)
    {
        if (type != SkyEmperorSc.StarBurst) return;
        tickTime = 300;
        val4 = (int)Math.Min(tick - tickTime, int.MaxValue);
    }

    /// <summary>status_change_timer (status.cpp:15207-15223): a Star Burst unit on the target, then the next interval while
    /// at least 100 ms are left. 0 = end.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e, long now)
    {
        if (e.Type != SkyEmperorSc.StarBurst) return null;
        if (e.Val4 >= 0 && map.Find(e.Val2) is { } src)
            SkillUnits.Place(map, src, SKE_STAR_BURST, e.Val1, bl.X, bl.Y, now);
        if (bl.Sc.Get(e.Type) != e || e.Val4 < 100) return 0;
        var next = Math.Min(e.Val4, 300);
        e.Val4 -= 300;
        return next;
    }
}
