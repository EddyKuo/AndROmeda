// Night Watch (NW_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/gunslinger/skill_factory_gunslinger.cpp:105-134 (which class each NW_ skill uses;
//     NW_AUTO_FIRING_LAUNCHER and NW_HIDDEN_CARD are plain StatusSkillImpl);
//   gunslinger/basicgrenade.cpp, grenadesdropping.cpp, grenadefragment.cpp, hastyfireinthehole.cpp, intensiveaim.cpp,
//     magazineforone.cpp, midnightfallen.cpp, missionbombard.cpp, onlyonebullet.cpp, spiralshooting.cpp,
//     thevigilanteatnight.cpp, wildfire.cpp, wildshot.cpp (ratios, splash, modifyDamageData, modifyElement: the
//     SC_GRENADE_FRAGMENT_1..6 element on the four grenade skills);
//   src/map/skill.cpp:3961-3983 (skill_timerskill: Hasty Fire's second and third blast, a Grenades Dropping unit on a
//     random cell, a Mission Bombard blast on a random cell), 5432 (no position effect for Grenades Dropping),
//     5461-5462 (SKILL_NOCONSUME_REQ in skill_castend_pos2), 6154-6156 (Grenades Dropping units last Duration2),
//     6817-6818 (UNT_GRENADES_DROPPING / UNT_MISSION_BOMBARD hit with skill_attack), 9845-9846 (Magazine for One
//     needs 4 more bullets with a gatling gun);
//   src/map/battle.cpp:2660-2662 (battle_consume_ammo: the same 4 bullets), 2693 (The Vigilante at Night is BF_LONG),
//     3110-3119 (is_attack_critical: Only One Bullet / Spiral Shooting crit only with a rifle, Magazine for One only
//     with a revolver), 3350-3358 (attack_ignores_def: The Vigilante at Night with a gatling gun, Only One Bullet
//     with a revolver), 3383 (NK_IGNOREDEFENSE), 4677-4678 (SC_HIDDEN_CARD: RE_ALLATK_ADDRATE on ranged hits),
//     7638-7740 (SC_AUTO_FIRING_LAUNCHER: grenades autocast after a normal attack);
//   src/map/status.cpp:4329-4330 (NW_GRENADE_MASTERY adds CON), 4886-4887 (SC_HIDDEN_CARD long_attack_atk_rate),
//     7326-7327, 7531-7532, 7599-7600 (SC_INTENSIVE_AIM BATK +150, CRI +300, HIT +250), 8566-8567 (SC_HIDDEN_CARD
//     P.ATK), 12963-12969 (status_change_start values), 15168-15177 (SC_INTENSIVE_AIM counts up to 10 every 500 ms).
// NW_P_F_I is in Status/StatusCalcPort.cs (status.cpp:4552-4553).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.ElementType;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>Night Watch status change ids (enum sc_type at commit 1c33058).</summary>
public static class NightWatchSc
{
    public const int IntensiveAim = 938, IntensiveAimCount = 939, GrenadeFragment1 = 940, GrenadeFragment2 = 941,
        GrenadeFragment3 = 942, GrenadeFragment4 = 943, GrenadeFragment5 = 944, GrenadeFragment6 = 945,
        AutoFiringLauncher = 946, HiddenCard = 947;
}

public static class NightWatchSkills
{
    public const int NW_P_F_I = 5401, NW_GRENADE_MASTERY = 5402, NW_INTENSIVE_AIM = 5403, NW_GRENADE_FRAGMENT = 5404,
        NW_THE_VIGILANTE_AT_NIGHT = 5405, NW_ONLY_ONE_BULLET = 5406, NW_SPIRAL_SHOOTING = 5407, NW_MAGAZINE_FOR_ONE = 5408,
        NW_WILD_FIRE = 5409, NW_BASIC_GRENADE = 5410, NW_HASTY_FIRE_IN_THE_HOLE = 5411, NW_GRENADES_DROPPING = 5412,
        NW_AUTO_FIRING_LAUNCHER = 5413, NW_HIDDEN_CARD = 5414, NW_MISSION_BOMBARD = 5415,
        NW_THE_VIGILANTE_AT_NIGHT_GUN_GATLING = 5496, NW_THE_VIGILANTE_AT_NIGHT_GUN_SHOTGUN = 5497, NW_WILD_SHOT = 5500,
        NW_MIDNIGHT_FALLEN = 5501;

