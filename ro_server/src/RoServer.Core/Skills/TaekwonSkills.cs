// Taekwon (TK_) and Star Gladiator (SG_) skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/taekwon/skill_factory_taekwon.cpp (which class each skill is),
//   run.cpp, stormkick.cpp, downkick.cpp, turnkick.cpp, counter.cpp, jumpkick.cpp, highjump.cpp, sevenwind.cpp,
//   mission.cpp, warmthofthesun/moon/stars.cpp, feelingthesunmoonandstars.cpp, hatredofthesunmoonandstars.cpp;
//   skill.cpp:1225-1255 (a normal attack in a stance may open the kick: SC_COMBO), 2398-2425 (skill_combo for the
//   kicks), 5066-5069 (a running TK_JUMPKICK), 6832-6856 (UNT_DUMMYSKILL of the warm skills), 8478-8521 (the
//   castbegin checks), 9401-9418 (warm), 8618-8645 (comfort, fusion), 12018-12027 (warm group end);
//   status.cpp:6773 (SC_SPURT STR), 11553-11561 (SC_RUN), 11632-11642 (comfort values), 13302-13320 (SC_COMBO start
//   of the kicks), 13538-13560 (SC_RUN end, SC_SPURT); unit.cpp:1016-1036 (unit_run_hit), 1043-1104 (unit_run),
//   2995-3014 (unit_cancel_combo); battle.cpp:1596-1604 (SC_DODGE), 5659-5664 (the kicks + 10 * TK_RUN bare-handed);
//   pc.cpp:717-722 (sg_info), 2324-2346 (pc_set_hate_mob), 2392-2404 (feel / hate load); date.cpp:136-158 (the days);
//   clif.cpp:10223-10277 (ZC_STARSKILL), 15650-15686 (ZC_STARPLACE / CZ_AGREE_STARPLACE).
// The feel map is stored as rathena stores it: the db/map_index.txt index (clif.cpp:15660-15662, pc.cpp:2394-2402;
// Data/MapIndexDb.cs). An instance map has no index here, so it cannot be felt.
// Fame (Social/Fame.cs): a Taekwon on the fame list keeps the kick window open from kick to kick (skill.cpp:2416-2423)
// and, as a ranker of base level taekwon_ranker_min_lv, may use any kick of the window (skill.cpp:8520); a mission
// completed gives fame_taekwon_mission points (mob.cpp:3566). The ranker skill tree and HP / SP are in
// Skills/SkillTree.cs and Status/StatusCalcPort.cs.
// Passives: TK_POWER (battle.cpp:4216-4222), SG_DEVIL ASPD (status.cpp:2390-2391), SG_KNOWLEDGE (clif.cpp:10930-10935,
//   status.cpp:3684-3685), SG_FRIEND (skill.cpp:2447-2449, 2932-2937, party.cpp:1145-1172, battle.cpp:7274-7277),
//   SG_*_BLESS exp (mob.cpp:3093-3100), TK_MISSION kills (mob.cpp:3557-3573). TK_HPTIME / TK_SPTIME are in
//   Status/NaturalHeal.cs.
// SG_*_ANGER: + (base level + DEX + LUK [+ STR]) / (12 - 3 * lv) % against the hated class, in RENEWAL at most 25 % a level
// and on all the ATK parts (AngerRate, battle.cpp:4675-4710). taekwon_mission_mobname 1 reads the mob Race2 (MissionKill).
// SC_FUSION: always hits and ignores DEF (WeaponAttack.IsHitting / IgnoresDef, battle.cpp:3244-3245, 3340-3341) and
// costs HP on each weapon hit (FusionCost, 5224-5234).
using RoServer.Core.Battle;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Skills;

/// <summary>status.hpp sc_type of the Taekwon, Star Gladiator and Soul Linker statuses.</summary>
public static class TaekwonSc
{
    public const int ReadyStorm = 138, ReadyDown = 139, ReadyTurn = 140, ReadyCounter = 141, Dodge = 142, Run = 143,
        ShadowWeapon = 144, Adrenaline2 = 145, GhostWeapon = 146, Kaahi = 148, Kaupe = 149, OneHand = 150, Preserve = 151,
        Spurt = 183, Spirit = 184, Warm = 216, SunComfort = 217, MoonComfort = 218, StarComfort = 219, Fusion = 220,
        SkillRateUp = 221, Ske = 222, Kaite = 223, Swoo = 224, Ska = 225, Miracle = 227, Knowledge = 238, Sma = 239,
        AspdPotion2 = 57, Aspersio = 37, SevenWind = 274, NoAction = 1027;
}

public static class TaekwonSkills
{
    public const int TK_RUN = 411, TK_READYSTORM = 412, TK_STORMKICK = 413, TK_READYDOWN = 414, TK_DOWNKICK = 415,
        TK_READYTURN = 416, TK_TURNKICK = 417, TK_READYCOUNTER = 418, TK_COUNTER = 419, TK_DODGE = 420, TK_JUMPKICK = 421,
        TK_HPTIME = 422, TK_SPTIME = 423, TK_POWER = 424, TK_SEVENWIND = 425, TK_HIGHJUMP = 426, TK_MISSION = 493;
    public const int SG_FEEL = 427, SG_SUN_WARM = 428, SG_MOON_WARM = 429, SG_STAR_WARM = 430, SG_SUN_COMFORT = 431,
        SG_MOON_COMFORT = 432, SG_STAR_COMFORT = 433, SG_HATE = 434, SG_SUN_ANGER = 435, SG_MOON_ANGER = 436,
        SG_STAR_ANGER = 437, SG_SUN_BLESS = 438, SG_MOON_BLESS = 439, SG_STAR_BLESS = 440, SG_DEVIL = 441, SG_FRIEND = 442,
        SG_KNOWLEDGE = 443, SG_FUSION = 444;

    public const string MissionIdVar = "TK_MISSION_ID", MissionCountVar = "TK_MISSION_COUNT"; // pc.hpp:62-63
    /// <summary>sg_info's variables (pc.cpp:717-722): sun, moon, star.</summary>
    public static readonly string[] FeelVars = ["PC_FEEL_SUN", "PC_FEEL_MOON", "PC_FEEL_STAR"];
    public static readonly string[] HateVars = ["PC_HATE_MOB_SUN", "PC_HATE_MOB_MOON", "PC_HATE_MOB_STAR"];

