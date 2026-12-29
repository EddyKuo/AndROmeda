// Experience, level ups and the death penalty. Ported from rathena
// src/map/pc.cpp (commit 1c33058), GPL-3.0: pc_checkbaselevelup 8244-8304,
// pc_baselevelchanged 8306-8315, pc_checkjoblevelup 8317-8357, pc_calcexp
// 8366-8423 (without VIP), pc_gainexp 8452-8535, pc_lostexp 8541-8565,
// pc_maxbaselv/pc_maxjoblv/pc_is_maxbaselv/pc_is_maxjoblv 8579-8621,
// pc_nextbaseexp 8640, pc_nextjobexp 8666, and the exp/zeny penalty block of
// pc_dead 9999-10057. Packets as in clif.cpp clif_updatestatus (SP_BASEEXP..
// SP_NEXTJOBEXP as ZC_LONGLONGPAR_CHANGE for PACKETVER >= 20170830),
// clif_displayexp 18976-19004 (ZC_NOTIFY_EXP2) and clif_misceffect 4366
// (ZC_NOTIFY_EFFECT, NOTIFYEFFECT_BASE_LEVEL_UP 0 / JOB_LEVEL_UP 1, clif.hpp:806).
//
// Level-up achievements: the Player.BaseLevelUp / JobLevelUp events (Host/M5Setup.cs).
//
// Left out: VIP rates, sc.cant.deathpenalty of other statuses than SC_PROTECTEXP.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Status;

public static class Experience
{
    public const long MaxExp = long.MaxValue;            // const.hpp:65 (PACKETVER >= 20170830)
    public const long MaxLevelBaseExp = 99_999_999;      // const.hpp:73
    public const long MaxLevelJobExp = 999_999_999;      // const.hpp:75
    public const ushort SpTraitPoint = 231;              // map.hpp:532
    private const int ScExpBoost = 257, ScJexpBoost = 292, ScPeriodPlusExp2nd = 949; // status.hpp sc_type
    public const int ItemIdNewInsurance = 6413;          // itemdb.hpp:87
    private const long MapIdNovice = 0x0;                // map.hpp:108

    /// <summary>pc_gainexp exp_flag bits.</summary>
    [Flags] public enum GainFlag { None = 0, Quest = 1, Param = 2 }

    public static int MaxBaseLevel(Player p, GameData data) => data.Jobs.Get(p.Character.Class)?.MaxBaseLevel ?? 0;
    public static int MaxJobLevel(Player p, GameData data) => data.Jobs.Get(p.Character.Class)?.MaxJobLevel ?? 0;
    public static bool IsMaxBaseLevel(Player p, GameData data) => p.Character.BaseLevel >= MaxBaseLevel(p, data);
    public static bool IsMaxJobLevel(Player p, GameData data) => p.Character.JobLevel >= MaxJobLevel(p, data);

    /// <summary>pc_nextbaseexp.</summary>
    public static long NextBaseExp(Player p, GameData data)
    {
        var lv = p.Character.BaseLevel;
        if (lv == 0) return 0;
        if (IsMaxBaseLevel(p, data)) return MaxLevelBaseExp;
        var job = data.Jobs.Get(p.Character.Class);
        return job is null || lv > JobInfo.MaxLevel ? 0 : job.BaseExp[lv - 1];
    }

    /// <summary>pc_nextjobexp.</summary>
    public static long NextJobExp(Player p, GameData data)
    {
        var lv = p.Character.JobLevel;
        if (lv == 0) return 0;
        if (IsMaxJobLevel(p, data)) return MaxLevelJobExp;
        var job = data.Jobs.Get(p.Character.Class);
        return job is null || lv > JobInfo.MaxLevel ? 0 : job.JobExp[lv - 1];
    }

    private static long AddCap(long a, long b) => b > 0 && a > MaxExp - b ? MaxExp : a + b; // util::safe_addition_cap

