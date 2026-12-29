// Skill tree, skill points and job change. Ported from rathena src/map/pc.cpp (commit 1c33058), GPL-3.0:
//   pc_calc_skillpoint 2518-2540, pc_calc_skilltree 2601-2800, pc_check_skilltree 2802-2870,
//   pc_calc_skilltree_normalize_job_sub 2893-2977 and pc_calc_skilltree_normalize_job 2979-3005,
//   pc_checkskill 7325-7345, pc_skillup 9129-9180, pc_jobchange 10846-11060;
// and src/map/clif.cpp clif_skillinfoblock 5695-5770, clif_skillup 5831-5850, clif_skillinfo 5854-5880;
// skill_get_range2 src/map/skill.cpp:324-370.
// p.Skills keeps the learned (permanent) levels that are saved; PlayerSkills.Tree is the set of skill
// ids the tree shows (status.skill[i].id != 0). Left out: plagiarism / reproduce / granted skill flags
// (SKILL_FLAG_PLAGIARIZED, PERM_GRANTED), pc_grant_allskills (PC_PERM_ALL_SKILL),
// guild and homunculus skills in pc_skillup, the JOBCHANGE2ND/3RD/4TH
// variables (the first and second class maximum job levels are used instead), the Star
// Gladiator resets and killing clones on job change.
// The Taekwon ranker tree (pc.cpp:2753-2780) gives every skill of the tree at its maximum: unlearned ones as
// Temporary (SKILL_FLAG_TEMPORARY), learned ones in Replaced (SKILL_FLAG_REPLACED_LV_0 + the saved level, which
// p.Skills keeps). pc_skillup recalculates the tree when the last point is spent (pc.cpp:9161-9162),
// pc_resetskill does nothing for a ranker (pc.cpp:9440-9441), pc_jobchange rebuilds the fame lists
// (pc.cpp:10917, 11076-11089; Social/Fame.cs).
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>Per-player skill state that is not saved (rathena keeps it in status.skill[] ids and ud.skillunit etc.).</summary>
public sealed class PlayerSkills
{
    /// <summary>Skill ids the current tree shows (status.skill[i].id).</summary>
    public HashSet<int> Tree { get; } = [];
    /// <summary>False until pc_calc_skilltree ran once; until then pc_checkskill trusts the saved levels.</summary>
    public bool Calculated { get; internal set; }
    /// <summary>skill_blockpc_start: skill id to the tick its cooldown ends.</summary>
    public Dictionary<int, long> Cooldowns { get; } = new();
    /// <summary>Cooldowns read from the database (skill id, ms left), started when the player enters a map (skill_cooldown_load).</summary>
    public List<(int SkillId, long Left)> PendingCooldowns { get; } = [];

    /// <summary>sd->skillitem / skillitemlv / skillitem_keep_requirement: the skill an item (itemskill) lets the player cast once.</summary>
    public int SkillItem { get; set; }
    public int SkillItemLv { get; set; }
    public bool SkillItemKeepRequirement { get; set; }
    /// <summary>sd->itemid / sd->itemindex: the item pc_useitem ran last (a delay-consume item is taken when its skill is cast).</summary>
    public int ItemId { get; set; }
    public int ItemIndex { get; set; } = -1;
    /// <summary>sd->menuskill_id / menuskill_val: the skill whose menu (warp list, identify list) is open.</summary>
    public int MenuSkillId { get; set; }
    public int MenuSkillVal { get; set; }
    /// <summary>status.memo_point[MAX_MEMOPOINTS]: Warp Portal memo points (map "" = empty).</summary>
    public MemoPoint[] Memo { get; } = [new(), new(), new()];

    /// <summary>sd->state.showdelay: show USESKILL_FAIL_SKILLINTERVAL; null = the login default !(display_skill_fail&amp;2) (pc.cpp:2170).</summary>
    public bool? ShowDelay { get; set; }

    /// <summary>sd->state.arrow_atk: the attack or skill being done shoots the worn ammo (Ammo.cs).</summary>
    public bool ArrowAtk { get; set; }

