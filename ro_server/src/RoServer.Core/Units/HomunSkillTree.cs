// The homunculus skill tree, skill points and skill list. Ported from rathena (commit 1c33058), GPL-3.0:
//  - homunculus.cpp: hom_skill_get_index 115-122, hom_calc_skilltree_sub 319-355, hom_calc_skilltree 361-381,
//    hom_checkskill 388-401, hom_skill_tree_get_max 409-421, hom_skill_get_min_level 429-441, hom_skillup 448-477
//  - clif.cpp: clif_homskillinfoblock 1969-2004
//  - skill.cpp: skill_blockhomun_end 13950-13959, skill_blockhomun_start 13968-13985, skill_blockhomun_clear 13991-13999
//  - status.cpp: the hom_checkskill bonuses of status_calc_homunculus_ 5105-5121 (HAMI_SKIN, HVAN_INSTRUCT, HLIF_BRAIN)
// Left out: clif_homskillup (ZC_HOSKILLINFO_UPDATE 0x0239 is not in protocol/packets.yaml; hom_skillup sends the
// whole list right after it, so the client still sees the new level), SKILL_FLAG_TMP_COMBO / granted skills (every
// homunculus skill is SKILL_FLAG_PERMANENT here), the MH_* bonuses of status_calc_homunculus_ 5123-5150, the regen
// bonuses (status.cpp:5346-5355, no homunculus regeneration yet), saving the cooldowns (hd->homunculus.scd) and
// MAX_SKILLCOOLDOWN.
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public static class HomunSkillTree
{
    public const int HLIF_HEAL = 8001, HLIF_AVOID = 8002, HLIF_BRAIN = 8003, HLIF_CHANGE = 8004, HAMI_CASTLE = 8005,
        HAMI_DEFENCE = 8006, HAMI_SKIN = 8007, HAMI_BLOODLUST = 8008, HFLI_MOON = 8009, HFLI_FLEET = 8010, HFLI_SPEED = 8011,
        HFLI_SBR44 = 8012, HVAN_CAPRICE = 8013, HVAN_CHAOTIC = 8014, HVAN_INSTRUCT = 8015, HVAN_EXPLOSION = 8016;

    /// <summary>SKILL_CHK_HOMUN.</summary>
    public static bool IsHomunSkill(int skillId) => HomunculusDb.IsHomunSkill(skillId);

    /// <summary>hom_skill_get_index: -1 outside the homunculus skill range.</summary>
    public static int GetIndex(int skillId) => IsHomunSkill(skillId) ? skillId - HomunculusDb.SkillBase : -1;

    /// <summary>hom_checkskill: the learned level, 0 when unknown or not learned.</summary>
    public static int Check(Homunculus? hd, int skillId) =>
        hd is not null && GetIndex(skillId) >= 0 && hd.Skills.TryGetValue(skillId, out var lv) ? lv : 0;

    /// <summary>hom_calc_skilltree_sub: unlock the skills of one tree (level, intimacy, evolution, needed skills).</summary>
    // Ported from rathena src/map/homunculus.cpp:319-355 (commit 1c33058), GPL-3.0
    private static void CalcSub(Homunculus hd, HomunculusData tree, BattleConfig? bc)
    {
        var evolved = hd.Class == hd.Db.EvoClass;
        var skillFree = bc?.Get("skillfree", 0) ?? 0;
        foreach (var e in tree.SkillTree)
        {
            if (e.Id == 0 || GetIndex(e.Id) == -1) continue;
            if (hd.Skills.ContainsKey(e.Id)) continue; // skill already known
            if (skillFree == 0)
            {
                if (e.Intimacy > 0 && hd.Intimacy < e.Intimacy) continue;
                if (e.Evolution && !evolved) continue;
                if (e.NeedLevel > hd.HomLevel) continue;
                if (e.Need.Any(n => n.Key > 0 && Check(hd, n.Key) < n.Value)) continue;
            }
            hd.Skills[e.Id] = 0;
        }
    }

    /// <summary>hom_calc_skilltree: the previous form's tree first, then the current one; then the list to the master.</summary>
    // Ported from rathena src/map/homunculus.cpp:361-381 (commit 1c33058), GPL-3.0
    public static void Calc(Homunculus hd)
    {
        if (hd.Data is not { } data) return;
        if (data.Homunculi.Search(hd.Class) is not { } current) return;
        if (hd.PrevClass != 0 && data.Homunculi.Search(hd.PrevClass) is { } prev) CalcSub(hd, prev, data.Battle);
        CalcSub(hd, current, data.Battle);
        SendList(hd);
    }

    /// <summary>hom_skill_tree_get_max: MaxLevel in the tree of this class, 0 when it is not there.</summary>
    public static int TreeMax(GameData data, int skillId, int cls) =>
        data.Homunculi.Search(cls)?.SkillTree.FirstOrDefault(e => e.Id == skillId)?.Max ?? 0;

    /// <summary>hom_skill_get_min_level: RequiredLevel in the tree of this class.</summary>
    public static int MinLevel(GameData data, int cls, int skillId) =>
        data.Homunculi.Search(cls)?.SkillTree.FirstOrDefault(e => e.Id == skillId)?.NeedLevel ?? 0;

    /// <summary>hom_skillup (CZ_UPGRADE_SKILLLEVEL with a homunculus skill id). True when the level went up.</summary>
    // Ported from rathena src/map/homunculus.cpp:448-477 (commit 1c33058), GPL-3.0
    public static bool SkillUp(Homunculus? hd, int skillId)
    {
        if (hd is null || hd.Data is not { } data) return false;
        if (hd.Vaporize != HomState.Active) return false;
        if (GetIndex(skillId) < 0) return false;
        if (hd.SkillPoints <= 0 || !hd.Skills.TryGetValue(skillId, out var lv)) return false;
        if (hd.HomLevel < MinLevel(data, hd.Class, skillId) || lv >= TreeMax(data, skillId, hd.Class)) return false;
        hd.Skills[skillId] = lv + 1;
        hd.SkillPoints--;
        HomunculusPort.Calc(hd, data.Battle, first: false);
        // clif_homskillup: ZC_HOSKILLINFO_UPDATE is not generated; the list below carries the new level
        HomunculusPort.SendInfo(hd.Owner, hd, 0, data.Battle);
        SendList(hd);
        return true;
    }

    /// <summary>clif_homskillinfoblock: ZC_HOSKILLINFO_LIST with every skill the homunculus knows (level 0 included).</summary>
    // Ported from rathena src/map/clif.cpp:1969-2004 (commit 1c33058), GPL-3.0
    public static void SendList(Homunculus hd)
    {
        var list = new ZcHoskillinfoList();
        if (hd.Data is { } data)
            foreach (var (id, lv) in hd.Skills.OrderBy(k => k.Key))
            {
                if (GetIndex(id) == -1 || data.Skills.Get(id) is not { } s) continue;
                var raw = System.Text.Encoding.ASCII.GetBytes(s.Name);
                list.Skills.Add(new Hoskillinfo
                {
                    Id = (ushort)id,
                    Inf = (ushort)(hd.ComboSkills.Contains(id) ? 0x04 : s.Inf), // SKILL_FLAG_TMP_COMBO shows INF_SELF_SKILL
                    Unknown = 0,
                    Level = (ushort)lv,
                    Sp = (ushort)(lv > 0 ? s.Require.Sp[Math.Min(lv, SkillData.MaxSkillLevel) - 1] : 0),
                    Range = (ushort)SkillTree.Range2(hd, s, lv, data),
                    Name = raw.Length > 23 ? raw[..23] : raw,
                    Upgradable = (byte)(hd.HomLevel < MinLevel(data, hd.Class, id) || lv >= TreeMax(data, id, hd.Class) ? 0 : 1),
                });
            }
        hd.Owner.Send(list);
    }

    /// <summary>The hom_checkskill part of status_calc_homunculus_ that runs before status_calc_misc.</summary>
    // Ported from rathena src/map/status.cpp:5105-5121 (commit 1c33058), GPL-3.0
    internal static void ApplyStatusBonuses(Homunculus hd, Data.StatusData s)
    {
        int lv;
        if ((lv = Check(hd, HAMI_SKIN)) > 0) s.Def += lv * 4;
        if ((lv = Check(hd, HVAN_INSTRUCT)) > 0)
        {
            ReadOnlySpan<int> bonusInt = [1, 2, 2, 4, 5];
            ReadOnlySpan<int> bonusStr = [1, 1, 3, 4, 4];
            s.Int += bonusInt[Math.Min(lv, 5) - 1];
            s.Str += bonusStr[Math.Min(lv, 5) - 1];
        }
        if ((lv = Check(hd, HAMI_SKIN)) > 0) s.MaxHp += lv * 2 * s.MaxHp / 100;
        if ((lv = Check(hd, HLIF_BRAIN)) > 0) s.MaxSp += lv * s.MaxSp / 100;
    }

    // ---- cooldowns (hd->scd) ----

    /// <summary>skill_isNotOk_hom's first check: the skill is still blocked.</summary>
    public static bool Blocked(Homunculus hd, int skillId, long tick)
    {
        if (!hd.SkillCooldowns.TryGetValue(skillId, out var until)) return false;
        if (until > tick) return true;
        hd.SkillCooldowns.Remove(skillId); // skill_blockhomun_end
        return false;
    }

    /// <summary>skill_blockhomun_start (+ clif_skill_cooldown to the master with display_status_timers).</summary>
    // Ported from rathena src/map/skill.cpp:13968-13985 (commit 1c33058), GPL-3.0
    public static bool BlockStart(Homunculus hd, int skillId, int ms, long tick)
    {
        if (hd.Data is not { } data || data.Skills.Get(skillId) is null || ms < 1) return false;
        hd.SkillCooldowns[skillId] = tick + ms;
        if (data.Battle.Get("display_status_timers", 1) != 0)
            hd.Owner.Send(new ZcSkillPostdelay { SkillId = (ushort)skillId, DelayTm = (uint)ms });
        return true;
    }

    /// <summary>skill_blockhomun_clear.</summary>
    // Ported from rathena src/map/skill.cpp:13991-13999 (commit 1c33058), GPL-3.0
    public static void BlockClear(Homunculus hd)
    {
        if (hd.Data is { } data && data.Battle.Get("display_status_timers", 1) != 0)
            foreach (var id in hd.SkillCooldowns.Keys)
                hd.Owner.Send(new ZcSkillPostdelay { SkillId = (ushort)id, DelayTm = 0 });
        hd.SkillCooldowns.Clear();
    }
}
