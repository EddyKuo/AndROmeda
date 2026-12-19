// What GM commands and scripts change on a player: heal, kill, revive, level
// changes, stats and the inventory reset. Ported from rathena (commit 1c33058), GPL-3.0:
//  - status.cpp: status_heal 1803-1880, status_revive 1983-2023;
//    status.hpp: status_kill 3557-3559 (status_percent_change 1905-1970, flag 1)
//  - pc.cpp: pc_revive 10149-10155, pc_heal 10663-10686 (type 0), pc_resetstate 9347-9418,
//    pc_resetskill 9428-9524 (reduced, see below)
//  - atcommand.cpp: ACMD_FUNC(baselevelup) 1664-1740, ACMD_FUNC(joblevelup) 1745-1800,
//    ACMD_FUNC(stat_all) 3027-3085, ACMD_FUNC(itemreset) 1646-1659
// All of it runs on the player's map actor.
//
// SC_BERSERK blocks the HP of status_heal without flag 1 (status.cpp:1826-1832).
// Left out: other status changes in status_heal, AP, the invincible timer of
// pc_revive, achievements, party level-up notices, atcommand_levelup_events
// (rathena default off), the Taekwon mission reset of pc_resetstate, hatched pet eggs in
// @itemreset (no pets yet). @heal's clif_damage for a negative HP is in PlayerApiService.HealAsCommand. pc_resetskill has no skill_db
// yet: it refunds every learned skill level except NV_BASIC for non-novices, without the
// quest/wedding/spirit/granted-skill exceptions, the option (cart, falcon, riding) removals and
// clif_skillinfoblock.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Status;

public static class PlayerCommands
{
    /// <summary>status_heal for a player: returns the HP + SP healed. Negative values damage. Without flag 1 SC_BERSERK
    /// blocks the HP part (status.cpp:1826-1832).</summary>
    public static int Heal(MapInstance map, Player p, int hp, int sp, int flag = 0)
    {
        var c = p.Character;
        if (c.Hp == 0 || p.IsDead) return 0; // !status->hp
        if (hp < 0)
        {
            if (hp == int.MinValue) hp++;
            Combat.StatusDamage(map, null, p, -(long)hp, 1);
            hp = 0;
        }
        if (hp > 0 && (flag & 1) == 0 && p.Sc.Has(Skills.LordKnightSc.Berserk)) hp = 0;
        if (hp > 0 && (uint)hp > (uint)(c.MaxHp - c.Hp)) hp = c.MaxHp - c.Hp;
        if (sp < 0)
        {
            if (sp == int.MinValue) sp++;
            // status_damage(nullptr, bl, 0, -sp, ...) -> pc_damage: SP only, cannot kill
            var lose = Math.Min(c.Sp, -sp);
            if (lose > 0 && !p.IsDead)
            {
                c.Sp -= lose;
                EnterSequence.Par(p, Sp.Sp_, c.Sp);
            }
            sp = 0;
        }
        if (sp > 0 && (uint)sp > (uint)(c.MaxSp - c.Sp)) sp = c.MaxSp - c.Sp;
        if (p.IsDead || (hp == 0 && sp == 0)) return 0;
        c.Hp += hp;
        c.Sp += sp;
        // pc_heal type 0
        if (hp != 0) EnterSequence.Par(p, Sp.Hp, c.Hp);
        if (sp != 0) EnterSequence.Par(p, Sp.Sp_, c.Sp);
        return hp + sp;
    }

    /// <summary>status_kill: all HP as damage with no source (status_percent_change flag 1, status_damage flag 5).</summary>
    public static bool Kill(MapInstance map, Player p)
    {
        if (p.IsDead || p.Character.Hp == 0) return false;
        Combat.StatusDamage(map, null, p, p.Character.Hp, 0, mobDeadType: 3);
        return true;
    }