    /// <summary>sd->spiritball: the spirit spheres around the player (Skills/MonkSkills.cs SpiritBalls).</summary>
    public int SpiritBall { get; internal set; }
    /// <summary>sd->soulball: the soul energy of a Soul Reaper (pc_addsoulball / pc_delsoulball; Api/SkillApiService.cs).</summary>
    public int SoulBall { get; internal set; }
    /// <summary>sd->soulball_old: the souls SOA_EXORCISM_OF_MALICIOUS_SOUL used up (exorcismofmalicioussoul.cpp).</summary>
    public int SoulBallOld { get; set; }
    /// <summary>sd->servantball / servantball_old: the Dragon Knight's servant weapons (DragonKnightSkills.cs).</summary>
    public int ServantBall { get; internal set; }
    public int ServantBallOld { get; set; }
    /// <summary>sd->servant_sign[MAX_SERVANT_SIGN]: the ids of the units this player marked with DK_SERVANT_W_SIGN.</summary>
    public int[] ServantSign { get; } = new int[5];
    /// <summary>skill_id_dance / skill_lv_dance / skill_id_old: the last song, for Encore.</summary>
    public int SkillIdDance { get; set; }
    public int SkillLvDance { get; set; }
    public int SkillIdOld { get; set; }
    /// <summary>skill_id_song / skill_lv_song: the last Troubadour / Trouvere song, for TR_RETROSPECTION.</summary>
    public int SkillIdSong { get; set; }
    public int SkillLvSong { get; set; }
    /// <summary>sd->abyssball: the Abyss Chaser's abyss spheres (AbyssChaserSkills).</summary>
    public int AbyssBall { get; set; }
    /// <summary>sd->skill_lv_old: the level of the cast SA_CASTCANCEL interrupted (SageSkills.CastCancel).</summary>
    public int SkillLvOld { get; set; }
    /// <summary>sd->spiritball_old: the spheres the player had (or a skill used) when the cast was checked.</summary>
    public int SpiritBallOld { get; set; }
    /// <summary>sd->spirit_timer[]: one expiry per sphere, the soonest first.</summary>
    internal List<TimerHandle> SpiritTimers { get; } = [];
    /// <summary>Spheres carried over a map change: the time each had left (the timers belong to the old map's actor).</summary>
    internal List<long> SpiritCarried { get; } = [];
    /// <summary>sd->menuskill_val2.</summary>
    public int MenuSkillVal2 { get; set; }
    /// <summary>sd->cloneskill_idx's skill and level (Plagiarism, RogueSkills.cs): not in p.Skills, kept in CLONE_SKILL / CLONE_SKILL_LV.</summary>
    public int CloneSkillId { get; set; }
    public int CloneSkillLv { get; set; }
    /// <summary>True once the clone was read from the character variables (pc.cpp:2406-2416).</summary>
    public bool CloneLoaded { get; set; }
    /// <summary>sd->reproduceskill_idx's skill and level (SC_REPRODUCE, ShadowChaserSkills.cs), kept in REPRODUCE_SKILL / REPRODUCE_SKILL_LV.</summary>
    public int ReproduceSkillId { get; set; }
    public int ReproduceSkillLv { get; set; }
    public bool ReproduceLoaded { get; set; }
    /// <summary>pc_issit (the sit action is not ported yet; RogueSkills.SkillSit sets it).</summary>
    public bool Sitting { get; set; }
    /// <summary>sd->message: the Talkie Box / Graffiti text of the last CZ_USE_SKILL_TOGROUND_WITHTALKBOX2.</summary>
    public byte[] Message { get; set; } = [];
    /// <summary>sd->devotion[MAX_DEVOTION]: the players this Crusader protects (Skills/Devotion.cs).</summary>
    public int[] Devotion { get; } = new int[5];
    /// <summary>sd->state.gangsterparadise.</summary>
    public bool GangsterParadise { get; set; }
    /// <summary>sd->state.rest: two Taekwon with TK_HPTIME / TK_SPTIME sit near each other (skill_sit_in).</summary>
    public bool Rest { get; set; }
    /// <summary>sd->potion_success_counter: condensed potions made in a row (Skills/ProduceMix.cs).</summary>
    public int PotionSuccessCounter { get; set; }

    public void ClearSkillItem() { SkillItem = SkillItemLv = 0; SkillItemKeepRequirement = false; }

    /// <summary>SKILL_FLAG_TEMPORARY skills: skill id to level, not saved (the SC_SPIRIT skills, pc.cpp:2742-2747, 2785-2799).</summary>
    public Dictionary<int, int> Temporary { get; } = new();

    /// <summary>SKILL_FLAG_REPLACED_LV_0 skills: learned skills shown at another level (the Taekwon ranker's maximum);
    /// skill id to that level. p.Skills keeps the saved level.</summary>
    public Dictionary<int, int> Replaced { get; } = new();

    /// <summary>The skills the equipment scripts grant (pc_skill ADDSKILL_TEMP / ADDSKILL_TEMP_ADDLEVEL, e.g. the wedding
    /// rings' WE_* skills): skill id to the level they give. Rebuilt by every status_calc_pc; pc_checkskill and the
    /// skill list read it before the learned level.</summary>
    public Dictionary<int, int> ItemSkills { get; } = new();
}

/// <summary>s_point_str.</summary>
public sealed class MemoPoint
{
    public string Map { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
}

public static class SkillTree
{
    private const long MapIdNovice = 0x0, MapIdSuperNovice = 0x100, MapIdSummoner = 0x0a;
    private const long FirstMask = 0xff, SecondMask = 0xfff, ThirdMask = 0xffff;

    /// <summary>pc_checkskill: the learned level when the tree has the skill.</summary>
    public static int Check(Player p, int skillId)
    {
        if (GuildActiveSkills.IsGuildSkill(skillId)) return GuildActiveSkills.Level(p, skillId); // SKILL_CHK_GUILD (pc.cpp:7341-7345)
        if (p.SkillState.ItemSkills.TryGetValue(skillId, out var granted)) return granted; // equipment: TEMPORARY or REPLACED_LV_*
        if (p.SkillState.Replaced.TryGetValue(skillId, out var replaced)) return replaced; // SKILL_FLAG_REPLACED_LV_*
        var lv = p.Skills.GetValueOrDefault(skillId);
        if (lv == 0 && p.SkillState.Temporary.TryGetValue(skillId, out var temp)) return temp; // SKILL_FLAG_TEMPORARY
        if (lv == 0) return Math.Max(RogueSkills.CloneLevel(p, skillId), ShadowChaserSkills.ReproduceLevel(p, skillId)); // the plagiarized skill (SKILL_FLAG_PLAGIARIZED)
        return !p.SkillState.Calculated || p.SkillState.Tree.Contains(skillId) ? lv : 0;
    }

    // Ported from rathena src/map/pc.cpp:2518-2540 (commit 1c33058), GPL-3.0
    public static int SkillPoint(Player p, GameData data)
    {
        var points = 0;
        var st = p.SkillState;
        foreach (var (id, lv) in p.Skills)
        {
            if (lv <= 0 || data.Skills.Get(id) is not { } s) continue;
            // status.skill[i].id: only the skills the current tree shows count (every saved skill before the first tree)
            if (st.Calculated && !st.Tree.Contains(id)) continue;
            if ((!s.Inf2.Contains("IsQuest") || data.Battle.Get("quest_skill_learn", 0) != 0) && (!s.Inf2.Contains("IsWedding") || s.Inf2.Contains("IsSpirit")))
                points += lv;
        }
        return points;
    }

    private static long MapId(GameData data, int job) => data.Jobs.Get(job)?.MapId ?? -1;