    /// <summary>
    /// pc_gainexp. Call on the player's map actor. srcLevel is the level of the
    /// monster that gave the exp (pc_calcexp pk_mode bonus), null for quests.
    /// </summary>
    public static void Gain(Player p, GameData data, long baseExp, long jobExp, GainFlag expFlag = GainFlag.None, int? srcLevel = null,
        Data.MobData? srcMob = null)
    {
        if (!p.OnMap || p.Character.Hp <= 0) return; // sd->prev == nullptr || pc_isdead
        var bc = data.Battle;
        baseExp = Math.Max(0, baseExp);
        jobExp = Math.Max(0, jobExp);
        // pc_gainexp (pc.cpp:8462-8469): the guild tax comes off base exp first (guild_payexp, Social/GuildService.cs).
        if ((expFlag & GainFlag.Param) == 0 && p.Character.GuildId > 0)
            baseExp -= RoServer.Core.Social.GuildService.PayExp(p, baseExp);
        var maxBase = IsMaxBaseLevel(p, data);
        var maxJob = IsMaxJobLevel(p, data);
        var gaveBase = baseExp != 0;
        var gaveJob = jobExp != 0;

        if ((expFlag & GainFlag.Param) == 0)
        {
            // pc_calcexp: bExpAddRace / bExpAddClass of the monster (pc.cpp:8370-8380), the pk_mode bonus and the status bonuses
            var bonus = 0;
            if (srcMob is not null)
            {
                var b = StatusCalcPort.BonusOf(p);
                var race = srcMob.Race; // status->race of the dead monster: the mob_db race
                var cls = (int)srcMob.Class;
                if (race >= 0 && race < BonusDims.RcMax) bonus += b.ExpAddRace[race];
                bonus += b.ExpAddRace[BonusDims.RcAll];
                if (cls >= 0 && cls < BonusDims.ClassMax) bonus += b.ExpAddClass[cls];
                bonus += b.ExpAddClass[BonusDims.ClassAll];
            }
            if (srcLevel is { } lv && bc.Get("pk_mode", 0) != 0 && lv - p.Character.BaseLevel >= 20) bonus += 15;
            // Battle Manuals, for quests too (src is null there, 8392-8412). The job bonus adds to the base one, so
            // SC_PERIOD_PLUSEXP_2ND counts twice for job exp, as in rathena.
            var period = p.Sc.Get(ScPeriodPlusExp2nd)?.Val1 ?? 0;
            bonus += (p.Sc.Get(ScExpBoost)?.Val1 ?? 0) + period;
            if (baseExp != 0 && bonus != 0) baseExp = (long)Math.Clamp(baseExp + baseExp * (bonus / 100.0), 1, MaxExp);
            bonus += (p.Sc.Get(ScJexpBoost)?.Val1 ?? 0) + period;
            if (jobExp != 0 && bonus != 0) jobExp = (long)Math.Clamp(jobExp + jobExp * (bonus / 100.0), 1, MaxExp);
        }

        var c = p.Character;
        var nextb = NextBaseExp(p, data);
        var nextj = NextJobExp(p, data);
        if (maxBase)
        {
            if (c.BaseExp >= MaxLevelBaseExp) baseExp = 0;
            else if (c.BaseExp + baseExp >= MaxLevelBaseExp) baseExp = MaxLevelBaseExp - c.BaseExp;
        }
        if (maxJob)
        {
            if (c.JobExp >= MaxLevelJobExp) jobExp = 0;
            else if (c.JobExp + jobExp >= MaxLevelJobExp) jobExp = MaxLevelJobExp - c.JobExp;
        }

        var maxGain = bc.Get("max_exp_gain_rate", 0);
        if ((expFlag & GainFlag.Param) == 0 && maxGain != 0 && (baseExp != 0 || jobExp != 0))
        {
            if (nextb > 0 && (float)baseExp / nextb > maxGain / 1000.0) baseExp = (uint)(maxGain / 1000.0 * nextb);
            if (nextj > 0 && (float)jobExp / nextj > maxGain / 1000.0) jobExp = (uint)(maxGain / 1000.0 * nextj);
        }

        if (baseExp != 0)
        {
            c.BaseExp = AddCap(c.BaseExp, baseExp);
            if (!CheckBaseLevelUp(p, data)) EnterSequence.LongPar(p, Sp.BaseExp, c.BaseExp);
        }
        if (jobExp != 0)
        {
            c.JobExp = AddCap(c.JobExp, jobExp);
            if (!CheckJobLevelUp(p, data)) EnterSequence.LongPar(p, Sp.JobExp, c.JobExp);
        }

        var quest = (expFlag & GainFlag.Quest) != 0;
        if (gaveBase) DisplayExp(p, maxBase ? 0 : baseExp, Sp.BaseExp, quest, lost: false);
        if (gaveJob) DisplayExp(p, maxJob ? 0 : jobExp, Sp.JobExp, quest, lost: false);
    }