    public static void Register(Action<SkillImpl> add)
    {
        add(new RunSkill());
        foreach (var id in new[] { TK_READYSTORM, TK_READYDOWN, TK_READYTURN, TK_READYCOUNTER, TK_DODGE })
            add(new StatusSkillImpl(id, true));
        add(new StormKick());
        add(new Kick(TK_DOWNKICK, 60, sc: Sc.Stun));
        add(new TurnKick());
        add(new Kick(TK_COUNTER, 90, 30));
        add(new JumpKick());
        add(new HighJump());
        add(new SevenWind());
        add(new Mission());
        foreach (var id in new[] { SG_SUN_WARM, SG_MOON_WARM, SG_STAR_WARM }) add(new Warm(id));
        foreach (var id in new[] { SG_SUN_COMFORT, SG_MOON_COMFORT, SG_STAR_COMFORT }) add(new Comfort(id));
        add(new Fusion());
        add(new Feel());
        add(new Hate());
    }

    // ---- day rules (date.cpp:136-158) ----

    public static bool IsDayOfSun(DateTime now) => now.DayOfYear % 2 == 0;
    public static bool IsDayOfMoon(DateTime now) => now.DayOfYear % 2 == 1;
    public static bool IsDayOfStar(DateTime now) => now.DayOfYear % 5 == 0;
    public static bool IsDay(int pos, DateTime now) => pos switch { 0 => IsDayOfSun(now), 1 => IsDayOfMoon(now), _ => IsDayOfStar(now) };

    /// <summary>The value kept in PC_FEEL_*: map_id2index, the map's db/map_index.txt index (0 = not listed).</summary>
    public static int FeelIndex(MapInstance map) => map.Data?.MapIndex.IndexOf(map.Name) ?? 0;

    /// <summary>sd->feel_map[pos]: the saved map's value, 0 = none.</summary>
    public static int FeelMap(MapInstance map, Player sd, int pos) =>
        map.World?.CharVariables is { } v ? (int)v.GetNum(sd.CharId, FeelVars[pos]) : 0;

    /// <summary>sd->hate_mob[pos]: the hated class, -1 = none.</summary>
    public static int HateMob(MapInstance map, Player sd, int pos) =>
        map.World?.CharVariables is { } v ? (int)v.GetNum(sd.CharId, HateVars[pos]) - 1 : -1;

    /// <summary>skill_counter_additional_effect: a Star Gladiator's Miracle of the Sun, Moon and Stars, 0.005 % a hit, less with AGI above 46.</summary>
    // Ported from rathena src/map/skill.cpp:1742-1748 (commit 1c33058), GPL-3.0
    public static void TryMiracle(MapInstance map, Unit src)
    {
        if (src is not Player sd || map.Data is not { } data || data.Jobs.Get(sd.Character.Class) is not { } job
            || !data.Jobs.IsJob(job.MapId, Data.JobDb.SecondMask, "STAR_GLADIATOR")
            || map.World?.MapFlags.On(map.Name, Battle.Pvp.MfNoSunMoonStarMiracle) == true) return;
        if (map.Random.Next(20000) >= data.Battle.Get("sg_miracle_skill_ratio", 1) || map.Random.Next(Math.Max(1, sd.Status.Agi)) >= 46) return;
        StatusChange.ScStart1(map, sd, sd, TaekwonSc.Miracle, 100, 1, data.Battle.Get("sg_miracle_skill_duration", 3600000));
    }

    /// <summary>The Anger of the Sun, Moon and Stars against a hated target: the % added to every ATK part. A Miracle takes any target for the star's.</summary>
    // Ported from rathena src/map/battle.cpp:4675-4710 (battle_attack_sc_bonus) (commit 1c33058), GPL-3.0
    public static int AngerRate(Player sd, Unit target, int str, int dex, int luk)
    {
        if (SkillTree.Check(sd, SG_SUN_ANGER) <= 0 && SkillTree.Check(sd, SG_MOON_ANGER) <= 0 && SkillTree.Check(sd, SG_STAR_ANGER) <= 0) return 0;
        var pos = sd.Sc.Has(TaekwonSc.Miracle) ? 2 : -1;
        if (pos < 0 && sd.Map is { } map)
            for (var i = 0; i < 3 && pos < 0; i++)
                if (HateMob(map, sd, i) == ClassOf(target)) pos = i;
        if (pos < 0) return 0;
        var lv = SkillTree.Check(sd, pos switch { 0 => SG_SUN_ANGER, 1 => SG_MOON_ANGER, _ => SG_STAR_ANGER });
        if (lv <= 0) return 0;
        var rate = sd.Character.BaseLevel + dex + luk;
        if (pos == 2) rate += str; // SG_STAR_ANGER has STR in its formula too
        if (lv < 4) rate /= 12 - 3 * lv;
        return Math.Min(rate, 25 * lv); // RENEWAL: (skill level x 25) %
    }

    /// <summary>status_get_class of a player or a monster.</summary>
    private static int ClassOf(Unit u) => u switch { Mob m => m.Data.Id, Player p => p.Character.Class, _ => int.MinValue };

    public static bool OnFeelMap(MapInstance map, Player sd, int pos) => FeelMap(map, sd, pos) is var f and not 0 && f == FeelIndex(map);

    /// <summary>clif_starskill: ZC_STARSKILL (0x20e).</summary>
    public static void StarSkill(Player sd, string name, int monsterId, int star, int result) =>
        sd.Send(new ZcStarskill { MapName = BattlegroundQueues.Name24(name), MonsterId = (uint)monsterId, Star = (byte)star, Result = (byte)result });

    // ---- the kicks and their stances ----