    /// <summary>pc_mapid2jobid without a sex: the lowest job id that has this job tree id.</summary>
    public static int JobOf(GameData data, long mapId)
    {
        var best = -1;
        foreach (var id in data.Jobs.JobIds.Values)
            if (data.Jobs.Get(id) is { } j && j.MapId == mapId && (best < 0 || id < best)) best = id;
        return best;
    }

    /// <summary>
    /// pc_mapid2jobid(class_, sd->status.sex): Bard / Dancer, Minstrel / Wanderer, Kagerou / Oboro and the other
    /// sex pairs follow the player's sex. Falls back to <see cref="JobOf(GameData, long)"/> for ids the table lacks.
    /// </summary>
    public static int JobOf(GameData data, long mapId, Player p)
    {
        var job = Data.JobNames.JobOfMapId(data.Jobs, mapId, p.Character.Sex == "F" ? 0 : 1);
        return job >= 0 ? job : JobOf(data, mapId);
    }

    // Ported from rathena src/map/pc.cpp:2893-2994 (commit 1c33058), GPL-3.0
    /// <summary>pc_calc_skilltree_normalize_job: the job whose tree the player may use with the points spent.</summary>
    public static int NormalizeJob(Player p, GameData data)
    {
        var cls = MapId(data, p.Character.Class);
        // pc.cpp:2980: !battle_config.skillup_limit || pc_has_permission(sd, PC_PERM_ALL_SKILL) (sd->permissions since local
        // batch 25; only with a loaded groups.yml, which otherwise grants every permission)
        if (cls < 0 || data.Battle.Get("player_skillup_limit", 1) == 0
            || (data.Groups.Loaded && p.HasPermission(data.Groups, Data.PcPermission.AllSkill))) return p.Character.Class;
        var c = NormalizeJobSub(p, data, cls);
        if ((cls & JoblUpper) != 0 && JobOf(data, c | JoblUpper, p) >= 0) c |= JoblUpper; // pc.cpp:2975-2979
        if ((cls & JoblBaby) != 0 && JobOf(data, c | JoblBaby, p) >= 0) c |= JoblBaby; // pc.cpp:2981-2985
        if (data.Jobs.IsPrimaryFourth(cls) && !data.Jobs.IsPrimaryFourth(c)) c |= JoblUpper; // pc.cpp:2987-2990
        var job = JobOf(data, c, p); // pc_mapid2jobid(job, sd->status.sex) (pc.cpp:2606, 2809)
        return job < 0 ? p.Character.Class : job;
    }

    // Ported from rathena src/map/pc.cpp:2893-2967 (commit 1c33058), GPL-3.0
    // change_level_2nd/3rd/4th are the max job level of the previous job here (the JOBCHANGE*_VAR registers are not kept).
    private static long NormalizeJobSub(Player p, GameData data, long cls)
    {
        var skillPoint = SkillPoint(p, data);
        if ((cls & FirstMask) != MapIdSummoner)
        {
            var noviceSkills = (data.Jobs.Get(0)?.MaxJobLevel ?? 10) - 1;
            if (skillPoint < noviceSkills) return MapIdNovice;
            skillPoint -= noviceSkills;
        }
        if ((cls & Jobl2) != 0 && (cls & SecondMask) != MapIdSuperNovice)
        {
            var first = cls & FirstMask;
            var firstJob = JobOf(data, first, p);
            var change2nd = firstJob >= 0 ? data.Jobs.Get(firstJob)?.MaxJobLevel ?? 0 : 0;
            if (firstJob > 0 && skillPoint < change2nd - 1) return first;
            skillPoint -= change2nd - 1;
        }
        if ((cls & JoblThird) != 0)
        {
            var second = cls & SecondMask;
            var secondJob = JobOf(data, second, p);
            var change3rd = secondJob >= 0 ? data.Jobs.Get(secondJob)?.MaxJobLevel ?? 0 : 0;
            if (secondJob > 0 && skillPoint < change3rd - 1) return second;
            skillPoint -= change3rd - 1;
        }
        if ((cls & JoblFourth) != 0)
        {
            var third = cls & ThirdMask;
            var thirdJob = JobOf(data, third, p);
            var change4th = thirdJob >= 0 ? data.Jobs.Get(thirdJob)?.MaxJobLevel ?? 0 : 0;
            if (thirdJob > 0 && skillPoint < change4th - 1) return third;
        }
        return cls;
    }

    /// <summary>
    /// The job level of a third job; for a fourth job sd->change_level_4th (pc.cpp:10883), which is the highest level of its
    /// third job here as in <see cref="NormalizeJobSub"/>.
    /// </summary>
    internal static int ThirdJobLevel(Player p)
    {
        if (p.Map?.Data is not { } data || MapId(data, p.Character.Class) is var cls && (cls < 0 || (cls & JoblFourth) == 0)) return p.Character.JobLevel;
        var third = JobOf(data, cls & ThirdMask, p);
        return third > 0 && data.Jobs.Get(third) is { } job ? job.MaxJobLevel : p.Character.JobLevel;
    }

    /// <summary>
    /// pc_skill with ADDSKILL_TEMP (addLevel false: the higher of the current and the given level) or
    /// ADDSKILL_TEMP_ADDLEVEL (added on top), called by an equipment script while status_calc_pc runs.
    /// </summary>
    // Ported from rathena src/map/pc.cpp:5466-5486 (commit 1c33058), GPL-3.0
    public static void AddItemSkill(Player p, int skillId, int level, bool addLevel)
    {
        var cur = Check(p, skillId);
        p.SkillState.ItemSkills[skillId] = addLevel ? cur + level : Math.Max(cur, level);
    }