    /// <summary>clif_displayexp: ZC_NOTIFY_EXP2 to the player only.</summary>
    public static void DisplayExp(Player p, long exp, ushort type, bool quest, bool lost) => p.Send(new ZcNotifyExp2
    {
        Aid = (uint)p.Id,
        Amount = Math.Min(exp, MaxExp) * (lost ? -1 : 1),
        VarId = type,
        ExpType = (ushort)(quest && type != Sp.JobExp ? 1 : 0),
    });

    /// <summary>pc_checkbaselevelup.</summary>
    public static bool CheckBaseLevelUp(Player p, GameData data)
    {
        var c = p.Character;
        var bc = data.Battle;
        var next = NextBaseExp(p, data);
        if (next == 0 || c.BaseExp < next || IsMaxBaseLevel(p, data)) return false;
        var multi = bc.Get("multi_level_up", 0) != 0;
        var multiBase = bc.Get("multi_level_up_base", 0);
        do
        {
            c.BaseExp -= next;
            // The overflow is capped at the previous level's requirement - 1 unless multi level up is allowed.
            if ((!multi || (multiBase > 0 && c.BaseLevel >= multiBase)) && c.BaseExp > next - 1) c.BaseExp = next - 1;
            c.StatusPoint += (int)data.StatPoints.StatusPointGain(c.BaseLevel);
            c.TraitPoint += (int)data.StatPoints.TraitPointGain(c.BaseLevel);
            c.BaseLevel++;
            if (IsMaxBaseLevel(p, data))
            {
                c.BaseExp = Math.Min(c.BaseExp, MaxLevelBaseExp);
                break;
            }
        } while ((next = NextBaseExp(p, data)) > 0 && c.BaseExp >= next);

        EnterSequence.Par(p, Sp.StatusPoint, c.StatusPoint);
        EnterSequence.Par(p, SpTraitPoint, c.TraitPoint);
        EnterSequence.Par(p, Sp.BaseLevel, c.BaseLevel);
        EnterSequence.LongPar(p, Sp.BaseExp, c.BaseExp);
        EnterSequence.LongPar(p, Sp.NextBaseExp, NextBaseExp(p, data));
        StatusNotify.Recalc(p, data);
        PercentHealFull(p);
        LevelUpBlessings(p, data);
        MiscEffect(p, 0); // NOTIFYEFFECT_BASE_LEVEL_UP
        BaseLevelChanged(p, data);
        p.Map?.RaiseEvent(new GameApi.PlayerBaseLevelUp(p.CharId, c.BaseLevel)); // pc.cpp:8293 NPCE_BASELVUP
        return true;
    }

    /// <summary>
    /// A level-up blesses the Super Novice line for two minutes (Impositio, Suffragium, Kyrie, Magnificat, Gloria, level 1) and
    /// the Taekwon line for ten (Blessing, Increase AGI, level 10): SCF_SUPERNOVICEANGEL and SCF_TAEKWONANGEL of status.yml.
    /// </summary>
    // Ported from rathena src/map/pc.cpp:8279-8292 (commit 1c33058), GPL-3.0
    private static void LevelUpBlessings(Player p, GameData data)
    {
        if (p.Map is not { } map || data.Jobs.Get(p.Character.Class) is not { } job) return;
        var novice = (job.MapId & JobDb.SecondMask) == JobDb.MapIdSuperNovice;
        if (novice) p.AngelUsed = false; // the guardian angel saves once a level (Battle/DeathRevive.cs)
        else if ((job.MapId & JobDb.FirstMask) != JobDb.MapIdTaekwon) return;
        var (flag, lv, ms) = novice ? ("SuperNoviceAngel", 1, 120_000) : ("TaekwonAngel", 10, 600_000);
        foreach (var s in data.StatusChanges.All)
            if (s.Flags.Contains(flag)) StatusChange.ScStart1(map, p, p, s.Type, 100, lv, ms);
    }