    /// <summary>skill_additional_effect's normal-attack part: a stance may open its kick (skill.cpp:1225-1255).</summary>
    public static void StanceTrigger(MapInstance map, Player sd)
    {
        var sc = sd.Sc;
        if (sc.Empty) return;
        var s = Combat.StatusOf(sd);
        var tick = Math.Max(0, 2000 - 4 * s.Agi - 2 * s.Dex);
        int kick;
        var rate = 15;
        if (sc.Has(TaekwonSc.ReadyStorm)) kick = TK_STORMKICK;
        else if (sc.Has(TaekwonSc.ReadyDown)) kick = TK_DOWNKICK;
        else if (sc.Has(TaekwonSc.ReadyTurn)) kick = TK_TURNKICK;
        else if (sc.Has(TaekwonSc.ReadyCounter))
        {
            kick = TK_COUNTER;
            rate = 20;
            if (sc.Get(TaekwonSc.SkillRateUp) is { Val1: TK_COUNTER } up) // SG_FRIEND
            {
                rate += rate * up.Val2 / 100;
                StatusChange.End(map, sd, TaekwonSc.SkillRateUp);
            }
        }
        else return;
        if (map.Random.Next(100) < rate) StartKickWindow(map, sd, kick, 0, 2, tick);
    }

    /// <summary>sc_start4(SC_COMBO, kick, target, 2, 0, tick) with the status.cpp:13302-13320 start.</summary>
    public static void StartKickWindow(MapInstance map, Unit src, int kick, int targetId, int val3, long tick)
    {
        if (!StatusChange.Start(map, src, src, MonkSc.Combo, 10000, kick, targetId, val3, 0, tick, ScStart.NoAvoid)) return;
        if (kick == TK_JUMPKICK) { Combo.ToggleInf(map, src, kick, InfSelfSkill); return; }
        // the skill_combo_toggle_inf(TK_JUMPKICK, INF_PASSIVE_SKILL) of the kicks is left out (Combo.SkillInfo takes 0 as the database inf)
        UnitSkill.NoDamage(map, src, src, kick switch
        {
            TK_STORMKICK => TK_READYSTORM, TK_DOWNKICK => TK_READYDOWN, TK_TURNKICK => TK_READYTURN, _ => TK_READYCOUNTER,
        }, 1);
    }

    /// <summary>skill_is_combo for the kicks (skill.cpp:2331-2351).</summary>
    public static bool IsKick(int skillId) => skillId is TK_STORMKICK or TK_DOWNKICK or TK_TURNKICK or TK_COUNTER or TK_JUMPKICK;

    /// <summary>skill_combo for the kicks (skill.cpp:2414-2425): a fame-ranked Taekwon's window stays open, others' closes.</summary>
    public static bool EndsKickWindow(MapInstance map, Unit src, int skillId)
    {
        if (skillId is not (TK_STORMKICK or TK_DOWNKICK or TK_TURNKICK or TK_COUNTER)) return false;
        if (src is Player sd && src.Sc.Get(MonkSc.Combo) is { } sce && Social.Fame.RankOf(sd, sd.CharId, Social.FameRank.Taekwon) > 0)
        {
            sce.Val1 = skillId; // Update combo-skill
            sce.Val3 = skillId;
            StatusChange.Refresh(map, src, sce, sce.Val4 > 0 ? sce.Val4 : sce.Total); // Extend combo time (val4: TK combo time, status.cpp:11547)
            return true;
        }
        CancelCombo(map, src);
        return true;
    }

    /// <summary>unit_cancel_combo (unit.cpp:2995-3014).</summary>
    public static void CancelCombo(MapInstance map, Unit bl)
    {
        if (!StatusChange.End(map, bl, MonkSc.Combo)) return;
        bl.AttackableTime = map.Now + Combat.StatusOf(bl).Amotion;
    }

    /// <summary>The kick checks of skill_check_condition_castbegin (skill.cpp:8494-8521).</summary>
    public static bool CheckKick(MapInstance map, Player sd, int skillId)
    {
        if (IsSoulLinker(map, sd)) { UnitSkill.Fail(sd, skillId); return false; }
        if (skillId is TK_READYCOUNTER or TK_READYDOWN or TK_READYSTORM or TK_READYTURN or TK_JUMPKICK) return true;
        if (sd.Sc.Get(MonkSc.Combo) is not { } c || c.Val1 == TK_JUMPKICK) return false; // the window must be open
        if (c.Val3 != 0 && c.Val3 != 2) // a kick chain: do not repeat a kick
        {
            if (c.Val3 != skillId) return true;
            StatusChange.End(map, sd, MonkSc.Combo);
            return false;
        }
        if (c.Val1 != skillId && (map.Data is not { } data || !Social.Fame.IsTaekwonRanker(sd, data))) { CancelCombo(map, sd); return false; } // skill.cpp:8520
        return true;
    }

    public static bool IsSoulLinker(MapInstance map, Player sd) =>
        map.Data!.Jobs.IsJob(sd.Character.Class is var c && map.Data.Jobs.Get(c) is { } j ? j.MapId : 0, Data.JobDb.SecondMask, "SOUL_LINKER");

    /// <summary>battle.cpp:5659-5664: the four kicks get 10 * TK_RUN bare-handed.</summary>
    public static int KickAtkAdd(Player? sd, int skillId) =>
        sd is not null && skillId is TK_DOWNKICK or TK_STORMKICK or TK_TURNKICK or TK_COUNTER
        && sd.Status.WeaponType1 == WFist && sd.Status.WeaponType2 == WFist ? 10 * SkillTree.Check(sd, TK_RUN) : 0;

    /// <summary>mob_dead (mob.cpp:3093-3100): SG_SUN/MOON/STAR_BLESS give + 10 / 10 / 20 % exp per level for the hated
    /// monster on its day; under SC_MIRACLE every monster counts as the Star target.</summary>
    public static int BlessExpBonus(MapInstance map, Player sd, int mobClass)
    {
        int i;
        if (sd.Sc.Has(TaekwonSc.Miracle)) i = 2;
        else
        {
            var anyDay = map.Data?.Battle.Get("allow_skill_without_day", 0) != 0;
            for (i = 0; i < 3; i++)
                if (HateMob(map, sd, i) == mobClass && (anyDay || IsDay(i, WallClock.Of(map).LocalNow()))) break;
        }
        if (i >= 3 || SkillTree.Check(sd, SG_SUN_BLESS + i) is not (var lv and > 0)) return 0;
        return (i == 2 ? 20 : 10) * lv;
    }