    /// <summary>pc_calc_skilltree: rebuild the ids the tree shows.</summary>
    // Ported from rathena src/map/pc.cpp:2601-2800 (commit 1c33058), GPL-3.0
    public static void Calc(Player p, GameData data)
    {
        var st = p.SkillState;
        var jobId = NormalizeJob(p, data); // pc.cpp:2605: before the ids are cleared, so the points of the old tree count
        st.Tree.Clear();
        st.Temporary.Clear();
        st.Replaced.Clear(); // the ranker levels are restored (pc.cpp:2641-2650)
        st.Calculated = true;
        // NV_TRICKDEAD granted to non-novices is cleared (PERM_GRANTED skills only; not ported)
        Passes(p, data, jobId, checkOnly: false);
        TaekwonRankerTree(p, data, jobId); // pc.cpp:2753-2780
        SpiritLinkedSongs(p); // pc.cpp:2784-2799
        RogueSkills.LoadClone(p, p.Map?.World?.CharVariables); // pc.cpp:2406-2416
        if (RogueSkills.CloneLevel(p, st.CloneSkillId) > 0 && data.Skills.Get(st.CloneSkillId) is not null) st.Tree.Add(st.CloneSkillId);
        ShadowChaserSkills.LoadReproduce(p, p.Map?.World?.CharVariables); // pc.cpp:2417-2427
        if (ShadowChaserSkills.ReproduceLevel(p, st.ReproduceSkillId) > 0 && data.Skills.Get(st.ReproduceSkillId) is not null) st.Tree.Add(st.ReproduceSkillId);
    }

    // Ported from rathena src/map/pc.cpp:2753-2780 (commit 1c33058), GPL-3.0
    /// <summary>
    /// pc_calc_skilltree's Taekwon ranker bonus tree: once every skill point is spent, a ranker (not on the Novice
    /// tree) has every skill of the tree except quest and wedding skills at its maximum, as bonus skills that are not
    /// saved and go when the rank does.
    /// </summary>
    private static void TaekwonRankerTree(Player p, GameData data, int jobId)
    {
        if (jobId == 0 || p.Character.SkillPoint != 0 || !Social.Fame.IsTaekwonRanker(p, data)) return; // class_ > 0
        var st = p.SkillState;
        foreach (var (skid, _) in data.SkillTree.Of(jobId))
        {
            if (data.Skills.Get(skid) is not { } s) continue;
            if (s.Inf2.Contains("IsQuest") || s.Inf2.Contains("IsWedding")) continue; // Do not include Quest/Wedding skills.
            var max = data.SkillTree.MaxLevel(skid, p.Character.Class, data.Skills);
            if (st.Tree.Add(skid) && p.Skills.GetValueOrDefault(skid) == 0) st.Temporary[skid] = max; // id was 0: SKILL_FLAG_TEMPORARY
            else if (skid == SkillIds.NV_BASIC) p.Skills[skid] = max; // keeps its flag (permanent): only the level changes
            else st.Replaced[skid] = max; // SKILL_FLAG_REPLACED_LV_0 + the learned level
        }
    }

    /// <summary>pc_calc_skilltree's SL_BARDDANCER part: the other sex's song at level 10 when one's own is at 10 (ADDSKILL_TEMP).</summary>
    // Ported from rathena src/map/pc.cpp:2784-2799 (commit 1c33058), GPL-3.0
    private static void SpiritLinkedSongs(Player p)
    {
        if (!SoulLinkerSkills.HasSpirit(p, SoulLinkerSkills.SL_BARDDANCER)) return;
        var male = p.Character.Sex == "M";
        foreach (var (ba, dc) in new[] { (SkillIds.BA_WHISTLE, SkillIds.DC_HUMMING), (SkillIds.BA_ASSASSINCROSS, SkillIds.DC_DONTFORGETME),
                     (SkillIds.BA_POEMBRAGI, SkillIds.DC_FORTUNEKISS), (SkillIds.BA_APPLEIDUN, SkillIds.DC_SERVICEFORYOU) })
        {
            int own = male ? ba : dc, other = male ? dc : ba;
            if (Check(p, own) < 10) continue;
            p.SkillState.Tree.Add(other);
            if (p.Skills.GetValueOrDefault(other) == 0) p.SkillState.Temporary[other] = 10;
        }
    }

    /// <summary>pc_check_skilltree: add skills whose requirements are now met. True when the tree grew.</summary>
    // Ported from rathena src/map/pc.cpp:2802-2870 (commit 1c33058), GPL-3.0
    public static bool CheckTree(Player p, GameData data)
    {
        if (data.Battle.Get("player_skillfree", 0) != 0) return false;
        return Passes(p, data, NormalizeJob(p, data), checkOnly: true);
    }

    private static bool Passes(Player p, GameData data, int jobId, bool checkOnly)
    {
        var tree = data.SkillTree.Of(jobId);
        var st = p.SkillState;
        var skillfree = data.Battle.Get("player_skillfree", 0) != 0;
        var grew = false;
        bool flag;
        do
        {
            flag = false;
            foreach (var (skid, entry) in tree)
            {
                if (st.Tree.Contains(skid)) continue;
                var fail = false;
                if (!skillfree)
                {
                    foreach (var (need, lv) in entry.Need)
                        if (Check(p, need) < lv) { fail = true; break; }
                    if (p.Character.BaseLevel < entry.BaseLevel) fail = true;
                    if (p.Character.JobLevel < entry.JobLevel) fail = true;
                }
                if (fail) continue;
                var s = data.Skills.Get(skid);
                if (s is null) continue;
                if (p.Skills.GetValueOrDefault(skid) == 0 && ((s.Inf2.Contains("IsQuest") && data.Battle.Get("quest_skill_learn", 0) == 0)
                    || s.Inf2.Contains("IsWedding") || (s.Inf2.Contains("IsSpirit") && !p.Sc.Has(TaekwonSc.Spirit))))
                    continue; // cannot be learned by normal means
                st.Tree.Add(skid);
                if (s.Inf2.Contains("IsSpirit") && !checkOnly) st.Temporary[skid] = 1; // pc.cpp:2742-2747: level 1, SKILL_FLAG_TEMPORARY
                flag = true;
                grew = true;
            }
        } while (flag);
        _ = checkOnly;
        return grew;
    }