    /// <summary>status_revive + pc_revive. Returns false when the player is not dead.</summary>
    public static bool Revive(MapInstance map, Player p, int perHp, int perSp)
    {
        if (!p.IsDead && p.Character.Hp != 0) return false; // status_isdead
        var c = p.Character;
        var hp = (uint)((long)c.MaxHp * perHp / 100);
        var sp = (uint)((long)c.MaxSp * perSp / 100);
        if (hp > (uint)(c.MaxHp - c.Hp)) hp = (uint)(c.MaxHp - c.Hp);
        else if (perHp != 0 && hp == 0) hp = 1;
        if (sp > (uint)(c.MaxSp - c.Sp)) sp = (uint)(c.MaxSp - c.Sp);
        else if (perSp != 0 && sp == 0) sp = 1;
        c.Hp += (int)hp;
        c.Sp += (int)sp;
        p.IsDead = false; // pc_setstand
        if (p.OnMap && p.Map == map) Combat.Resurrection(map, p); // clif_resurrection when on a map
        if (hp != 0) EnterSequence.Par(p, Sp.Hp, c.Hp);
        if (sp != 0) EnterSequence.Par(p, Sp.Sp_, c.Sp);
        // pc_revive -> pc_setstand(sd, true) (pc.cpp:10154, 13099-13119): EFST_SIT off and the stand-up to the area;
        // the M5 comparison saw rathena send ZC_MSG_STATE_CHANGE EFST_SIT 0 on a standing resurrection
        if (p.OnMap && p.Map == map) Units.Sitting.SetStand(map, p, true);
        Battle.WarpInvincibility.Set(map, p); // pc_revive: pc_setinvincibletimer (pc.cpp:10155)
        if (p.OnMap && p.Map == map) Skills.GuildActiveSkills.RefreshAuras(map, p); // pc_revive (pc.cpp:10157-10162)
        return true;
    }