    /// <summary>battle_calc_skill_base_damage, RENEWAL (battle.cpp:4216-4222): TK_POWER raises the base damage of every
    /// weapon hit that goes through the default case (normal attacks included) by 20% per level.</summary>
    public static int PowerRate(Player? sd) => sd is null ? 0 : 20 * SkillTree.Check(sd, TK_POWER);

    /// <summary>status_base_amotion_pc (status.cpp:2390-2391): SG_DEVIL adds 1 + level to the ASPD val of a Star
    /// Emperor or a Star Gladiator at the max job level.</summary>
    public static int DevilAspd(Data.JobDb jobs, Player sd)
    {
        if (SkillTree.Check(sd, SG_DEVIL) is not (var lv and > 0) || jobs.Get(sd.Character.Class) is not { } j) return 0;
        return jobs.IsJob(j.MapId, 0xffff, "STAR_EMPEROR") || sd.Character.JobLevel >= j.MaxJobLevel ? 1 + lv : 0; // MAPID_THIRDMASK
    }

    /// <summary>status_calc_pc_ (status.cpp:3684-3685): SC_KNOWLEDGE raises the max weight by val1 * 10%.</summary>
    public static int KnowledgeWeight(StatusChanges sc, int maxWeight) =>
        sc.Get(TaekwonSc.Knowledge) is { } k ? maxWeight * k.Val1 / 10 : 0;

    /// <summary>clif_parse_LoadEndAck on login (clif.cpp:10930-10935): SG_KNOWLEDGE on one of the felt maps.</summary>
    public static void KnowledgeOnLogin(MapInstance map, Player sd)
    {
        if (SkillTree.Check(sd, SG_KNOWLEDGE) is not (var lv and > 0) || FeelIndex(map) is not (var here and > 0)) return;
        if (FeelMap(map, sd, 0) == here || FeelMap(map, sd, 1) == here || FeelMap(map, sd, 2) == here)
            StatusChange.ScStart1(map, sd, sd, TaekwonSc.Knowledge, 100, lv, UnitSkill.Time(map, SG_KNOWLEDGE, lv));
    }

    /// <summary>party_skill_check for SG_FRIEND (party.cpp:1145-1172): a Taekwon's Counter Kick raises the Monks' Triple
    /// Attack rate, a Raging Thrust the linked Star Gladiators' Counter Kick rate (SC_SKILLRATE_UP).</summary>
    public static void FriendPartyCheck(MapInstance map, Player sd, int skillId, int lv)
    {
        if ((sd.Character.PartyId ?? 0) == 0 || map.Data is not { } data) return;
        foreach (var p in map.Players.ToList())
        {
            if (p.Character.PartyId != sd.Character.PartyId || data.Jobs.Get(p.Character.Class) is not { } j) continue;
            if (skillId == TK_COUNTER && data.Jobs.IsJob(j.MapId, Data.JobDb.SecondMask, "MONK") && SkillTree.Check(p, SkillIds.MO_TRIPLEATTACK) > 0)
                StatusChange.ScStart4(map, p, p, TaekwonSc.SkillRateUp, 100, SkillIds.MO_TRIPLEATTACK, 50 + 50 * lv, 0, 0, UnitSkill.Time(map, SG_FRIEND, 1));
            else if (skillId == SkillIds.MO_COMBOFINISH && data.Jobs.IsJob(j.MapId, Data.JobDb.SecondMask, "STAR_GLADIATOR")
                && p.Sc.Has(TaekwonSc.ReadyCounter) && SkillTree.Check(p, SG_FRIEND) is var friend and > 0)
                StatusChange.ScStart4(map, p, p, TaekwonSc.SkillRateUp, 100, TK_COUNTER, 50 + 50 * friend, 0, 0, UnitSkill.Time(map, SG_FRIEND, 1));
        }
    }