    /// <summary>skill_get_range2 with isServer = false.</summary>
    // Ported from rathena src/map/skill.cpp:324-370 (commit 1c33058), GPL-3.0
    private static readonly int[] ResearchTrapRange = [0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5]; // skill.cpp:355

    public static int Range2(Unit bl, SkillData s, int lv, GameData data)
    {
        var range = s.GetRange(lv);
        if (range < 0)
        {
            if ((data.Battle.Get("skillrange_from_weapon", 0) & (bl is Player ? 1 : bl is Mob ? 2 : 0)) != 0)
                return Battle.Combat.StatusOf(bl).Rhw.Range;
            range *= -1;
        }
        if (s.Inf2.Contains("AlterRangeVulture"))
            range += bl is Player p ? Check(p, SkillIds.AC_VULTURE) : data.Battle.Get("monster_eye_range_bonus", 0);
        if (s.Inf2.Contains("AlterRangeSnakeEye"))
            range += bl is Player p2 ? Check(p2, GunslingerSkills.GS_SNAKEEYE) : data.Battle.Get("monster_eye_range_bonus", 0); // GS_SNAKEEYE
        // skill.cpp:349-360: AlterRangeShadowJump takes NJ_SHADOWJUMP's range at its learned level, AlterRangeRadius adds
        // WL_RADIUS, AlterRangeResearchTrap adds rt_range[RA_RESEARCHTRAP] (players only)
        if (bl is Player sj && s.Inf2.Contains("AlterRangeShadowJump") && data.Skills.Get(NinjaSkills.NJ_SHADOWJUMP) is { } jump)
            range = jump.GetRange(Check(sj, NinjaSkills.NJ_SHADOWJUMP));
        range += ThirdJobExtras.RangeBonus(bl, s); // AlterRangeRadius (skill.cpp:350-353)
        if (bl is Player rt && s.Inf2.Contains("AlterRangeResearchTrap"))
            range += ResearchTrapRange[Math.Clamp(Check(rt, RangerSkills.RA_RESEARCHTRAP), 0, 10)];
        if (range == 0 && bl is not Player) return 9; // mobs: cast range 0 skills get the default 9
        return range;
    }

    private static Skilldata Info(Player p, GameData data, int id)
    {
        var s = data.Skills.Get(id)!;
        var lv = p.Skills.GetValueOrDefault(id);
        var temporary = lv == 0 && p.SkillState.Temporary.TryGetValue(id, out lv); // shown at its level, never upgradable (clif.cpp:5739)
        if (p.SkillState.Replaced.TryGetValue(id, out var replaced)) { lv = replaced; temporary = true; } // SKILL_FLAG_REPLACED_LV_*: not upgradable either
        if (p.SkillState.ItemSkills.TryGetValue(id, out var granted)) { lv = granted; temporary = true; } // an equipment's skill
        // safestrncpy(name, skill_get_name, NAME_LENGTH): at most 23 bytes; the encoder pads to 24
        var raw = System.Text.Encoding.ASCII.GetBytes(s.Name);
        var name = raw.Length > 23 ? raw[..23] : raw;
        return new Skilldata
        {
            Id = (ushort)id, Inf = s.Inf, Level = (ushort)lv, Sp = (ushort)(lv > 0 ? s.Require.Sp[lv - 1] : 0),
            Range2 = (ushort)Range2(p, s, lv, data), Name = name,
            UpFlag = (byte)(!temporary && lv < data.SkillTree.MaxLevel(id, p.Character.Class, data.Skills) ? 1 : 0),
        };
    }

    /// <summary>clif_skillinfoblock: ZC_SKILLINFO_LIST with every skill the tree shows.</summary>
    // Ported from rathena src/map/clif.cpp:5695-5770 (commit 1c33058), GPL-3.0
    // WE_CALLPARTNER is left out of the list and sent after it with ZC_ADD_SKILL and ZC_SKILLINFO_UPDATE2 ("adoption fix",
    // clif.cpp:5712-5716, 5751-5755); recorded on rAthena 2026-12-14 when a wedding ring is put on.
    public static void SendList(Player p, GameData data)
    {
        var list = new ZcSkillinfoList();
        var callPartner = false;
        foreach (var id in p.SkillState.Tree.Union(p.SkillState.ItemSkills.Keys).Order())
        {
            if (data.Skills.Get(id) is null) continue;
            if (id == WeddingSkills.WE_CALLPARTNER) { callPartner = true; continue; }
            list.Skills.Add(Info(p, data, id));
        }
        p.Send(list);
        if (callPartner) AddSkill(p, data, WeddingSkills.WE_CALLPARTNER);
    }

    /// <summary>clif_addskill then clif_skillinfo: ZC_ADD_SKILL and ZC_SKILLINFO_UPDATE2 for one skill the player has.</summary>
    // Ported from rathena src/map/clif.cpp:5774-5806 clif_addskill and 5854-5887 clif_skillinfo (commit 1c33058), GPL-3.0
    public static void AddSkill(Player p, GameData data, int skillId, bool withUpdate = true)
    {
        if (data.Skills.Get(skillId) is null) return;
        var info = Info(p, data, skillId);
        if (info.Level == 0) return; // sd.status.skill[idx].id <= 0
        p.Send(new ZcAddSkill { Skill = info });
        if (withUpdate)
            p.Send(new ZcSkillinfoUpdate2 { SkillId = info.Id, Inf = info.Inf, Level = info.Level, Sp = info.Sp, Range2 = info.Range2, UpFlag = info.UpFlag });
    }

