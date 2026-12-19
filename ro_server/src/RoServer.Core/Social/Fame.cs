// Fame points and what a place on a fame list does. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/pc.cpp:1079-1097 pc_addfame, 1106-1131 pc_famerank (Social/FameLists.cs), pc.hpp:1732
//    pc_is_taekwon_ranker, 10248 / 10577-10578 (SP_FAME in pc_readparam / pc_setparam), 10917 and 11076-11089
//    (pc_jobchange rebuilds the lists)
//  - src/map/clif.cpp:20095-20155 clif_ranklist (PACKETVER_MAIN_NUM >= 20190731: ZC_ACK_RANKING2, character ids and
//    points; the client asks the names with CZ_REQNAME_BYGID2), 20253-20286 clif_parse_ranklist (CZ_REQ_RANKING),
//    20288-20302 clif_update_rankingpoint (ZC_UPDATE_RANKING_POINT)
//  - conf/battle/player.conf:254-271 (taekwon_ranker_min_lv, fame_* points, blacksmith_fame_refine_threshold)
// Where the points come from: forging (Skills/ProduceMix.cs, skill.cpp:13291-13292), condensed potions in a row
// (ProduceMix.cs, skill.cpp:13294-13332), refining one's own forged weapon to +10 (Skills/WhitesmithSkills.cs
// skill.cpp:10672-10688, Items/Refine.cs script.cpp:9772-9788), Taekwon missions (Skills/TaekwonSkills.cs,
// mob.cpp:3566). Points only go down through addfame / @addfame with a negative value (capped at 0).
// What a place does: the forged weapon's +10 ATK (Status/StatusCalcPort.cs, status.cpp:4007-4008), ranked
// potions heal 50% more (Items/ItemUsePort.cs, pc.cpp:6541-6542, 10700-10705, 10727-10729), the Taekwon ranker's
// whole tree (Skills/SkillTree.cs, pc.cpp:2753-2780), triple max HP / SP (StatusCalcPort.cs, status.cpp:3529, 3580),
// skill reset immunity (pc.cpp:9440-9441) and the kick chain (Skills/TaekwonSkills.cs, skill.cpp:2416-2423, 8520).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Social;

public static class Fame
{
    /// <summary>The fame lists the player's world keeps (null without a world, as in some tests).</summary>
    public static FameLists? ListsOf(Player p) => (p.Map ?? p.PendingMap)?.World?.Fame;

    /// <summary>The list a class tree ranks in: (class_ &amp; MAPID_SECONDMASK) is Blacksmith, Alchemist or Taekwon.</summary>
    public static FameRank? RankTypeOf(GameData data, int jobId) => RankTypeOf(data.Jobs, jobId);

    public static FameRank? RankTypeOf(JobDb jobs, int jobId)
    {
        if (jobs.Get(jobId) is not { } j) return null;
        if (jobs.IsJob(j.MapId, JobDb.SecondMask, "BLACKSMITH")) return FameRank.Blacksmith;
        if (jobs.IsJob(j.MapId, JobDb.SecondMask, "ALCHEMIST")) return FameRank.Alchemist;
        if (jobs.IsJob(j.MapId, JobDb.SecondMask, "TAEKWON")) return FameRank.Taekwon;
        return null;
    }

    /// <summary>pc_famerank(char_id, job) on the lists of this player's world.</summary>
    public static int RankOf(Player p, int charId, FameRank type) => ListsOf(p)?.Rank(charId, type) ?? 0;

    /// <summary>pc_famerank of the crafter of an item (MakeDWord(card[2], card[3])).</summary>
    public static int CrafterRank(Player p, int[] cards, FameRank type) =>
        cards.Length > 3 ? RankOf(p, (cards[2] & 0xFFFF) | (cards[3] << 16), type) : 0;

    /// <summary>pc_is_taekwon_ranker (pc.hpp:1732): a Taekwon of base level taekwon_ranker_min_lv or more on the Taekwon list.</summary>
    public static bool IsTaekwonRanker(Player p, GameData data) => IsTaekwonRanker(p, data.Jobs, data.Battle);

    public static bool IsTaekwonRanker(Player p, JobDb jobs, BattleConfig conf) =>
        RankTypeOf(jobs, p.Character.Class) == FameRank.Taekwon
        && p.Character.BaseLevel >= conf.Get("taekwon_ranker_min_lv", 90)
        && RankOf(p, p.CharId, FameRank.Taekwon) > 0;

