// Marriage and adoption. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/pc.cpp:1672-1769 pc_try_adopt, pc_adoption; pc.cpp:12811-12866 pc_marriage, pc_divorce
//  - src/map/pc.hpp e_adopt_responses / e_adopt_reply, pc_ismarried, WEDDING_RING_M / WEDDING_RING_F (2634 / 2635)
//  - src/map/clif.cpp:9440-9498 clif_wedding_effect, clif_divorced; clif.cpp:17504-17650 clif_Adopt_reply,
//    clif_Adopt_request, clif_parse_Adopt_request, clif_parse_Adopt_reply
//  - src/char/char.cpp char_divorce_char_sql (the offline partner: RoServer.Host clears both rows)
// Each step that changes a player runs on that player's map queue (the Game API puts it there).
// Differences: WE_BABY, WE_CALLPARENT, WE_CHEERUP and WE_CALLBABY are added to the skill list and shown, but a
// later skill tree recalculation may hide them (permanent skills outside the job tree are not kept apart yet).
using RoServer.Core.Achievements;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Social;

/// <summary>e_adopt_responses (pc.hpp).</summary>
public enum AdoptResponse { Allowed = 0, AlreadyAdopted, MarriedAndParty, EquipRings, NotNovice, CharacterNotFound, MoreChildren, Level70, Married }

/// <summary>e_adopt_reply (pc.hpp): ZC_BABYMSG values.</summary>
public enum AdoptReply { MoreChildren = 0, Level70 = 1, Married = 2 }

public sealed class FamilyState
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, FamilyState> States = new();
    public static FamilyState Of(Player p) => States.GetValue(p, _ => new FamilyState());
    /// <summary>sd->adopt_invite: account id of the parent who asked, 0 for none.</summary>
    public int AdoptInvite { get; set; }
}

public static class Family
{
    public const int WeddingRingM = 2634, WeddingRingF = 2635;
    public const int WeBaby = 408, WeCallParent = 409, WeCallBaby = 410, WeCheerUp = 5065;

    public static int PartnerOf(Player p) => p.Character.PartnerId ?? 0;

    /// <summary>pc_ismarried.</summary>
    public static bool IsMarried(Player p) => PartnerOf(p) > 0;

    public static bool IsBaby(Player p, GameData data) => ((data.Jobs.Get(p.Character.Class)?.MapId ?? 0) & JoblBaby) != 0;

    /// <summary>pc_marriage, the part for one side: false when the player is married or a baby.</summary>
    public static bool CanMarry(Player p, GameData data) => !IsMarried(p) && !IsBaby(p, data);

    /// <summary>pc_marriage for one side (run on its map): sets the partner and updates AG_MARRY.</summary>
    public static void Marry(Player p, int partnerCharId, AchievementSystem? achievements)
    {
        p.Character.PartnerId = partnerCharId;
        achievements?.UpdateObjective(p, AchievementGroup.Marry, 1);
    }

    /// <summary>pc_divorce for one online side: clears the partner, deletes a wedding ring, sends ZC_DIVORCE with the other's name.</summary>
    public static void Divorce(Player p, GameData data, string partnerName)
    {
        p.Character.PartnerId = 0;
        foreach (var it in p.Inventory.Where(i => i.NameId is WeddingRingM or WeddingRingF).ToList())
            InventoryOps.Delete(p, data, it.Index, 1);
        p.Send(new ZcDivorce { Name = System.Text.Encoding.Latin1.GetBytes(partnerName) });
    }

    /// <summary>clif_wedding_effect: ZC_CONGRATULATION around the unit.</summary>
    public static void WeddingEffect(MapInstance map, Unit unit) => map.SendArea(unit.X, unit.Y, new ZcCongratulation { Gid = unit.Id });

    private static bool HasRingEquipped(Player p) => p.Inventory.Any(i => i.Equip != 0 && i.NameId is WeddingRingM or WeddingRingF);

    private static bool IsNoviceOrFirst(int cls) => cls is >= 0 and <= 6 || cls == 23 || cls == 4190; // JOB_NOVICE..JOB_THIEF, JOB_SUPER_NOVICE(_E)