    /// <summary>pc_baselevelchanged: take off gear whose maximum level is now exceeded.</summary>
    private static void BaseLevelChanged(Player p, GameData data)
    {
        foreach (var it in p.Inventory.Where(i => i.Equip != 0).ToList())
            if (data.Items.Get(it.NameId) is { EquipLevelMax: > 0 } d && p.Character.BaseLevel > d.EquipLevelMax)
                InventoryOps.Unequip(p, data, it);
        Quests.QuestInfo.Show(p); // pc.cpp:8314 pc_show_questinfo
    }

    /// <summary>pc_checkjoblevelup.</summary>
    public static bool CheckJobLevelUp(Player p, GameData data)
    {
        var c = p.Character;
        var bc = data.Battle;
        var next = NextJobExp(p, data);
        if (next == 0 || c.JobExp < next || IsMaxJobLevel(p, data)) return false;
        var multi = bc.Get("multi_level_up", 0) != 0;
        var multiJob = bc.Get("multi_level_up_job", 0);
        do
        {
            c.JobExp -= next;
            if ((!multi || (multiJob > 0 && c.JobLevel >= multiJob)) && c.JobExp > next - 1) c.JobExp = next - 1;
            c.JobLevel++;
            c.SkillPoint++;
            if (IsMaxJobLevel(p, data))
            {
                c.JobExp = Math.Min(c.JobExp, MaxLevelJobExp);
                break;
            }
        } while ((next = NextJobExp(p, data)) > 0 && c.JobExp >= next);

        EnterSequence.Par(p, Sp.JobLevel, c.JobLevel);
        EnterSequence.LongPar(p, Sp.JobExp, c.JobExp);
        EnterSequence.LongPar(p, Sp.NextJobExp, NextJobExp(p, data));
        EnterSequence.Par(p, Sp.SkillPoint, c.SkillPoint);
        StatusNotify.Recalc(p, data);
        MiscEffect(p, 1); // NOTIFYEFFECT_JOB_LEVEL_UP
        p.Map?.RaiseEvent(new GameApi.PlayerJobLevelUp(p.CharId, c.JobLevel)); // pc.cpp:8351 NPCE_JOBLVUP
        Quests.QuestInfo.Show(p); // pc.cpp:8356 pc_show_questinfo
        return true;
    }

    /// <summary>status_percent_heal(sd, 100, 100).</summary>
    internal static void PercentHealFull(Player p)
    {
        var c = p.Character;
        if (c.Hp <= 0) return; // status_heal does not revive
        if (c.Hp != c.MaxHp) { c.Hp = c.MaxHp; EnterSequence.Par(p, Sp.Hp, c.Hp); }
        if (c.Sp != c.MaxSp) { c.Sp = c.MaxSp; EnterSequence.Par(p, Sp.Sp_, c.Sp); }
    }

    /// <summary>clif_misceffect: ZC_NOTIFY_EFFECT to the area.</summary>
    public static void MiscEffect(Player p, uint type)
    {
        var pkt = new ZcNotifyEffect { Aid = (uint)p.Id, EffectId = type };
        if (p.Map is { } map && p.OnMap) map.SendArea(p.X, p.Y, pkt); else p.Send(pkt);
    }

    /// <summary>pc_lostexp.</summary>
    public static void Lose(Player p, long baseExp, long jobExp)
    {
        var c = p.Character;
        if (baseExp > 0)
        {
            baseExp = Math.Min(c.BaseExp, baseExp);
            c.BaseExp -= baseExp;
            DisplayExp(p, baseExp, Sp.BaseExp, false, lost: true);
            EnterSequence.LongPar(p, Sp.BaseExp, c.BaseExp);
        }
        if (jobExp > 0)
        {
            jobExp = Math.Min(c.JobExp, jobExp);
            c.JobExp -= jobExp;
            DisplayExp(p, jobExp, Sp.JobExp, false, lost: true);
            EnterSequence.LongPar(p, Sp.JobExp, c.JobExp);
        }
    }