    /// <summary>pc_skillup (CZ_UPGRADE_SKILLLEVEL). True when the level went up.</summary>
    // Ported from rathena src/map/pc.cpp:9129-9180 (commit 1c33058), GPL-3.0
    public static bool SkillUp(Player p, GameData data, int skillId)
    {
        if (p.Homun is not null && HomunSkillTree.IsHomunSkill(skillId)) return HomunSkillTree.SkillUp(p.Homun, skillId); // pc.cpp:9146-9150
        if (data.Skills.Get(skillId) is not { } s) return false;
        var c = p.Character;
        var lv = p.Skills.GetValueOrDefault(skillId);
        if (c.SkillPoint <= 0 || !p.SkillState.Tree.Contains(skillId) || lv >= data.SkillTree.MaxLevel(skillId, c.Class, data.Skills)
            || p.SkillState.Replaced.ContainsKey(skillId)) // SKILL_FLAG_PERMANENT only: no raising a granted skill
            return false;
        p.Skills[skillId] = ++lv;
        c.SkillPoint--;
        if (s.Inf == 0) StatusNotify.Recalc(p, data); // only passives change the status
        else if (c.SkillPoint == 0 && Social.Fame.IsTaekwonRanker(p, data)) Calc(p, data); // pc.cpp:9161-9162: grant all TK Ranker skills
        else CheckTree(p, data);
        var up = lv < data.SkillTree.MaxLevel(skillId, c.Class, data.Skills);
        p.Send(new ZcSkillinfoUpdate
        {
            SkillId = (ushort)skillId, Level = (ushort)lv, Sp = (ushort)s.Require.Sp[lv - 1],
            Range2 = (ushort)Range2(p, s, lv, data), UpFlag = (byte)(up ? 1 : 0),
        });
        EnterSequence.Par(p, Sp.SkillPoint, c.SkillPoint);
        SendList(p, data);
        return true;
    }