    /// <summary>pc_try_adopt. p2 is p1's partner. Sends ZC_BABYMSG to p1 for the three replies rathena sends.</summary>
    public static AdoptResponse TryAdopt(Player? p1, Player? p2, Player? baby)
    {
        if (p1 is null || p2 is null || baby is null) return AdoptResponse.CharacterNotFound;
        var b = baby.Character;
        if (b.Father is > 0 || b.Mother is > 0 || FamilyState.Of(baby).AdoptInvite != 0) return AdoptResponse.AlreadyAdopted;
        var c1 = p1.Character;
        var c2 = p2.Character;
        if (c1.PartnerId is not > 0 || c1.PartyId is not > 0 || c1.PartyId != b.PartyId) return AdoptResponse.MarriedAndParty;
        if (c1.PartnerId != c2.CharId || c2.PartnerId != c1.CharId) return AdoptResponse.MarriedAndParty;
        if (c2.PartyId != c1.PartyId) return AdoptResponse.MarriedAndParty;
        if (!HasRingEquipped(p1) || !HasRingEquipped(p2)) return AdoptResponse.EquipRings;
        if (c1.Child is > 0 || c2.Child is > 0)
        {
            Reply(p1, AdoptReply.MoreChildren);
            return AdoptResponse.MoreChildren;
        }
        if (c1.BaseLevel < 70 || c2.BaseLevel < 70)
        {
            Reply(p1, AdoptReply.Level70);
            return AdoptResponse.Level70;
        }
        if (b.PartnerId is > 0)
        {
            Reply(p1, AdoptReply.Married);
            return AdoptResponse.Married;
        }
        if (!IsNoviceOrFirst(b.Class)) return AdoptResponse.NotNovice;
        return AdoptResponse.Allowed;
    }

    /// <summary>clif_Adopt_reply (ZC_BABYMSG).</summary>
    public static void Reply(Player p, AdoptReply reply) => p.Client.Send(new ZcBabymsg { Msg = (uint)reply });

    /// <summary>clif_Adopt_request: asks the baby (ZC_REQ_BABY) and remembers who asked.</summary>
    public static void Request(Player baby, Player parent, int partnerAccountId)
    {
        FamilyState.Of(baby).AdoptInvite = parent.AccountId;
        baby.Client.Send(new ZcReqBaby
        {
            Aid = (uint)parent.AccountId, PartnerAid = (uint)partnerAccountId,
            Name = System.Text.Encoding.Latin1.GetBytes(parent.Character.Name),
        });
    }

    /// <summary>pc_adoption, the baby's side (run on its map): baby job keeping the job level and exp, then the baby skills.</summary>
    public static bool BecomeBaby(Player baby, GameData data, int fatherCharId, int motherCharId, AchievementSystem? achievements)
    {
        var c = baby.Character;
        var jobLevel = c.JobLevel;
        var jobExp = c.JobExp;
        if (!SkillTree.JobChange(baby.Map, baby, data, c.Class, 2)) return false;
        c.Father = fatherCharId;
        c.Mother = motherCharId;
        // restore progress
        c.JobLevel = jobLevel;
        EnterSequence.Par(baby, Sp.JobLevel, c.JobLevel);
        c.JobExp = jobExp;
        EnterSequence.LongPar(baby, Sp.JobExp, c.JobExp);
        foreach (var skill in new[] { WeBaby, WeCallParent, WeCheerUp }) AddPermanentSkill(baby, data, skill);
        achievements?.UpdateObjective(baby, AchievementGroup.Baby, 1);
        return true;
    }

    /// <summary>pc_adoption, a parent's side (run on its map).</summary>
    public static void BecomeParent(Player parent, GameData data, int babyCharId, AchievementSystem? achievements)
    {
        parent.Character.Child = babyCharId;
        AddPermanentSkill(parent, data, WeCallBaby);
        achievements?.UpdateObjective(parent, AchievementGroup.Baby, 2);
    }

    /// <summary>pc_skill(sd, id, 1, ADDSKILL_PERMANENT): the skill and clif_addskill (ZC_ADD_SKILL only, pc.cpp:5453-5464).</summary>
    private static void AddPermanentSkill(Player p, GameData data, int skillId)
    {
        p.Skills[skillId] = 1;
        p.SkillState.Tree.Add(skillId);
        SkillTree.AddSkill(p, data, skillId, withUpdate: false);
    }
}

/// <summary>Database changes for players that are not online (RoServer.Host implements it).</summary>
public interface IFamilyStore
{
    /// <summary>char_divorce_char_sql: clears partner_id of both characters and deletes their wedding rings.</summary>
    Task DivorceAsync(int charId, int partnerId);
}