    // Ported from rathena src/map/pc.cpp:1079-1097 (commit 1c33058), GPL-3.0
    /// <summary>pc_addfame: add (or take) points, tell the client, update the list. False for other classes.</summary>
    public static bool AddFame(Player sd, GameData data, int count)
    {
        if (RankTypeOf(data, sd.Character.Class) is not { } type) return false; // ShowWarning in rathena
        var c = sd.Character;
        c.Fame = (int)Math.Clamp((long)c.Fame + count, 0, FameLists.MaxFame);
        UpdateRankingPoint(sd, type, count);
        if (ListsOf(sd) is { } lists)
        {
            lists.Note(c.CharId, c.Fame, c.Class, c.Name);
            lists.Update(c.CharId, c.Fame, type, c.Name); // chrif_updatefamelist
        }
        return true;
    }

    // Ported from rathena src/map/skill.cpp:10672-10688 and src/map/script.cpp:9772-9788 (commit 1c33058), GPL-3.0
    /// <summary>
    /// The fame of refining one's own forged weapon to the threshold: +fame_refine_lv1 / lv2 / lv3 by weapon level.
    /// The caller checks the refine value (skill: 10, script: blacksmith_fame_refine_threshold).
    /// </summary>
    public static void RefinedOwnForge(Player sd, GameData data, int[] cards, int weaponLevel)
    {
        if (cards.Length < 4 || cards[0] != Card0Forge || ((cards[2] & 0xFFFF) | (cards[3] << 16)) != sd.CharId) return;
        switch (weaponLevel)
        {
            case 1: AddFame(sd, data, data.Battle.Get("fame_refine_lv1", 1)); break; // +10 a lv1 weapon you forged = +1 fame point
            case 2: AddFame(sd, data, data.Battle.Get("fame_refine_lv2", 25)); break;
            case 3: AddFame(sd, data, data.Battle.Get("fame_refine_lv3", 1000)); break;
        }
    }

    // Ported from rathena src/map/clif.cpp:20288-20302 (commit 1c33058), GPL-3.0
    /// <summary>clif_update_rankingpoint: ZC_UPDATE_RANKING_POINT to the player.</summary>
    public static void UpdateRankingPoint(Player sd, FameRank type, int points) =>
        sd.Send(new ZcUpdateRankingPoint { Type = (ushort)type, Points = unchecked((uint)points), PointsTotal = (uint)sd.Character.Fame });

    // Ported from rathena src/map/clif.cpp:20095-20155 (commit 1c33058), GPL-3.0
    /// <summary>clif_ranklist with ZC_ACK_RANKING2: the ten character ids and points, and the player's own points.</summary>
    public static ZcAckRanking2 RankList(Player sd, GameData data, FameLists? lists, FameRank type)
    {
        var p = new ZcAckRanking2 { Type = (ushort)type };
        var list = lists?.Snapshot(type) ?? [];
        for (var i = 0; i < p.Cids.Length; i++)
        {
            var e = i < list.Length ? list[i] : FameEntry.Empty;
            p.Cids[i] = new ZcAckRanking2Sub { Value = (uint)e.CharId };
            p.Points[i] = new ZcAckRanking2Sub { Value = (uint)e.Fame };
        }
        p.Mypoints = RankTypeOf(data, sd.Character.Class) is not null ? (uint)sd.Character.Fame : 0;
        return p;
    }

    // Ported from rathena src/map/clif.cpp:20253-20286 (commit 1c33058), GPL-3.0
    /// <summary>clif_parse_ranklist (CZ_REQ_RANKING): types 0-3 answer, others are ignored.</summary>
    public static void RequestRanking(Player sd, GameData data, FameLists? lists, int type)
    {
        if (type is < 0 or > 3) return;
        sd.Send(RankList(sd, data, lists, (FameRank)type));
    }

    // Ported from rathena src/map/pc.cpp:10917 and 11076-11089 (commit 1c33058), GPL-3.0
    /// <summary>
    /// pc_jobchange's part: a former ranker, or a character with points who is now a Blacksmith / Alchemist / Taekwon,
    /// has the lists rebuilt (chrif_buildfamelist). <paramref name="oldJob"/> is the class before the change.
    /// </summary>
    public static void JobChanged(Player sd, GameData data, int oldJob)
    {
        if (ListsOf(sd) is not { } lists) return;
        var c = sd.Character;
        var wasRanked = RankTypeOf(data, oldJob) is { } oldType && lists.Rank(c.CharId, oldType) > 0;
        if (!wasRanked && (c.Fame <= 0 || RankTypeOf(data, c.Class) is null)) return;
        lists.Note(c.CharId, c.Fame, c.Class, c.Name);
        lists.Rebuild();
    }
}