    /// <summary>A kick: a single-target weapon skill on the window's target.</summary>
    public class Kick(int skillId, int ratioBase, int ratioLv = 20, int sc = -1) : WeaponSkillImpl(skillId)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += ratioBase + ratioLv * lv;

        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => CheckKick(map, p, SkillId);

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            base.CastEndDamageId(map, src, target, lv, tick, flag);
            if (SkillId == TK_COUNTER && src is Player sd && SkillTree.Check(sd, SG_FRIEND) is var friend and > 0)
                FriendPartyCheck(map, sd, TK_COUNTER, friend); // skill_attack's SG_FRIEND bonus (skill.cpp:2932-2937)
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (sc >= 0) StatusChange.Start(map, src, target, sc, 3333, lv, UnitSkill.Time2(map, SkillId, lv)); // downkick.cpp: 33.33%
        }
    }

    /// <summary>TK_STORMKICK: everything around the caster (stormkick.cpp).</summary>
    public sealed class StormKick() : Kick(TK_STORMKICK, 60)
    {
        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            SkillAttack.AreaTemp[1] = 0;
            SkillAttack.ForEachInShootRange(map, src, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, SkillFlag.BctEnemy,
                t => SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, t, SkillId, lv, tick, flag));
        }
    }

    /// <summary>TK_TURNKICK: the target, then a push for the monsters around (turnkick.cpp).</summary>
    public sealed class TurnKick() : Kick(TK_TURNKICK, 90, 30)
    {
        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) => d.Blewcount = 0;

        public override void CastEndDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            SkillAttack.AreaTemp[1] = target.Id;
            if (SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag) == 0) return;
            SkillAttack.ForEachInRange(map, target, map.Data!.Skills.Get(SkillId)!.GetSplash(lv), src, flag | SkillFlag.BctEnemy | 1,
                t => { if (t is Mob) UnitSkill.CastEndNoDamageId(map, src, t, SkillId, lv, tick, flag | SkillFlag.BctEnemy | 1); });
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (SkillAttack.AreaTemp[1] == target.Id) return;
            Knockback.Blown(map, src, target, map.Data!.Skills.Get(SkillId)!.GetBlewCount(lv), -1, BlownFlag.None);
            SkillAttack.AdditionalEffect(map, src, target, SkillId, lv, (int)BattleFlagType.Misc, DamageLevel.Def, tick);
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if ((attackType & (int)BattleFlagType.Misc) == 0) return;
            StatusChange.Start(map, src, target, Sc.Stun, 200, lv, UnitSkill.Time(map, SkillId, lv));
            StatusChange.ScStart1(map, src, target, TaekwonSc.NoAction, 100, 1, UnitSkill.Time2(map, SkillId, lv));
        }
    }

    /// <summary>TK_JUMPKICK (jumpkick.cpp): jump to the target, end its soul links; stronger in a combo or while running.</summary>
    public sealed class JumpKick() : SkillImpl(TK_JUMPKICK)
    {
        [ThreadStatic] private static bool _running;

        public override bool CheckCastBegin(MapInstance map, Player p, int lv) => CheckKick(map, p, SkillId);

        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            if (src.Unit.Sc.Get(MonkSc.Combo) is { Val1: TK_JUMPKICK }) ratio += -100 + 4 * src.Level; // Tumble
            else if (_running)
            {
                ratio += -100 + 4 * src.Level;
                if (src.Unit.Sc.Has(TaekwonSc.Spurt)) ratio *= 2;
            }
            else ratio += -70 + 10 * lv;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv)
        {
            if (target is not Player dst || IsSoulLinker(map, dst) || dst.Sc.Has(TaekwonSc.Preserve)) return;
            foreach (var type in new[] { TaekwonSc.Spirit, TaekwonSc.Adrenaline2, TaekwonSc.Kaite, TaekwonSc.Kaahi, TaekwonSc.OneHand,
                         TaekwonSc.AspdPotion2, SoulReaperSc.SoulGolem, SoulReaperSc.SoulShadow, SoulReaperSc.SoulFalcon, SoulReaperSc.SoulFairy })
                StatusChange.End(map, target, type);
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            _running = false;
            if (src.Sc.Has(TaekwonSc.Run)) // skill.cpp:5066-5069
            {
                EndRun(map, src, false);
                _running = true;
            }
            if (SkillAttack.CheckTarget(src, target, SkillFlag.BctEnemy))
            {
                if (Knockback.MovePos(map, src, target.X, target.Y, true, true))
                {
                    SkillAttack.Attack(map, BattleFlagType.Weapon, src, src, target, SkillId, lv, tick, flag);
                    Knockback.Blown(map, src);
                }
            }
            else if (src is Player sd) UnitSkill.Fail(sd, SkillId, (SkillFail)10);
            _running = false;
        }
    }

    // ---- TK_RUN ----

    /// <summary>TK_RUN (run.cpp): toggle SC_RUN; the run starts with the status.</summary>
    public sealed class RunSkill() : SkillImpl(TK_RUN)
    {
        public override void BeforeCast(MapInstance map, Unit src, Unit target, int lv, ref int casttime) => casttime = -1; // unit.cpp:2410-2412

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (target.Sc.Has(TaekwonSc.Run))
            {
                UnitSkill.NoDamage(map, src, target, SkillId, lv, StatusChange.End(map, target, TaekwonSc.Run));
                return;
            }
            // status.cpp:13255-13261: the status start runs unit_run, so the move goes out before the skill packet
            var ok = StatusChange.ScStart4(map, src, target, TaekwonSc.Run, 100, lv, (int)target.Dir, 0, 0, 0);
            if (ok) Run(map, target);
            UnitSkill.NoDamage(map, src, target, SkillId, lv, ok);
            if (src is Player sd && sd.Map == map) map.WalkOk(sd); // run.cpp:24-25: aegis resends the walk ok after the skill packet
        }
    }

    public static bool IsRunning(Unit u) => u.Sc.Has(TaekwonSc.Run);

    /// <summary>unit_run for SC_RUN (unit.cpp:1043-1104): straight on until a wall or a unit, then bounce back.</summary>
    public static bool Run(MapInstance map, Unit bl)
    {
        if (bl.Sc.Get(TaekwonSc.Run) is not { } sce) return false;
        if (!Combat.CanMove(bl, map.Now)) { StatusChange.End(map, bl, TaekwonSc.Run); return false; }
        int dx = PathSearchPort.DirX[sce.Val2 & 7], dy = PathSearchPort.DirY[sce.Val2 & 7];
        int tx = bl.X, ty = bl.Y, i;
        for (i = 0; i < MapInstance.AreaSize; i++)
        {
            if (!map.Cells.Walkable(tx + dx, ty + dy)) break;
            if (map.UnitsInRange(tx + dx, ty + dy, 0).Any(u => u.X == tx + dx && u.Y == ty + dy && !u.IsDead && u is Player or Mob or Npc)) break;
            tx += dx;
            ty += dy;
        }
        if ((tx == bl.X && ty == bl.Y) || tx == bl.X + 1 || ty == bl.Y + 1 || tx == bl.X - 1 || ty == bl.Y - 1)
        {
            RunHit(map, bl, sce);
            return false;
        }
        if (map.WalkTo(bl, tx, ty)) return true;
        do { tx -= dx; ty -= dy; } while (--i > 0 && !map.WalkTo(bl, tx, ty));
        if (i == 0) { RunHit(map, bl, sce); return false; }
        return true;
    }

    /// <summary>unit_run_hit for SC_RUN (unit.cpp:1016-1036): end the run and bounce back.</summary>
    private static void RunHit(MapInstance map, Unit bl, StatusChangeEntry sce)
    {
        var lv = sce.Val1;
        const int EfstTing = 134; // status.hpp efst_type
        StatusChange.Icon(map, bl, EfstTing, true, 0, 0, 0, 0); // unit.cpp:1023-1024: bounce back from the wall
        EndRun(map, bl, false);
        Knockback.Blown(map, bl, bl, map.Data!.Skills.Get(TK_RUN)?.GetBlewCount(lv) ?? 0, (int)bl.Dir, BlownFlag.None);
        StatusChange.Icon(map, bl, EfstTing, false, 0, 0, 0, 0); // unit.cpp:1032
    }

    /// <summary>unit_walktoxy_timer (unit.cpp:751-753): a running unit at the end of its path keeps running.</summary>
    public static bool KeepRunning(MapInstance map, Unit bl) => IsRunning(bl) && Run(map, bl);

    [ThreadStatic] private static bool _noSpurt;

    /// <summary>ud->state.running = 0 then status_change_end(SC_RUN): no Spurt when the run was cut.</summary>
    public static bool EndRun(MapInstance map, Unit bl, bool spurt)
    {
        _noSpurt = !spurt;
        try { return StatusChange.End(map, bl, TaekwonSc.Run); }
        finally { _noSpurt = false; }
    }

    /// <summary>status_change_end of SC_RUN (status.cpp:13538-13560): stop, and Spurt after a short level 7+ run bare-handed.</summary>
    public static void RunEnded(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        var spurt = !_noSpurt;
        if (bl.IsWalking) Combat.StopWalking(map, bl, StopFlag.FixPos);
        var start = ((long)e.Val4 << 32) | (uint)e.Val3;
        if (spurt && e.Val1 >= 7 && map.Now - start <= 1000
            && (bl is not Player sd || (sd.Status.WeaponType1 == WFist && sd.Status.WeaponType2 == WFist)))
            StatusChange.ScStart1(map, bl, bl, TaekwonSc.Spurt, 100, e.Val1, UnitSkill.Time2(map, TK_RUN, e.Val1));
    }

    /// <summary>TK_HIGHJUMP (highjump.cpp): jump forward 2 cells a level (4/3 diagonally).</summary>
    public sealed class HighJump() : SkillImpl(TK_HIGHJUMP)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var dir = (int)src.Dir;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (map.World is { } w && w.MapFlags.On(map.Name, MapFlags.NoTeleport)
                && !(w.MapFlags.On(map.Name, MapFlags.Battleground) || WoeBattle.FlagGvg(w, map.Name))) return;
            int x, y;
            if (dir % 2 != 0) { x = src.X + PathSearchPort.DirX[dir] * (lv * 4) / 3; y = src.Y + PathSearchPort.DirY[dir] * (lv * 4) / 3; }
            else { x = src.X + PathSearchPort.DirX[dir] * lv * 2; y = src.Y + PathSearchPort.DirY[dir] * lv * 2; }
            int x1 = x + PathSearchPort.DirX[dir], y1 = y + PathSearchPort.DirY[dir];
            if (FreeCell(map, x, y) && FreeCell(map, x1, y1) && Knockback.MovePos(map, src, x, y, true, false)) Knockback.Blown(map, src);
        }
    }

    /// <summary>!map_count_oncell(BL_PC|BL_NPC|BL_MOB) &amp;&amp; CELL_CHKREACH; a dynamic NPC is not counted (map.cpp:659).</summary>
    public static bool FreeCell(MapInstance map, int x, int y) =>
        map.Cells.Walkable(x, y) && !map.UnitsInRange(x, y, 0).Any(u => u.X == x && u.Y == y && !u.IsDead && u is Player or Mob or Npc { OwnerCharId: 0 });

    /// <summary>TK_SEVENWIND (sevenwind.cpp): the level's element as an endow, and SC_SEVENWIND.</summary>
    public sealed class SevenWind() : SkillImpl(TK_SEVENWIND)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var type = (map.Data!.Skills.Get(SkillId)?.GetElement(lv) ?? 0) switch
            {
                2 => SageSc.EarthWeapon, 4 => SageSc.WindWeapon, 1 => SageSc.WaterWeapon, 3 => SageSc.FireWeapon,
                8 => TaekwonSc.GhostWeapon, 7 => TaekwonSc.ShadowWeapon, 6 => TaekwonSc.Aspersio, _ => -1,
            };
            var time = UnitSkill.Time(map, SkillId, lv);
            UnitSkill.NoDamage(map, src, target, SkillId, lv, type >= 0 && StatusChange.ScStart1(map, src, target, type, 100, lv, time));
            StatusChange.ScStart1(map, src, target, TaekwonSc.SevenWind, 100, lv, time);
        }
    }

    /// <summary>The element of SC_SHADOWWEAPON / SC_GHOSTWEAPON (status.cpp:8858-8859): -1 when neither.</summary>
    public static int EndowElement(StatusChanges sc) => sc.Has(TaekwonSc.ShadowWeapon) ? 7 : sc.Has(TaekwonSc.GhostWeapon) ? 8 : -1;

    /// <summary>TK_MISSION (mission.cpp): a random monster to hunt.</summary>
    public sealed class Mission() : SkillImpl(TK_MISSION)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (map.Data!.Jobs.Get(p.Character.Class) is { } j && map.Data.Jobs.IsJob(j.MapId, Data.JobDb.SecondMask, "TAEKWON")) return true;
            UnitSkill.Fail(p, SkillId); // skill.cpp:8478-8482
            return false;
        }

        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || map.World?.CharVariables is not { } vars) return;
            var mob = (int)vars.GetNum(sd.CharId, MissionIdVar);
            var count = (int)vars.GetNum(sd.CharId, MissionCountVar);
            if (mob != 0 && (count != 0 || map.Random.Next(100) != 0))
            {
                MissionInfo(map, sd, mob, count);
                UnitSkill.Fail(sd, SkillId);
                return;
            }
            var id = map.Data!.MobSummon.RandomId(Data.MobSummonDb.TaekwonMission, Data.MobSummonDb.Rmf.None, 0, map.Random);
            if (id == 0) { UnitSkill.Fail(sd, SkillId); return; }
            vars.SetNum(sd.CharId, MissionIdVar, id);
            vars.SetNum(sd.CharId, MissionCountVar, 0);
            MissionInfo(map, sd, id, 0);
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
        }
    }

    /// <summary>mob_dead's TK_MISSION part (mob.cpp:3557-3573): count the hunted kills; at 100 a new monster.
    /// sd->mission_mobid is only loaded for the Taekwon branch (pc.cpp:2376-2380); a completed mission gives fame
    /// (pc_addfame). taekwon_mission_mobname 1: any RC2_GOBLIN counts for a goblin mission; 2: the same jname.</summary>
    private const int Rc2Goblin = 1; // e_race2 RC2_GOBLIN (map.hpp:342-344)

    public static void MissionKill(MapInstance map, Player sd, Mob md, int? missionMobname = null)
    {
        if (map.World?.CharVariables is not { } vars || map.Data is not { } data) return;
        if (data.Jobs.Get(sd.Character.Class) is not { } j || !data.Jobs.IsJob(j.MapId, Data.JobDb.FirstMask, "TAEKWON")) return;
        var mission = (int)vars.GetNum(sd.CharId, MissionIdVar);
        if (mission == 0) return;
        var mobname = missionMobname ?? data.Battle.Get("taekwon_mission_mobname", 0);
        var match = mission == md.Data.Id || (data.Mobs.Get(mission) is { } mm
            && (mobname == 1 && md.Data.Race2.Contains(Rc2Goblin) && mm.Race2.Contains(Rc2Goblin) // any goblin counts (mob.cpp:3561)
                || mobname == 2 && mm.JapaneseName == md.Data.JapaneseName));
        if (!match) return;
        var count = (byte)(vars.GetNum(sd.CharId, MissionCountVar) + 1); // unsigned char mission_count
        if (count >= 100)
        {
            var next = data.MobSummon.RandomId(Data.MobSummonDb.BranchOfDeadTree,
                Data.MobSummonDb.Rmf.CheckMobLv | Data.MobSummonDb.Rmf.MobNotBoss | Data.MobSummonDb.Rmf.MobNotSpawn,
                sd.Character.BaseLevel, map.Random, id => data.Spawns.Any(sp => sp.MobId == id));
            if (next != 0)
            {
                Social.Fame.AddFame(sd, data, data.Battle.Get("fame_taekwon_mission", 1)); // mob.cpp:3566
                vars.SetNum(sd.CharId, MissionIdVar, next);
                count = 0;
                MissionInfo(map, sd, next, 0);
            }
        }
        vars.SetNum(sd.CharId, MissionCountVar, count);
    }

    /// <summary>clif_mission_info (clif.cpp:10266-10269).</summary>
    public static void MissionInfo(MapInstance map, Player sd, int mobId, int progress) =>
        StarSkill(sd, map.Data!.Mobs.Get(mobId)?.JapaneseName ?? "", mobId, progress, 20);

    // ---- Star Gladiator ----

    /// <summary>SG_*_WARM: the dummy unit around the caster that pushes and drains (warmthofthe*.cpp).</summary>
    public sealed class Warm(int skillId) : SkillImpl(skillId)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (p.Sc.Has(TaekwonSc.Warm)) { UnitSkill.NoDamage(map, p, p, SkillId, lv, false); return false; }
            if (p.Sc.Has(TaekwonSc.Miracle) || OnFeelMap(map, p, SkillId - SG_SUN_WARM)) return true;
            UnitSkill.NoDamage(map, p, p, SkillId, lv, false);
            return false;
        }

        public override void ModifyDamageData(DamageData d, BattleUnit src, BattleUnit target, int lv) =>
            d.Blewcount += (src.Unit.Map?.Random.Next(4)) ?? 0;

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            SkillUnits.ClearOwner(map, src.Id);
            if (SkillUnits.Place(map, src, SkillId, lv, src.X, src.Y, tick) is { } g)
                StatusChange.ScStart4(map, src, src, TaekwonSc.Warm, 100, lv, 0, 0, g.GroupId, UnitSkill.Time(map, SkillId, lv));
        }
    }

    /// <summary>UNT_DUMMYSKILL of the warm skills (skill.cpp:6832-6856): SP from players, a hit on monsters.</summary>
    public static bool WarmOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl, long tick)
    {
        if (g.SkillId is not (SG_SUN_WARM or SG_MOON_WARM or SG_STAR_WARM) || bl.Id == ss.Id) return false;
        if (!SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)) return true;
        if (bl is Player p)
        {
            StatusChange.Charge(map, p, 0, Math.Min(10, p.Character.Sp));
            return true;
        }
        if (bl is Mob { Data.Class: Data.MobClass.Boss } && map.Random.Next(5) < 4) return true;
        if (!StatusChange.Charge(map, ss, 0, 2)) { g.Limit = tick - g.Tick; return true; }
        SkillAttack.Attack(map, BattleFlagType.Weapon, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0);
        return true;
    }

    /// <summary>skill_delunitgroup for the warm skills (skill.cpp:12018-12027) and SC_WARM's end (status.cpp:13755-13770).</summary>
    public static void WarmEnded(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (e.Val4 != 0 && SkillUnits.Group(map, e.Val4) is { } g) SkillUnits.DelGroup(map, g);
    }

    public static void WarmGroupDeleted(MapInstance map, SkillUnitGroup g)
    {
        if (g.SkillId is not (SG_SUN_WARM or SG_MOON_WARM or SG_STAR_WARM) || map.Find(g.SrcId) is not { } src) return;
        if (src.Sc.Get(TaekwonSc.Warm) is { } w) { w.Val4 = 0; StatusChange.End(map, src, TaekwonSc.Warm); }
    }

    /// <summary>SG_*_COMFORT (a StatusSkillImpl): only on the felt map on its day, or with SC_MIRACLE.</summary>
    public sealed class Comfort(int skillId) : StatusSkillImpl(skillId)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (p.Sc.Has(TaekwonSc.Miracle)) return true;
            var i = SkillId - SG_SUN_COMFORT;
            if (OnFeelMap(map, p, i) && (map.Data!.Battle.Get("allow_skill_without_day", 0) != 0 || IsDay(i, WallClock.Of(map).LocalNow()))) return true;
            UnitSkill.Fail(p, SkillId);
            return false;
        }
    }

    /// <summary>SG_FUSION (StatusSkillImpl, toggles): costs its SP up front unless linked by SL_STAR (skill.cpp:8632-8645).</summary>
    /// <summary>
    /// SC_FUSION's HP cost on each weapon hit (battle.cpp:5224-5234): a player hitting a player loses max HP / 13, or all
    /// HP at 20% or less; any other hit costs 2% of max HP (status_zap).
    /// </summary>
    public static void FusionCost(MapInstance map, Unit src, Unit? target)
    {
        var st = Combat.StatusOf(src);
        long hp = st.MaxHp;
        if (src is Player && target is Player)
        {
            hp /= 13;
            if ((long)Combat.Hp(src) * 100 <= (long)st.MaxHp * 20) hp = Combat.Hp(src);
        }
        else hp = 2 * hp / 100;
        if (hp > 0) Combat.StatusDamage(map, null, src, (int)hp, 0); // status_zap
    }

    public sealed class Fusion() : StatusSkillImpl(SG_FUSION, true)
    {
        public override bool CheckCastBegin(MapInstance map, Player p, int lv)
        {
            if (SoulLinkerSkills.HasSpirit(p, SoulLinkerSkills.SL_STAR)) return true;
            var sp = map.Data!.Skills.Get(SkillId)!.Require.Sp[Math.Clamp(lv, 1, Data.SkillData.MaxSkillLevel) - 1];
            if (sp > 0)
            {
                if (p.Character.Sp < sp) UnitSkill.Fail(p, SkillId, SkillFail.SpInsufficient);
                else StatusChange.Charge(map, p, 0, sp);
            }
            return false;
        }
    }

    /// <summary>SG_FEEL (feelingthesunmoonandstars.cpp): ask to save this map, or show the saved one.</summary>
    public sealed class Feel() : SkillImpl(SG_FEEL)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            if (FeelMap(map, sd, lv - 1) == 0)
            {
                sd.Send(new ZcStarplace { Which = (byte)(lv - 1) }); // clif_feel_req
                sd.SkillState.MenuSkillId = SG_FEEL;
                sd.SkillState.MenuSkillVal = lv;
            }
            else StarSkill(sd, FeelMapName(map, sd, lv - 1), 0, lv - 1, 1); // clif_feel_info
        }
    }

    /// <summary>clif_feel_info's name: mapindex_getmapname_ext(mapindex_id2name(index)) (clif.cpp:10244).</summary>
    private static string FeelMapName(MapInstance map, Player sd, int pos) =>
        map.Data!.MapIndex.NameOf(FeelMap(map, sd, pos)) is { Length: > 0 } n ? n + ".gat" : "";

    /// <summary>clif_parse_FeelSaveOk (clif.cpp:15650-15668): CZ_AGREE_STARPLACE saves the map.</summary>
    public static void FeelSaveOk(MapInstance map, Player sd, int which)
    {
        if (sd.SkillState.MenuSkillId != SG_FEEL) return;
        var lv = sd.SkillState.MenuSkillVal;
        sd.SkillState.MenuSkillId = sd.SkillState.MenuSkillVal = 0;
        if (which != lv - 1 || which is < 0 or > 2) return;
        if (map.World?.CharVariables is { } vars) vars.SetNum(sd.CharId, FeelVars[which], FeelIndex(map));
        StarSkill(sd, FeelMapName(map, sd, which), 0, which, 0); // clif_feel_info(sd, i, 0)
        UnitSkill.NoDamage(map, sd, sd, SG_FEEL, lv);
    }

    /// <summary>SG_HATE (hatredofthesunmoonandstars.cpp, pc_set_hate_mob pc.cpp:2324-2346).</summary>
    public sealed class Hate() : SkillImpl(SG_HATE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            if (!SetHateMob(map, sd, lv - 1, target)) UnitSkill.Fail(sd, SkillId);
        }
    }

    public static bool SetHateMob(MapInstance map, Player sd, int pos, Unit bl)
    {
        if (pos is < 0 or > 2 || map.World?.CharVariables is not { } vars) return false;
        var cur = HateMob(map, sd, pos);
        if (cur != -1) { HateInfo(map, sd, pos, cur, 0); return false; }
        int cls;
        if (bl is Player tp) cls = tp.Character.Class;
        else if (bl is Mob m)
        {
            cls = m.Data.Id;
            if ((pos == 1 && Combat.MaxHp(m) < 6000) || (pos == 2 && Combat.MaxHp(m) < 20000)) return false;
            if (pos != Combat.StatusOf(m).Size) return false; // wrong size
        }
        else return false;
        vars.SetNum(sd.CharId, HateVars[pos], cls + 1);
        HateInfo(map, sd, pos, cls, 1);
        return true;
    }

    /// <summary>clif_hate_info (clif.cpp:10252-10261).</summary>
    private static void HateInfo(MapInstance map, Player sd, int pos, int cls, int type)
    {
        var name = map.Data!.Mobs.Get(cls)?.JapaneseName ?? (map.Data.Jobs.Get(cls) is not null ? $"{cls}" : "");
        StarSkill(sd, name, cls, pos, type != 0 ? 10 : 11);
    }

    /// <summary>pc_resetfeel / pc_resethate (pc.cpp): clear the saved maps or monsters.</summary>
    public static void ResetFeel(MapInstance map, Player sd)
    {
        if (map.World?.CharVariables is { } vars) foreach (var v in FeelVars) vars.SetNum(sd.CharId, v, 0);
    }

    public static void ResetHate(MapInstance map, Player sd)
    {
        if (map.World?.CharVariables is { } vars) foreach (var v in HateVars) vars.SetNum(sd.CharId, v, 0);
    }

    /// <summary>status_change_start values of SC_RUN and the comforts (status.cpp:11553-11561, 11632-11642).</summary>
    public static void StartValues(MapInstance map, Unit bl, int type, ref int val2, ref int val3, ref int val4, ref long tick)
    {
        switch (type)
        {
            case TaekwonSc.Run:
                var now = map.Now;
                val3 = (int)(now & 0xffffffff);
                val4 = (int)(now >> 32);
                tick = StatusChange.Infinite;
                break;
            case TaekwonSc.SunComfort or TaekwonSc.MoonComfort or TaekwonSc.StarComfort:
                var s = Combat.StatusOf(bl);
                var sum = Combat.Side(bl).Level + s.Dex + s.Luk;
                val2 = type == TaekwonSc.SunComfort ? sum / 2 : type == TaekwonSc.MoonComfort ? sum / 10 : sum;
                break;
        }
    }
}