    private const int AltDmg = 0x10, NoConsumeReq = 0x20;

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(NW_AUTO_FIRING_LAUNCHER));
        add(new StatusSkillImpl(NW_HIDDEN_CARD));
        add(new BasicGrenade());
        add(new GrenadesDropping());
        add(new GrenadeFragment());
        add(new HastyFireInTheHole());
        add(new IntensiveAim());
        add(new MagazineForOne());
        add(new MidnightFallen());
        add(new MissionBombard());
        add(new OnlyOneBullet());
        add(new SpiralShooting());
        add(new TheVigilanteAtNight());
        add(new WildFire());
        add(new WildShot());
    }

    private static int Weapon1(BattleUnit u) => u.Player is null ? -1 : u.Status.WeaponType1; // sd->weapontype1
    private static int AimCount(Unit? u) => u?.Sc.Get(NightWatchSc.IntensiveAimCount)?.Val1 ?? 0;
    private static int Mastery(BattleUnit u) => u.Player is { } sd ? SkillTree.Check(sd, NW_GRENADE_MASTERY) : 0;
    private static void LvlDmod(BattleUnit src, ref int ratio) => RangerSkills.LvlDmod(src, ref ratio, 100);

    private static void EndAimCount(MapInstance map, Unit src)
    {
        if (src.Sc.Has(NightWatchSc.IntensiveAimCount)) StatusChange.End(map, src, NightWatchSc.IntensiveAimCount);
    }

    // ---- shared hooks (ExpandedJobHooks calls these) ----

    /// <summary>modifyElement of the grenade skills: the SC_GRENADE_FRAGMENT_* element; -1 = no change.</summary>
    public static int Element(Unit? src, int skillId)
    {
        if (src is null || src.Sc.Empty || skillId is not (NW_BASIC_GRENADE or NW_GRENADES_DROPPING or NW_HASTY_FIRE_IN_THE_HOLE or NW_MISSION_BOMBARD))
            return -1;
        var sc = src.Sc;
        if (sc.Has(NightWatchSc.GrenadeFragment1)) return EleWater;
        if (sc.Has(NightWatchSc.GrenadeFragment2)) return EleWind;
        if (sc.Has(NightWatchSc.GrenadeFragment3)) return EleEarth;
        if (sc.Has(NightWatchSc.GrenadeFragment4)) return EleFire;
        if (sc.Has(NightWatchSc.GrenadeFragment5)) return EleDark;
        if (sc.Has(NightWatchSc.GrenadeFragment6)) return EleHoly;
        return -1;
    }

    /// <summary>is_attack_critical (battle.cpp:3110-3119): null = never crits, else the unchanged rate.</summary>
    public static bool NoCritical(Player? sd, int skillId) => skillId switch
    {
        NW_ONLY_ONE_BULLET or NW_SPIRAL_SHOOTING => sd is null || sd.Status.WeaponType1 != WRifle,
        NW_MAGAZINE_FOR_ONE => sd is null || sd.Status.WeaponType1 != WRevolver,
        _ => false,
    };

    /// <summary>attack_ignores_def (battle.cpp:3350-3358): these skills with these guns (status.weapon).</summary>
    public static bool IgnoresDef(Player? sd, int skillId) => sd is not null && skillId switch
    {
        NW_THE_VIGILANTE_AT_NIGHT => sd.Status.Weapon == WGatling,
        NW_ONLY_ONE_BULLET => sd.Status.Weapon == WRevolver,
        _ => false,
    };

    /// <summary>battle_range_type (battle.cpp:2693).</summary>
    public static bool LongRange(int skillId) => skillId == NW_THE_VIGILANTE_AT_NIGHT;

    /// <summary>skill_get_requirement / battle_consume_ammo: 4 more bullets for Magazine for One with a gatling gun.</summary>
    public static int ExtraAmmo(Player sd, int skillId) => skillId == NW_MAGAZINE_FOR_ONE && sd.Status.WeaponType1 == WGatling ? 4 : 0;

    /// <summary>status_calc_pc (status.cpp:4329-4330): Grenade Mastery adds its level to CON.</summary>
    public static int Con(Player p) => SkillTree.Check(p, NW_GRENADE_MASTERY);

    /// <summary>status_change_start values (status.cpp:12963-12969).</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val3, ref long tick, ref int tickTime)
    {
        switch (type)
        {
            case NightWatchSc.IntensiveAim:
                tick = 500; // the icon shows 500 ms, the timer runs on (status_change_timer below)
                tickTime = 500;
                break;
            case NightWatchSc.HiddenCard:
                val2 = 3 * val1; // P.ATK
                val3 = 10 * val1; // long-range damage %
                break;
        }
    }

    /// <summary>status_change_timer (status.cpp:15168-15177): SC_INTENSIVE_AIM counts SC_INTENSIVE_AIM_COUNT up to 10.</summary>
    public static int? Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Type != NightWatchSc.IntensiveAim) return null;
        if (!bl.Sc.Has(NightWatchSc.IntensiveAimCount)) e.Val4 = 0;
        if (e.Val4 < 10)
        {
            e.Val4++;
            StatusChange.ScStart1(map, bl, bl, NightWatchSc.IntensiveAimCount, 100, e.Val4, -1);
        }
        return 500;
    }

    /// <summary>status_calc_batk (status.cpp:7326-7327).</summary>
    public static int Batk(StatusChanges sc) => sc.Has(NightWatchSc.IntensiveAim) ? 150 : 0;

    /// <summary>status_calc_critical (status.cpp:7531-7532).</summary>
    public static int Critical(StatusChanges sc) => sc.Has(NightWatchSc.IntensiveAim) ? 300 : 0;

    /// <summary>status_calc_hit (7599-7600) and status_calc_patk (8566-8567).</summary>
    public static void Derived(StatusChanges sc, StatusData s)
    {
        if (sc.Has(NightWatchSc.IntensiveAim)) s.Hit += 250;
        if (sc.Get(NightWatchSc.HiddenCard) is { } hc) s.Patk += hc.Val2;
    }

    /// <summary>status_calc_pc (status.cpp:4886-4887).</summary>
    public static void PcBonus(StatusChanges sc, BonusState b)
    {
        if (sc.Get(NightWatchSc.HiddenCard) is { } hc) b.LongAttackAtkRate += hc.Val3;
    }

    /// <summary>battle_attack_sc_bonus (battle.cpp:4677-4678): SC_HIDDEN_CARD on BF_LONG hits.</summary>
    public static int AtkScBonusRate(Unit? src, int flag) =>
        (flag & BfLong) != 0 && src?.Sc.Get(NightWatchSc.HiddenCard) is { } hc ? hc.Val3 : 0;

    /// <summary>skill_unitsetting (skill.cpp:6154-6156): a Grenades Dropping unit lasts Duration2.</summary>
    public static void PlaceLimit(MapInstance map, int skillId, int lv, ref long limit)
    {
        if (skillId == NW_GRENADES_DROPPING) limit = UnitSkill.Time2(map, skillId, lv);
    }

    /// <summary>skill_castend_pos2 (skill.cpp:5432): Grenades Dropping shows no position effect of its own.</summary>
    public static bool NoPosEffect(int skillId) => skillId == NW_GRENADES_DROPPING;

    /// <summary>skill_timerskill with target 0 (skill.cpp:3961-3983). True when handled.</summary>
    public static bool PositionalTimer(MapInstance map, Unit src, SkillTimers.Entry skl, long tick)
    {
        switch (skl.SkillId)
        {
            case NW_HASTY_FIRE_IN_THE_HOLE:
                UnitSkill.CastEndPos2(map, src, skl.X, skl.Y, skl.SkillId, skl.SkillLv, tick, skl.Flag);
                return true;
            case NW_GRENADES_DROPPING:
            {
                var area = map.Data!.Skills.Get(skl.SkillId)!.GetSplash(skl.SkillLv);
                var x = skl.X - area + map.Random.Next(area * 2 + 1);
                var y = skl.Y - area + map.Random.Next(area * 2 + 1);
                SkillUnits.Place(map, src, skl.SkillId, skl.SkillLv, x, y, tick, skl.Flag);
                return true;
            }
            case NW_MISSION_BOMBARD:
            {
                var range = map.Data!.Skills.Get(skl.SkillId)!.GetSplash(skl.SkillLv);
                var x = skl.X - range + map.Random.Next(range * 2 + 1);
                var y = skl.Y - range + map.Random.Next(range * 2 + 1);
                var f = skl.Flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
                SkillAttack.ForEachInArea(map, x - range, y - range, x + range, y + range, src, f,
                    bl => UnitSkill.CastEndDamageId(map, src, bl, skl.SkillId, skl.SkillLv, tick, f));
                return true;
            }
        }
        return false;
    }

    /// <summary>skill_unit_onplace_timer (skill.cpp:6817-6818): UNT_GRENADES_DROPPING, UNT_MISSION_BOMBARD.</summary>
    public static bool UnitOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick, Func<bool> hit)
    {
        if (g.SkillId is not (NW_GRENADES_DROPPING or NW_MISSION_BOMBARD)) return false;
        if (SkillUnits.UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0 || !hit()) return true;
        SkillAttack.Attack(map, BattleFlagType.Weapon, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
        return true;
    }

    /// <summary>battle_weapon_attack (battle.cpp:7638-7740): SC_AUTO_FIRING_LAUNCHER throws grenades after a normal attack.</summary>
    public static void AfterWeaponHit(MapInstance map, Unit src, Unit target, long tick)
    {
        if (src is not Player sd || sd.Sc.Get(NightWatchSc.AutoFiringLauncher) is not { } sce) return;
        (int Skill, int Chance)[] casts = sce.Val1 switch
        {
            1 => [(NW_BASIC_GRENADE, 6)],
            2 => [(NW_BASIC_GRENADE, 7)],
            3 => [(NW_HASTY_FIRE_IN_THE_HOLE, 3), (NW_BASIC_GRENADE, 8)],
            4 => [(NW_HASTY_FIRE_IN_THE_HOLE, 5), (NW_BASIC_GRENADE, 9)],
            5 => [(NW_GRENADES_DROPPING, 3), (NW_HASTY_FIRE_IN_THE_HOLE, 7), (NW_BASIC_GRENADE, 10)],
            _ => [],
        };
        foreach (var (skillId, chance) in casts)
        {
            var lv = SkillTree.Check(sd, skillId);
            if (lv <= 0 || map.Random.Next(100) >= chance) continue; // rnd_chance(chance, 100)
            UnitSkill.CastEndPos2(map, src, target.X, target.Y, skillId, lv, tick, 0);
            ThirdJobExtras.AutocastAfter(map, src, skillId, lv, tick);
        }
    }

    // ---- skills ----

    /// <summary>The area hit of the ground grenade skills: skill_castend_damage_id with BCT_ENEMY | 1 on every char.</summary>
    private static void AreaHit(MapInstance map, Unit src, int skillId, int lv, int x, int y, int size, long tick, int flag, bool skillUnits = false)
    {
        var f = flag | SkillFlag.BctEnemy | 1;
        SkillAttack.ForEachInArea(map, x - size, y - size, x + size, y + size, src, f,
            bl => UnitSkill.CastEndDamageId(map, src, bl, skillId, lv, tick, f), skillUnits);
    }

    /// <summary>The splash of the targeted gun skills around the target with SD_SPLASH | 1.</summary>
    private static void SplashAround(MapInstance map, Unit src, Unit target, int skillId, int lv, int size, long tick, int flag)
    {
        var f = flag | SkillFlag.BctEnemy | SkillFlag.Splash | 1;
        SkillAttack.ForEachInRange(map, target, size, src, f, bl => UnitSkill.CastEndDamageId(map, src, bl, skillId, lv, tick, f));
    }

    /// <summary>NW_BASIC_GRENADE (basicgrenade.cpp).</summary>
    public sealed class BasicGrenade() : WeaponSkillImpl(NW_BASIC_GRENADE)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag) =>
            AreaHit(map, src, SkillId, lv, x, y, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), tick, flag);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1500 + 2100 * lv;
            ratio += Mastery(src) * 50;
            ratio += 5 * src.Status.Con;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>NW_GRENADES_DROPPING (grenadesdropping.cpp): a unit on a random cell, then one every unit interval.</summary>
    public sealed class GrenadesDropping() : SkillImpl(NW_GRENADES_DROPPING)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            var splash = sk.GetSplash(lv);
            var tmpx = x - splash + map.Random.Next(2 * splash + 1); // rnd_value(x - splash, x + splash)
            var tmpy = y - splash + map.Random.Next(2 * splash + 1);
            SkillUnits.Place(map, src, SkillId, lv, tmpx, tmpy, tick, flag);
            var interval = Math.Max(1, sk.UnitInterval);
            for (var i = 0; i <= sk.GetTime(lv) / interval; i++)
                SkillTimers.Add(map, src, tick + (long)i * interval, 0, x, y, SkillId, lv, 0, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 550 + 850 * lv;
            ratio += Mastery(src) * 30;
            ratio += 5 * src.Status.Con;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>NW_GRENADE_FRAGMENT (grenadefragment.cpp): levels 1-6 pick an element, level 7 clears it.</summary>
    public sealed class GrenadeFragment() : SkillImpl(NW_GRENADE_FRAGMENT)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? -1;
            if (type >= 0) StatusChange.End(map, src, type);
            if (lv < 7)
                StatusChange.ScStart1(map, src, target, NightWatchSc.GrenadeFragment1 - 1 + lv, 100, lv, UnitSkill.Time(map, SkillId, lv));
            else if (lv == 7)
                for (var t = NightWatchSc.GrenadeFragment1; t <= NightWatchSc.GrenadeFragment6; t++) StatusChange.End(map, src, t);
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    /// <summary>NW_HASTY_FIRE_IN_THE_HOLE (hastyfireinthehole.cpp): three blasts, each a cell wider, 300 ms apart.</summary>
    public sealed class HastyFireInTheHole() : WeaponSkillImpl(NW_HASTY_FIRE_IN_THE_HOLE)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            if ((flag & 1) != 0) i++;
            if ((flag & 2) != 0) i++;
            AreaHit(map, src, SkillId, lv, x, y, i, tick, flag);
            if ((flag & 1) != 0) return;
            SkillTimers.Add(map, src, tick + 300, 0, x, y, SkillId, lv, 0, flag | 1 | NoConsumeReq);
            SkillTimers.Add(map, src, tick + 600, 0, x, y, SkillId, lv, 0, flag | 3 | NoConsumeReq);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1500 + 1500 * lv;
            ratio += Mastery(src) * 20;
            ratio += 5 * src.Status.Con;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>NW_INTENSIVE_AIM (intensiveaim.cpp): a toggle; the count restarts either way.</summary>
    public sealed class IntensiveAim() : SkillImpl(NW_INTENSIVE_AIM)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = map.Data!.Skills.Get(SkillId)?.Sc ?? NightWatchSc.IntensiveAim;
            EndAimCount(map, src);
            if (target.Sc.Has(type)) StatusChange.End(map, target, type);
            else StatusChange.ScStart1(map, src, target, type, 100, lv, UnitSkill.Time(map, SkillId, lv));
            UnitSkill.NoDamage(map, src, src, SkillId, lv);
        }
    }

    /// <summary>NW_MAGAZINE_FOR_ONE (magazineforone.cpp).</summary>
    public sealed class MagazineForOne() : WeaponSkillImpl(NW_MAGAZINE_FOR_ONE)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (Weapon1(src) == WGatling) d.Div += 4;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            EndAimCount(map, src);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 250 + 500 * lv;
            ratio += 5 * src.Status.Con;
            ratio += AimCount(src.Unit) * 100 * lv;
            if (Weapon1(src) == WRevolver) ratio += 50 + 300 * lv;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>NW_MIDNIGHT_FALLEN (midnightfallen.cpp): wider with a gatling gun or a grenade launcher.</summary>
    public sealed class MidnightFallen() : WeaponSkillImpl(NW_MIDNIGHT_FALLEN)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            if (src is Player sd)
            {
                if (sd.Status.Weapon == WGatling) splash += 1;
                else if (sd.Status.Weapon == WGrenade) splash += 2;
            }
            AreaHit(map, src, SkillId, lv, x, y, splash, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 2500 + 850 * lv;
            if (src.Player is not null && src.Unit.Sc.Has(NightWatchSc.HiddenCard))
                ratio += Weapon1(src) switch { WGatling => 200 * lv, WGrenade => 340 * lv, WShotgun => 400 * lv, _ => 0 };
            ratio += 5 * src.Status.Con;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>NW_MISSION_BOMBARD (missionbombard.cpp): a big first blast (SKILL_ALTDMG_FLAG), a unit and random blasts.</summary>
    public sealed class MissionBombard() : WeaponSkillImpl(NW_MISSION_BOMBARD)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var sk = map.Data!.Skills.Get(SkillId)!;
            AreaHit(map, src, SkillId, lv, x, y, sk.GetSplash(lv), tick, flag | AltDmg, skillUnits: true);
            SkillUnits.Place(map, src, SkillId, lv, x, y, tick, flag);
            var interval = Math.Max(1, sk.UnitInterval);
            for (var i = 1; i <= sk.GetTime(lv) / interval; i++)
                SkillTimers.Add(map, src, tick + (long)i * interval, 0, x, y, SkillId, lv, 0, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if ((mflag & AltDmg) != 0)
            {
                ratio += -100 + 5000 + 1800 * lv;
                ratio += Mastery(src) * 100;
            }
            else
            {
                ratio += -100 + 800 + 200 * lv;
                ratio += Mastery(src) * 30;
            }
            ratio += 5 * src.Status.Con;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>NW_ONLY_ONE_BULLET (onlyonebullet.cpp).</summary>
    public sealed class OnlyOneBullet() : WeaponSkillImpl(NW_ONLY_ONE_BULLET)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            EndAimCount(map, src);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1200 + 3000 * lv;
            ratio += 5 * src.Status.Con;
            ratio += AimCount(src.Unit) * 350 * lv;
            if (Weapon1(src) == WRevolver) ratio += 400 * lv;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>NW_SPIRAL_SHOOTING (spiralshooting.cpp): a splash around the target, wider with a grenade launcher.</summary>
    public sealed class SpiralShooting() : SkillImpl(NW_SPIRAL_SHOOTING)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (Weapon1(src) == WGrenade) d.Div += 1;
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
                return;
            }
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            if (src is Player sd && sd.Status.WeaponType1 == WGrenade) splash += 2;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SplashAround(map, src, target, SkillId, lv, splash, tick, flag);
            EndAimCount(map, src);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1200 + 1700 * lv;
            ratio += 5 * src.Status.Con;
            ratio += AimCount(src.Unit) * 150 * lv;
            if (Weapon1(src) == WRifle) ratio += 200 + 1100 * lv;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>NW_THE_VIGILANTE_AT_NIGHT (thevigilanteatnight.cpp): a self-centred splash, 11x11 with a gatling gun.</summary>
    public sealed class TheVigilanteAtNight() : SkillImpl(NW_THE_VIGILANTE_AT_NIGHT)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv)
        {
            if (Weapon1(src) == WGatling) d.Div += 3;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            SkillAttack.AreaTemp[0] = 0;
            SkillAttack.AreaTemp[1] = target.Id;
            SkillAttack.AreaTemp[2] = 0;
            if (src is Player { Status.WeaponType1: WGatling })
            {
                i = 5; // 11x11
                UnitSkill.NoDamage(map, src, target, NW_THE_VIGILANTE_AT_NIGHT_GUN_GATLING, lv);
            }
            else UnitSkill.NoDamage(map, src, target, NW_THE_VIGILANTE_AT_NIGHT_GUN_SHOTGUN, lv);
            SplashAround(map, src, target, SkillId, lv, i, tick, flag);
            EndAimCount(map, src);
        }

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0) SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (Weapon1(src) == WGatling)
            {
                ratio += -100 + 350 * lv;
                ratio += AimCount(src.Unit) * 100 * lv;
            }
            else
            {
                ratio += -100 + 850 + 800 * lv;
                ratio += AimCount(src.Unit) * 200 * lv;
            }
            ratio += 5 * src.Status.Con;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>NW_WILD_FIRE (wildfire.cpp): a ground splash, wider with a grenade launcher.</summary>
    public sealed class WildFire() : WeaponSkillImpl(NW_WILD_FIRE)
    {
        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            if (src is Player { Status.Weapon: WGrenade }) i += 2;
            AreaHit(map, src, SkillId, lv, x, y, i, tick, flag);
            EndAimCount(map, src);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 1500 + 3450 * lv;
            ratio += 5 * src.Status.Con;
            ratio += AimCount(src.Unit) * 500 * lv;
            if (Weapon1(src) == WShotgun) ratio += 100 * lv;
            LvlDmod(src, ref ratio);
        }
    }

    /// <summary>NW_WILD_SHOT (wildshot.cpp): a splash around the target, wider with a rifle.</summary>
    public sealed class WildShot() : SkillImpl(NW_WILD_SHOT)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if ((flag & 1) != 0)
            {
                SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
                return;
            }
            var splash = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            if (src is Player { Status.WeaponType1: WRifle }) splash += 1;
            UnitSkill.NoDamage(map, src, target, SkillId, lv, true);
            SplashAround(map, src, target, SkillId, lv, splash, tick, flag);
        }

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            ratio += -100 + 850 + 230 * lv;
            if (src.Player is not null && src.Unit.Sc.Has(NightWatchSc.HiddenCard))
                ratio += Weapon1(src) switch { WRevolver => 100 * lv, WRifle => 150 * lv, _ => 0 };
            ratio += 5 * src.Status.Con;
            LvlDmod(src, ref ratio);
        }
    }
}