    /// <summary>
    /// ACMD_FUNC(baselevelup) with a level difference. Returns the difference applied (0 when the level is
    /// already at the maximum or at 1). said runs where the command prints "Base level raised." (after the achievements)
    /// or "Base level lowered." (before status_calc_pc), atcommand.cpp:1697 and 1719.
    /// </summary>
    public static int ChangeBaseLevel(Player p, GameData data, int level, Action? said = null)
    {
        var c = p.Character;
        if (level == 0) return 0;
        var max = Experience.MaxBaseLevel(p, data);
        int status = 0, trait = 0;
        if (level > 0)
        {
            if (c.BaseLevel >= max) return 0;
            if ((uint)level > (uint)max || (uint)level > (uint)(max - c.BaseLevel)) level = max - c.BaseLevel;
            for (var i = 0; i < level; i++)
            {
                status += (int)data.StatPoints.StatusPointGain(c.BaseLevel + i);
                trait += (int)data.StatPoints.TraitPointGain(c.BaseLevel + i);
            }
            c.StatusPoint += status;
            c.TraitPoint += trait;
            c.BaseLevel += (short)level;
            StatusNotify.Recalc(p, data); // status_calc_pc(SCO_FORCE)
            PercentHealFull(p);
            Experience.MiscEffect(p, 0); // NOTIFYEFFECT_BASE_LEVEL_UP
            // atcommand.cpp:1693-1696: every level from the old one up to the new one counts for AG_GOAL_LEVEL / AG_GOAL_STATUS
            // Ported from rathena src/map/atcommand.cpp:1693-1696 (commit 1c33058), GPL-3.0
            for (var j = c.BaseLevel - level; j <= c.BaseLevel; j++)
            {
                Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.GoalLevel, j);
                Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.GoalStatus, j, c.Class);
            }
            said?.Invoke(); // msg 21
        }
        else
        {
            if (c.BaseLevel == 1) return 0;
            level = -level;
            if (level >= c.BaseLevel) level = c.BaseLevel - 1;
            for (var i = 0; i > -level; i--)
            {
                status += (int)data.StatPoints.StatusPointGain(c.BaseLevel + i - 1);
                trait += (int)data.StatPoints.TraitPointGain(c.BaseLevel + i - 1);
            }
            if (c.StatusPoint < status || c.TraitPoint < trait) ResetState(p, data);
            c.StatusPoint = c.StatusPoint < status ? 0 : c.StatusPoint - status;
            c.TraitPoint = c.TraitPoint < trait ? 0 : c.TraitPoint - trait;
            c.BaseLevel -= (short)level;
            said?.Invoke(); // msg 22
            StatusNotify.Recalc(p, data);
            level = -level;
        }
        c.BaseExp = 0;
        EnterSequence.Par(p, Sp.StatusPoint, c.StatusPoint);
        EnterSequence.Par(p, Experience.SpTraitPoint, c.TraitPoint);
        EnterSequence.Par(p, Sp.BaseLevel, c.BaseLevel);
        EnterSequence.LongPar(p, Sp.BaseExp, c.BaseExp);
        EnterSequence.LongPar(p, Sp.NextBaseExp, Experience.NextBaseExp(p, data));
        BaseLevelChanged(p, data);
        return level;
    }

    /// <summary>ACMD_FUNC(joblevelup) with a level difference. Returns the difference applied. said runs where the
    /// command prints "Job level raised." / "lowered." (atcommand.cpp:1768, 1782), before the job level updates.</summary>
    public static int ChangeJobLevel(Player p, GameData data, int level, Action? said = null)
    {
        var c = p.Character;
        if (level == 0) return 0;
        var max = Experience.MaxJobLevel(p, data);
        if (level > 0)
        {
            if (c.JobLevel >= max) return 0;
            if ((uint)level > (uint)max || (uint)level > (uint)(max - c.JobLevel)) level = max - c.JobLevel;
            c.JobLevel += (short)level;
            c.SkillPoint += level;
            Experience.MiscEffect(p, 1); // NOTIFYEFFECT_JOB_LEVEL_UP
            // Ported from rathena src/map/atcommand.cpp:1766-1767 (commit 1c33058), GPL-3.0
            for (var j = c.JobLevel - level; j <= c.JobLevel; j++)
                Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.GoalLevel, j);
            said?.Invoke(); // msg 24
        }
        else
        {
            if (c.JobLevel == 1) return 0;
            level = -level;
            if (level >= c.JobLevel) level = c.JobLevel - 1;
            c.JobLevel -= (short)level;
            if (c.SkillPoint < level) ResetSkills(p); // pc_resetskill(sd, 0)
            c.SkillPoint = c.SkillPoint < level ? 0 : c.SkillPoint - level;
            said?.Invoke(); // msg 25
            level = -level;
        }
        c.JobExp = 0;
        EnterSequence.Par(p, Sp.JobLevel, c.JobLevel);
        EnterSequence.LongPar(p, Sp.JobExp, c.JobExp);
        EnterSequence.LongPar(p, Sp.NextJobExp, Experience.NextJobExp(p, data));
        EnterSequence.Par(p, Sp.SkillPoint, c.SkillPoint);
        StatusNotify.Recalc(p, data);
        return level;
    }

    // Ported from rathena src/map/atcommand.cpp:2999-3003, 3063-3066 and clif.cpp:3780-3797 (commit 1c33058), GPL-3.0
    /// <summary>
    /// clif_updatestatus(SP_STR + i) and (SP_USTR + i) as @str and @allstats send them: right after pc_setstat and before
    /// status_calc_pc, so the bonus is the old total minus the new base (rAthena sent STR 205 with -200 for "@allstats 200"
    /// in live batch 27; ro_server sent them after the recalculation with 0).
    /// </summary>
    private static void SendTraitBeforeCalc(Player p, GameData data, int sp)
    {
        EnterSequence.SendTraitStat(p, sp);
        p.Send(new ZcStatusChange { StatusId = (ushort)(ScriptStats.UPow + sp - ScriptStats.Pow), Value = (byte)ScriptStats.NeedTraitPoints(p, data, sp, 1) });
    }

    private static void SendStatBeforeCalc(Player p, GameData data, int sp)
    {
        var total = sp switch
        {
            Sp.Str => p.Status.Str, Sp.Agi => p.Status.Agi, Sp.Vit => p.Status.Vit,
            Sp.Int => p.Status.Int, Sp.Dex => p.Status.Dex, _ => p.Status.Luk,
        };
        var b = StatPoints.Get(p.Character, sp);
        p.Send(new ZcCouplestatus { StatusType = (ushort)sp, DefaultStatus = b, PlusStatus = total - b });
        p.Send(new ZcStatusChange { StatusId = (ushort)(Sp.UStr + sp - Sp.Str), Value = (byte)StatPoints.NeedPoints(p, data, sp, 1) });
    }

    /// <summary>
    /// ACMD_FUNC(stat_all): value 0 raises STR..LUK to the job maximum; otherwise adds value within
    /// 1..maximum (SHRT_MAX when bypassMax, PC_PERM_BYPASS_MAX_STAT). Returns how many stats changed.
    /// </summary>
    public static int AdjustAllStats(Player p, GameData data, int value, bool bypassMax = false)
    {
        var c = p.Character;
        var max = new int[6];
        for (var i = 0; i < 6; i++)
            max[i] = value == 0 || !bypassMax ? StatPoints.MaxParameter(p, data, Sp.Str + i) : short.MaxValue;
        if (value == 0) value = short.MaxValue;
        var changed = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            var sp = Sp.Str + i;
            var cur = StatPoints.Get(c, sp);
            int next;
            if (value > 0 && cur + value >= max[i]) next = max[i];
            else if (value < 0 && Math.Abs(value) >= cur) next = 1;
            else next = cur + value;
            next = (short)next; // int16 new_value
            if (next == cur) continue;
            StatPoints.Set(c, sp, next);
            SendStatBeforeCalc(p, data, sp); // clif_updatestatus(SP_STR + i) and (SP_USTR + i), before status_calc_pc
            changed.Add(sp);
        }
        if (changed.Count == 0) return 0;
        StatusNotify.Recalc(p, data); // status_calc_pc(SCO_FORCE)
        Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.GoalStatus); // atcommand.cpp:3012, 3075: AG_GOAL_STATUS with no value
        return changed.Count;
    }

    // Ported from rathena src/map/atcommand.cpp:3090-3157 ACMD_FUNC(trait_all) (commit 1c33058), GPL-3.0. Local batch 26.
    /// <summary>
    /// ACMD_FUNC(trait_all): -2 for a job that is not a trait job (pc_is_trait_job, msg 797); value 0 raises POW..CRT to
    /// the job maximum; otherwise adds value within 0..maximum (SHRT_MAX when bypassMax, PC_PERM_BYPASS_MAX_STAT).
    /// Returns how many stats changed.
    /// </summary>
    public static int AdjustAllTraits(Player p, GameData data, int value, bool bypassMax = false)
    {
        var c = p.Character;
        var job = data.Jobs.Get(c.Class);
        if (!data.Jobs.IsTraitJob(job?.MapId ?? 0)) return -2; // This command is unavailable to non-4th class.
        var max = new int[6];
        for (var i = 0; i < 6; i++)
            max[i] = value == 0 || !bypassMax ? (job is null ? 0 : data.Jobs.MaxParameter(job, Param.Pow + i, data.Battle)) : short.MaxValue;
        if (value == 0) value = short.MaxValue;
        var changed = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            var sp = ScriptStats.Pow + i;
            var cur = ScriptStats.GetTrait(c, sp);
            int next;
            if (value > 0 && cur + value >= max[i]) next = max[i];
            else if (value < 0 && Math.Abs(value) >= cur) next = 0;
            else next = cur + value;
            next = (short)next; // int16 new_value
            if (next == cur) continue;
            ScriptStats.SetTraitValue(c, sp, next);
            SendTraitBeforeCalc(p, data, sp); // clif_updatestatus(SP_POW + i) and (SP_UPOW + i), atcommand.cpp:3138-3141
            changed.Add(sp);
        }
        if (changed.Count == 0) return 0;
        StatusNotify.Recalc(p, data); // status_calc_pc(SCO_FORCE)
        Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.GoalStatus); // atcommand.cpp:3151: AG_GOAL_STATUS
        return changed.Count;
    }

    /// <summary>The status field names ACMD_FUNC(clonestat) prints in msg 737 (#cmd of clonestat_check).</summary>
    private static readonly string[] CloneStatNames = ["str", "agi", "vit", "int_", "dex", "luk", "pow", "sta", "wis", "spl", "con", "crt"];

    // Ported from rathena src/map/atcommand.cpp:10929-11026 ACMD_FUNC(clonestat) (commit 1c33058), GPL-3.0. Local batch 26.
    /// <summary>
    /// The copy part of ACMD_FUNC(clonestat): pc_resetstate, then each of STR..LUK (and POW..CRT for a trait job) set to
    /// the source's value, or to the maximum when the source's is higher (returned for msg 737). The maximum is
    /// pc_maxparameter, or SHRT_MAX with bypass_stat_onclone. rAthena's loops leave the trait maximums at 0 for a trait
    /// job without the permission (the "continue" skips them), so such a job gets its traits capped at 0; kept as is.
    /// </summary>
    public static List<StatCloneLimit> CloneStats(Player p, GameData data, IReadOnlyList<int> source, bool bypass)
    {
        var c = p.Character;
        var job = data.Jobs.Get(c.Class);
        var trait = data.Jobs.IsTraitJob(job?.MapId ?? 0);
        ResetState(p, data); // pc_resetstate(sd)
        var max = new int[12];
        for (var i = 0; i < 12; i++)
        {
            if (bypass)
            {
                if (i >= 6 && !trait) continue;
                max[i] = short.MaxValue;
            }
            else
            {
                if (i >= 6 && trait) continue;
                max[i] = i < 6 ? StatPoints.MaxParameter(p, data, Sp.Str + i) : job is null ? 0 : data.Jobs.MaxParameter(job, Param.Pow + i - 6, data.Battle);
            }
        }
        var limits = new List<StatCloneLimit>();
        void Check(int i)
        {
            var v = source[i];
            var limit = (short)max[i]; // int16 max_status[]
            var next = v > limit ? limit : v;
            if (v > limit) limits.Add(new StatCloneLimit(CloneStatNames[i], v, limit));
            if (i < 6) StatPoints.Set(c, Sp.Str + i, next);
            else ScriptStats.SetTraitValue(c, ScriptStats.Pow + i - 6, next);
        }
        // atcommand.cpp:10998-11016: STR..LUK copied, then clif_updatestatus(SP_STR + i) and (SP_USTR + i) for each; then the
        // traits the same way for a trait job; status_calc_pc last. Until live batch 27 ro_server sent them after the
        // recalculation (bonus 0 instead of the old total minus the new base).
        for (var i = 0; i < 6; i++) Check(i);
        for (var sp = Sp.Str; sp <= Sp.Luk; sp++) SendStatBeforeCalc(p, data, sp);
        if (trait)
        {
            for (var i = 6; i < 12; i++) Check(i);
            for (var sp = ScriptStats.Pow; sp <= ScriptStats.Crt; sp++) SendTraitBeforeCalc(p, data, sp);
        }
        StatusNotify.Recalc(p, data); // status_calc_pc(sd, SCO_FORCE)
        return limits;
    }

    /// <summary>The twelve values ACMD_FUNC(clonestat) reads from the source: STR..LUK, then POW..CRT.</summary>
    public static int[] StatsOf(CharacterRow c) => [c.Str, c.Agi, c.Vit, c.Int, c.Dex, c.Luk, c.Pow, c.Sta, c.Wis, c.Spl, c.Con, c.Crt];

    // Ported from rathena src/map/atcommand.cpp:2948-3022 (commit 1c33058), GPL-3.0
    /// <summary>
    /// ACMD_FUNC(param) for STR..LUK: the stat plus value within 1..pc_maxparameter, pc_setstat, status_calc_pc and
    /// clif_updatestatus(SP_x) and (SP_Ux). Returns the new stat, or -1 when it did not change.
    /// </summary>
    public static int AdjustStat(Player p, GameData data, int sp, int value, bool bypassMax = false)
    {
        var c = p.Character;
        var status = StatPoints.Get(c, sp);
        // PC_PERM_BYPASS_MAX_STAT: SHRT_MAX instead of pc_maxparameter
        var max = bypassMax ? short.MaxValue : StatPoints.MaxParameter(p, data, sp);
        int next;
        if (value > 0 && status + value >= max) next = max;
        else if (value < 0 && Math.Abs(value) >= status) next = 1;
        else next = status + value;
        next = (ushort)next; // uint16 new_value
        if (next == status) return -1; // msg 41 / 149
        StatPoints.Set(c, sp, next);
        SendStatBeforeCalc(p, data, sp); // clif_updatestatus(SP_x) and (SP_Ux), before status_calc_pc
        StatusNotify.Recalc(p, data); // status_calc_pc(SCO_FORCE)
        var b = StatPoints.Get(c, sp);
        Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.GoalStatus); // atcommand.cpp:3012, 3075: AG_GOAL_STATUS with no value
        return b;
    }

    // Ported from rathena src/map/atcommand.cpp:2970-3016 (commit 1c33058), GPL-3.0
    /// <summary>
    /// ACMD_FUNC(param) for POW..CRT (sp SP_POW..SP_CRT): only a trait job (pc_is_trait_job, else msg 797, returned as
    /// -2); the stat plus value within 0..pc_maxparameter (max_trait_parameter), pc_setstat, status_calc_pc and
    /// clif_updatestatus(SP_POW+i) and (SP_UPOW+i). Returns the new stat, -1 when it did not change.
    /// </summary>
    public static int AdjustTrait(Player p, GameData data, int sp, int value, bool bypassMax = false)
    {
        var c = p.Character;
        var mapId = data.Jobs.Get(c.Class)?.MapId ?? 0;
        if (!data.Jobs.IsTraitJob(mapId)) return -2; // This command is unavailable to non - 4th class.
        var status = ScriptStats.GetTrait(c, sp);
        var max = bypassMax ? short.MaxValue
            : data.Jobs.Get(c.Class) is { } job ? data.Jobs.MaxParameter(job, Param.Pow + (sp - ScriptStats.Pow), data.Battle) : 0;
        int next;
        if (value > 0 && status + value >= max) next = max;
        else if (value < 0 && Math.Abs(value) >= status) next = 0;
        else next = status + value;
        next = (ushort)next; // uint16 new_value
        if (next == status) return -1; // msg 41 / 149
        ScriptStats.SetTraitValue(c, sp, next);
        SendTraitBeforeCalc(p, data, sp); // atcommand.cpp:3004-3007, before status_calc_pc
        StatusNotify.Recalc(p, data); // status_calc_pc(SCO_FORCE)
        Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.GoalStatus); // atcommand.cpp:3012, 3075: AG_GOAL_STATUS with no value
        return next;
    }

    /// <summary>ACMD_FUNC(itemreset): deletes every stack that is not equipped. Returns the stacks deleted.</summary>
    public static int ResetItems(Player p, GameData data)
    {
        var n = 0;
        foreach (var it in p.Inventory.Where(i => i.Amount > 0 && i.Equip == 0).OrderBy(i => i.Index).ToList())
            if (InventoryOps.Delete(p, data, it.Index, it.Amount)) n++;
        return n;
    }

    /// <summary>pc_resetstate: stats back to 1 and the points of the current level back.</summary>
    public static void ResetState(Player p, GameData data)
    {
        var c = p.Character;
        var max = Experience.MaxBaseLevel(p, data);
        if (c.BaseLevel > max)
        {
            c.BaseLevel = (short)max;
            EnterSequence.Par(p, Sp.BaseLevel, c.BaseLevel);
        }
        c.StatusPoint = (int)data.StatPoints.TablePoint(c.BaseLevel);
        c.TraitPoint = (int)data.StatPoints.TraitTablePoint(c.BaseLevel);
        var mapId = data.Jobs.Get(c.Class)?.MapId ?? 0;
        if ((mapId & JobDb.JoblUpper) != 0 || data.Jobs.IsPrimaryFourth(mapId))
            c.StatusPoint += data.Battle.Get("transcendent_status_points", 52);
        if (data.Jobs.IsTraitJob(mapId)) c.TraitPoint += data.Battle.Get("trait_points_job_change", 7);
        c.Str = c.Agi = c.Vit = c.Int = c.Dex = c.Luk = 1;
        c.Pow = c.Sta = c.Wis = c.Spl = c.Con = c.Crt = 0;
        // pc.cpp:9383-9410: clif_updatestatus SP_STR..SP_CRT, SP_USTR..SP_UCRT, SP_STATUSPOINT, SP_TRAITPOINT, all before
        // status_calc_pc, so the bonus is the old total minus the new base. Live batch 27 (@clonestat): rathena sent
        // STR 1 +4 and the trait lines; ro_server sent the totals after the recalculation and no trait lines.
        // Ported from rathena src/map/pc.cpp:9369-9420 (commit 1c33058), GPL-3.0
        EnterSequence.SendCoupleStats(p, p.Status);
        EnterSequence.SendTraitStats(p);
        for (var sp = Sp.Str; sp <= Sp.Luk; sp++)
            p.Send(new ZcStatusChange { StatusId = (ushort)(Sp.UStr + sp - Sp.Str), Value = (byte)StatPoints.NeedPoints(p, data, sp, 1) });
        for (var sp = ScriptStats.Pow; sp <= ScriptStats.Crt; sp++)
            p.Send(new ZcStatusChange { StatusId = (ushort)(ScriptStats.UPow + sp - ScriptStats.Pow), Value = (byte)ScriptStats.NeedTraitPoints(p, data, sp, 1) });
        EnterSequence.Par(p, Sp.StatusPoint, c.StatusPoint);
        EnterSequence.Par(p, Experience.SpTraitPoint, c.TraitPoint);
        StatusNotify.Recalc(p, data); // status_calc_pc(SCO_NONE); sends the changed totals
    }

    /// <summary>pc_resetskill(sd, 0), reduced (see the file header). Returns the points refunded.</summary>
    public static int ResetSkills(Player p)
    {
        var novice = (p.Character.Class switch { 0 or 4001 or 4023 => true, _ => false });
        var points = 0;
        foreach (var (id, lv) in p.Skills.ToList())
        {
            if (lv == 0 || id == 0) continue;
            if (id == NvBasic && !novice) continue; // do not reset basic skill
            points += lv;
            p.Skills.Remove(id);
        }
        p.Character.SkillPoint += points;
        return points;
    }

    /// <summary>status_percent_heal(sd, 100, 100).</summary>
    private static void PercentHealFull(Player p)
    {
        var c = p.Character;
        if (c.Hp <= 0) return;
        if (c.Hp != c.MaxHp) { c.Hp = c.MaxHp; EnterSequence.Par(p, Sp.Hp, c.Hp); }
        if (c.Sp != c.MaxSp) { c.Sp = c.MaxSp; EnterSequence.Par(p, Sp.Sp_, c.Sp); }
    }

    /// <summary>pc_baselevelchanged: take off gear whose maximum level is now exceeded.</summary>
    private static void BaseLevelChanged(Player p, GameData data)
    {
        foreach (var it in p.Inventory.Where(i => i.Equip != 0).ToList())
            if (data.Items.Get(it.NameId) is { EquipLevelMax: > 0 } d && p.Character.BaseLevel > d.EquipLevelMax)
                InventoryOps.Unequip(p, data, it);
        Quests.QuestInfo.Show(p); // pc.cpp:8314 pc_show_questinfo
    }
}