    /// <summary>pc_jobchange(sd, job, upper). False when nothing changes or the job is unknown.</summary>
    // Ported from rathena src/map/pc.cpp:10846-11060 (commit 1c33058), GPL-3.0
    public static bool JobChange(MapInstance? map, Player p, GameData data, int job, int upper)
    {
        if (job < 0 || data.Jobs.Get(job) is not { } info) return false;
        var bClass = info.MapId;
        // -1, the jobchange buildin's default, takes the job as given: nothing of the old job is kept (pc.cpp:10855-10866)
        if (upper == 1) bClass |= JoblUpper;
        else if (upper == 2) bClass |= JoblBaby;
        // pc_mapid2jobid(b_class, sd->status.sex): Bard / Dancer, Kagerou / Oboro and the like follow the sex (pc.cpp:10867-10869)
        job = Data.JobNames.JobOfMapId(data.Jobs, bClass, p.Character.Sex == "F" ? 0 : 1);
        if (job < 0) job = JobOf(data, bClass);
        if (job < 0 || data.Jobs.Get(job) is null) return false;
        var c = p.Character;
        var previous = MapId(data, c.Class);
        if (bClass == previous) return false;

        // pc.cpp:10903-10905: changing the class tree ends the statuses of the old tree's skills (StatusDatabase::changeSkillTree),
        // e.g. a Paladin's self Gospel that would block every skill of the new job (status.cpp:2117)
        if ((bClass & JobDb.SecondMask) != (previous & JobDb.SecondMask) && map is not null && p.OnMap)
            ScriptUnits.EndClassStatuses(map, p, data, 0);

        var oldJob = c.Class; // pc.cpp:10917: fame_flag = pc_famerank(char_id, the old class)
        c.Class = (short)job;
        c.Body = c.Class;
        c.JobLevel = 1;
        c.JobExp = 0;
        if (c.BaseLevel > data.Jobs.Get(job)!.MaxBaseLevel)
        {
            c.BaseLevel = (short)data.Jobs.Get(job)!.MaxBaseLevel;
            c.BaseExp = 0;
            PlayerCommands.ResetState(p, data);
            EnterSequence.Par(p, Sp.StatusPoint, c.StatusPoint);
            EnterSequence.Par(p, Sp.BaseLevel, c.BaseLevel);
            EnterSequence.LongPar(p, Sp.BaseExp, c.BaseExp);
            EnterSequence.LongPar(p, Sp.NextBaseExp, Experience.NextBaseExp(p, data));
        }
        var wasUpper = (previous & JoblUpper) != 0 || data.Jobs.IsPrimaryFourth(previous);
        var isUpper = (bClass & JoblUpper) != 0 || data.Jobs.IsPrimaryFourth(bClass);
        var tsp = data.Battle.Get("transcendent_status_points", 52);
        if (isUpper && !wasUpper) { c.StatusPoint += tsp; EnterSequence.Par(p, Sp.StatusPoint, c.StatusPoint); }
        else if (!isUpper && wasUpper)
        {
            if (c.StatusPoint < tsp) PlayerCommands.ResetState(p, data);
            else { c.StatusPoint -= tsp; EnterSequence.Par(p, Sp.StatusPoint, c.StatusPoint); }
        }
        for (var sp = Sp.Str; sp <= Sp.Luk; sp++)
            p.Send(new ZcStatusChange { StatusId = (ushort)(Sp.UStr + sp - Sp.Str), Value = (byte)StatPoints.NeedPoints(p, data, sp, 1) });
        // pc.cpp:10956-10980 (rathena 1c33058, GPL-3.0): give or take the trait points of a trait job
        var wasTrait = data.Jobs.IsTraitJob(previous);
        var isTrait = data.Jobs.IsTraitJob(bClass);
        var tjc = data.Battle.Get("trait_points_job_change", 7);
        var traitChanged = false;
        if (isTrait && !wasTrait) { c.TraitPoint += tjc; traitChanged = true; }
        else if (!isTrait && wasTrait)
        {
            if (c.TraitPoint < tjc) PlayerCommands.ResetState(p, data); // trait points already used: force a reset
            else { c.TraitPoint = 0; traitChanged = true; }
        }
        if (traitChanged)
        {
            EnterSequence.Par(p, Experience.SpTraitPoint, c.TraitPoint);
            for (var sp = ScriptStats.Pow; sp <= ScriptStats.Crt; sp++)
                p.Send(new ZcStatusChange { StatusId = (ushort)(ScriptStats.UPow + sp - ScriptStats.Pow), Value = (byte)ScriptStats.NeedTraitPoints(p, data, sp, 1) });
        }
        EnterSequence.Par(p, Sp.JobLevel, c.JobLevel);
        EnterSequence.LongPar(p, Sp.JobExp, c.JobExp);
        EnterSequence.LongPar(p, Sp.NextJobExp, Experience.NextJobExp(p, data));

        // pc.cpp:10985-10990: unequip what the new job cannot use (pc_unequipitem flag 2: no recalc here); ammo last (EQI_AMMO)
        foreach (var it in p.Inventory.Where(i => i.Equip != 0 && i.Amount > 0).OrderBy(i => (i.Equip & (uint)Data.EquipPos.Ammo) != 0).ToList())
            if (it.Equip != 0 && !Items.InventoryOps.IsEquipOk(p, data, it))
                Items.InventoryOps.Unequip(p, data, it, notify: true, recalc: false);

        // Change look, if disguised, you need to undisguise to correctly calculate new job sprite (pc.cpp:10993-10996)
        if (p.Disguise != 0 && map is not null) Units.Disguise.Set(map, p, 0, data);
        // status_set_viewdata + clif_changelook LOOK_BASE, LOOK_HAIR, LOOK_CLOTHES_COLOR, LOOK_BODY2 (ZC_SPRITE_CHANGE2)
        void Look(byte type, int val)
        {
            var packet = new ZcSpriteChange2 { Aid = (uint)p.Id, Type = type, Val = (uint)val };
            if (map is not null && p.OnMap) Units.Disguise.SendAreaWos(map, p, p.X, p.Y, packet, x => x.Aid = Units.Disguise.SelfId(p)); // clif.cpp:4101-4103
            else p.Send(packet);
        }
        Units.ViewData.Reset(p); // status_set_viewdata(sd, job): the mounted sprite for a rider, a changebase ends
        Look(0, p.ViewClass);
        Look(1, c.Hair);
        Look(7, c.ClothesColor);
        Look(13, c.Body);

        Calc(p, data);
        SendList(p, data);
        // pc.cpp:11010-11015: the elemental, the vending shop and the buying store end
        ElementalPort.OwnerGone(map, p);
        Items.Vending.Close(p);
        Items.BuyingStore.Close(p);
        if (map is not null) MobClones.KillOnJobChange(map, p); // pc.cpp:11017 jobchange_killclone
        // pc.cpp:11019-11041: Peco, falcon, dragon and warg without their skills go; the Mado Gear always goes
        var opt = c.Option;
        if ((opt & UnitOption.OptionRiding) != 0 && Check(p, SkillIds.KN_RIDING) == 0) opt &= ~UnitOption.OptionRiding;
        if ((opt & UnitOption.OptionFalcon) != 0 && Check(p, SkillIds.HT_FALCON) == 0) opt &= ~UnitOption.OptionFalcon;
        if ((opt & UnitOption.OptionDragon) != 0 && Check(p, RuneKnightSkills.RK_DRAGONTRAINING) == 0) opt &= ~UnitOption.OptionDragon;
        if ((opt & UnitOption.OptionWugRider) != 0 && Check(p, RangerSkills.RA_WUGMASTERY) == 0) opt &= ~UnitOption.OptionWugRider;
        if ((opt & UnitOption.OptionWug) != 0 && Check(p, RangerSkills.RA_WUGMASTERY) == 0) opt &= ~UnitOption.OptionWug;
        opt &= ~UnitOption.OptionMadogear; // You do not need a skill for this.
        if (opt != c.Option) ScriptUnits.SetOption(p, data, opt);
        // pc.cpp:11043-11044: a job without AM_CALLHOMUN sends the homunculus away (hom_vaporize HOM_ST_ACTIVE: to rest)
        if (p.Homun is { IsActive: true } && Check(p, SkillIds.AM_CALLHOMUN) == 0)
            Units.HomunculusPort.Vaporize(map, p, Units.HomState.Active, data);
        // #ifdef NEW_CARTS: a job without Push Cart loses the cart (pc.cpp:11037-11038, pc_setcart(sd, 0))
        if (Items.CartState.Of(p).On && Check(p, Items.Cart.SkillPushCart) == 0 && map?.World is { } world)
            Items.Cart.Set(world, p, 0);
        UnitSkill.CheckAllowSkill(p, data); // pc.cpp:11059
        // status_calc_pc(SCO_FORCE) starts with pc_calc_skilltree and deletes the skills the new tree lost (live batch 47)
        StatusNotify.Recalc(p, data);
        // pc_equiplookall (pc.cpp:11060, 11097-11107): weapon and shield, shoes, the three headgears and the robe
        PlayerLook.Send(p, data, PlayerLook.LookWeapon, 0);
        PlayerLook.Send(p, data, PlayerLook.LookShoes, 0);
        PlayerLook.Send(p, data, PlayerLook.LookHeadBottom, c.HeadBottom);
        PlayerLook.Send(p, data, PlayerLook.LookHeadTop, c.HeadTop);
        PlayerLook.Send(p, data, PlayerLook.LookHeadMid, c.HeadMid);
        PlayerLook.Send(p, data, PlayerLook.LookRobe, c.Robe);
        // pc.cpp:11061 pc_show_questinfo: icons whose condition no longer holds for the new job go (QTYPE_NONE), new ones
        // appear. Live batch 27: rAthena sent three ZC_QUEST_NOTIFY_EFFECT 9999 in prontera after @jobchange 8, ro_server none.
        Quests.QuestInfo.Show(p);
        Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.JobChange, c.BaseLevel, job); // pc.cpp:11062
        if (c.PartyId is > 0) (map ?? p.Map)?.Social?.Parties.OnJobChanged(p); // pc.cpp:11063-11074
        Social.Fame.JobChanged(p, data, oldJob); // pc.cpp:11076-11089: chrif_buildfamelist
        return true;
    }