    /// <summary>
    /// The exp and zeny penalty of pc_dead. killerIsPlayer doubles the exp loss in pk_mode.
    /// Returns the exp actually taken (0, 0 when insurance was used or no penalty applies).
    /// </summary>
    public static (long Base, long Job) DeathPenalty(Player p, GameData data, bool killerIsPlayer = false)
    {
        var bc = data.Battle;
        var c = p.Character;
        var type = bc.Get("death_penalty_type", 0);
        var mapId = data.Jobs.Get(c.Class)?.MapId ?? 0;
        if (type == 0 || (mapId & JobDb.SecondMask) == MapIdNovice) return (0, 0);
        if (Skills.WeddingRingSkills.NoDeathPenalty(p)) return (0, 0); // sc.cant.deathpenalty: SC_PROTECTEXP (pc.cpp:10000)
        var (world, map) = (p.Map?.World, p.Map?.Name);
        if (world is not null && map is not null // pc.cpp:10002
            && (world.MapFlags.On(map, MapFlags.NoExpPenalty) || Battle.WoeBattle.FlagGvg2(world, map))) return (0, 0);

        long basePenalty = bc.Get("death_penalty_base", 0);
        long jobPenalty = bc.Get("death_penalty_job", 0);
        long zenyPenalty = bc.Get("zeny_penalty", 0);
        var maxlv = bc.Get("death_penalty_maxlv", 0);
        var pk = bc.Get("pk_mode", 0) != 0 && killerIsPlayer;

        if (((maxlv & 1) != 0 || !IsMaxBaseLevel(p, data)) && basePenalty > 0)
        {
            basePenalty = type switch
            {
                1 => (long)(NextBaseExp(p, data) * (basePenalty / 10000.0)),
                2 => (long)(c.BaseExp * (basePenalty / 10000.0)),
                _ => basePenalty,
            };
            if (basePenalty != 0)
            {
                if (pk) basePenalty *= 2;
                basePenalty = Math.Min(c.BaseExp, basePenalty);
            }
        }
        else basePenalty = 0;

        if (((maxlv & 2) != 0 || !IsMaxJobLevel(p, data)) && jobPenalty > 0)
        {
            jobPenalty = type switch
            {
                1 => (uint)(NextJobExp(p, data) * (jobPenalty / 10000.0)),
                2 => (uint)(c.JobExp * (jobPenalty / 10000.0)),
                _ => jobPenalty,
            };
            if (jobPenalty != 0)
            {
                if (pk) jobPenalty *= 2;
                jobPenalty = Math.Min(c.JobExp, jobPenalty);
            }
        }
        else jobPenalty = 0;

        var taken = (0L, 0L);
        if (basePenalty != 0 || jobPenalty != 0)
        {
            var insurance = p.Inventory.FirstOrDefault(i => i.NameId == ItemIdNewInsurance && i.Amount > 0);
            if (insurance is null || !InventoryOps.Delete(p, data, insurance.Index, 1, reason: 1))
            {
                Lose(p, basePenalty, jobPenalty);
                taken = (basePenalty, jobPenalty);
            }
        }

        if (zenyPenalty > 0 && world?.MapFlags.On(map, MapFlags.NoZenyPenalty) != true) // pc.cpp:10052
        {
            var zeny = (long)(c.Zeny * (zenyPenalty / 10000.0));
            if (zeny > 0) PayZeny(p, (int)Math.Min(zeny, c.Zeny));
        }
        return taken;
    }

    /// <summary>pc_payzeny without logging: take zeny and tell the client (SP_ZENY).</summary>
    public static void PayZeny(Player p, int zeny)
    {
        if (zeny <= 0 || p.Character.Zeny < zeny) return;
        p.Character.Zeny -= zeny;
        p.Send(new ZcLongparChange { VarId = Sp.Zeny, Amount = p.Character.Zeny });
    }

    /// <summary>pc_getzeny (pc.cpp) without logging: add zeny up to MAX_ZENY (mmo.hpp:82, INT_MAX).</summary>
    public static void GetZeny(Player p, int zeny)
    {
        const int maxZeny = int.MaxValue;
        if (zeny <= 0) return;
        if (zeny > maxZeny - p.Character.Zeny) zeny = maxZeny - p.Character.Zeny;
        p.Character.Zeny += zeny;
        p.Send(new ZcLongparChange { VarId = Sp.Zeny, Amount = p.Character.Zeny });
        Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.GetZeny, p.Character.Zeny); // pc.cpp:5853
    }
}