    /// <summary>clif_deleteskill: ZC_SKILLINFO_DELETE, then (PACKETVER_MAIN_NUM >= 20190807) the whole list unless skipped.</summary>
    // Ported from rathena src/map/clif.cpp:5807-5827 (commit 1c33058), GPL-3.0
    public static void Delete(Player p, GameData data, int skillId, bool skipInfoblock = false)
    {
        if (data.Skills.Get(skillId) is null) return;
        p.Send(new ZcSkillinfoDelete { SkillId = (ushort)skillId });
        if (!skipInfoblock) SendList(p, data);
    }

    /// <summary>@skpoint: add (or take, never below 0) skill points. False when the value did not change.</summary>
    // Ported from rathena src/map/atcommand.cpp:2873-2912 (ACMD_FUNC(skillpoint)) (commit 1c33058), GPL-3.0
    public static bool AddSkillPoints(Player p, int points)
    {
        var c = p.Character;
        long now = c.SkillPoint;
        var next = points < 0 ? Math.Max(0, now + points) : Math.Min(int.MaxValue, now + points); // the column is an int here
        if (next == now) return false;
        c.SkillPoint = (int)next;
        EnterSequence.Par(p, Sp.SkillPoint, c.SkillPoint);
        return true;
    }

    /// <summary>pc_allskillup (@allskill): every skill of the job's tree at its tree maximum; skill points go to 0.</summary>
    // Ported from rathena src/map/pc.cpp:9186-9232 and atcommand.cpp:3805-3814 (commit 1c33058), GPL-3.0
    // Left out: pc_grant_allskills (the all_skill group permission: every skill of every job) and the
    // temporary / plagiarized skill flags (only permanent levels are kept on this server).
    public static void AllSkillUp(Player p, GameData data)
    {
        foreach (var (skid, _) in data.SkillTree.Of(p.Character.Class))
        {
            if (data.Skills.Get(skid) is not { } s) continue;
            if ((s.Inf2.Contains("IsQuest") && data.Battle.Get("quest_skill_learn", 0) == 0) || s.Inf2.Contains("IsWedding")
                || s.Inf2.Contains("IsSpirit") || s.Name == "SG_DEVIL")
                continue; // cannot be learned normally
            p.Skills[skid] = data.SkillTree.MaxLevel(skid, p.Character.Class, data.Skills);
            p.SkillState.Tree.Add(skid); // sd->status.skill[sk_idx].id = sk_id: counted by the tree build below (pc.cpp:9224)
        }
        p.Character.SkillPoint = 0;
        // status_calc_pc(SCO_NONE) builds the tree itself (pc_calc_skilltree, status.cpp:3767-3769) and sends the list
        // when the build changed it (status.cpp:4974-4982; for a Star Gladiator, 推論 SG_DEVIL that pc_allskillup skips); the list below is the second one
        // (live batch 50 wm). A tree never built yet (before the login's LoadEnd) is built here, as Recalc skips it.
        if (!p.SkillState.Calculated) Calc(p, data);
        StatusNotify.Recalc(p, data); // status_calc_pc(SCO_NONE)
        SendList(p, data);
        EnterSequence.Par(p, Sp.SkillPoint, 0);
    }

    /// <summary>
    /// pc_resetskill(sd, 1) (@resetskill / @skreset, resetskill buildin): forget the learned skills and get their
    /// points back. NV_BASIC stays for non-novices and NV_TRICKDEAD goes away without refund for them. Returns the points.
    /// </summary>
    // Ported from rathena src/map/pc.cpp:9428-9538 (commit 1c33058), GPL-3.0
    // Left out: flag 2 / 4 (count only, Bard/Dancer sex change), SG_DEVIL blindness,
    // riding / falcon / dragon / wug / madogear options (those jobs are not ported), the homunculus vaporize and the
    // SKILL_FLAG_PERM_GRANTED / REPLACED flags (only permanent levels are kept).
    public static int ResetSkill(MapInstance? map, Player p, GameData data)
    {
        // pc.cpp:9437-9441: a ranked Taekwon's skills are not reset (because you have all of them anyway)
        if (Social.Fame.IsTaekwonRanker(p, data)) return 0;
        var isNovice = (MapId(data, p.Character.Class) & SecondMask) == MapIdNovice;
        // #ifdef NEW_CARTS: the cart goes when Push Cart is forgotten
        if (Items.CartState.Of(p).On && p.Skills.GetValueOrDefault(Items.Cart.SkillPushCart) > 0 && map?.World is { } world)
            Items.Cart.Set(world, p, 0);
        var points = 0;
        foreach (var (skid, lv) in p.Skills.ToList())
        {
            if (lv == 0 || data.Skills.Get(skid) is not { } s) continue;
            if (s.Inf2.Contains("IsWedding") || s.Inf2.Contains("IsSpirit")) continue;
            if (skid == SkillIds.NV_TRICKDEAD && !isNovice) { p.Skills.Remove(skid); continue; }
            if (skid == SkillIds.NV_BASIC && !isNovice) continue;
            if (s.Inf2.Contains("IsQuest") && data.Battle.Get("quest_skill_learn", 0) == 0)
            {
                if (data.Battle.Get("quest_skill_reset", 0) != 0) p.Skills.Remove(skid);
                continue;
            }
            points += lv;
            p.Skills.Remove(skid);
        }
        if (points == 0) return 0;
        p.Character.SkillPoint += points;
        EnterSequence.Par(p, Sp.SkillPoint, p.Character.SkillPoint);
        Calc(p, data);
        SendList(p, data);
        StatusNotify.Recalc(p, data); // status_calc_pc(SCO_FORCE)
        return points;
    }
}
