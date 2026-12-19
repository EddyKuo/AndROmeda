// Merchant skills. Ported from rathena src/map/skills/merchant/mammonite.cpp, itemappraisal.cpp and skill_vending.cpp
// (commit 1c33058), GPL-3.0. MC_INCCARRY is passive (StatusCalcPort), MC_DISCOUNT / MC_OVERCHARGE are read
// by the NPC shop code, MC_PUSHCART belongs to the cart (Items/Cart.cs).
// MC_IDENTIFY: clif_item_identify_list (clif.cpp:7146-7171), clif_parse_ItemIdentify (13428-13449), skill_identify,
// clif_item_identified (7180-7190); its SP is paid only when the list opens (skill.cpp:9604 / 9679).
// NPCE_IDENTIFY: Game API event PlayerIdentifiedItem, run by the script runtime as OnPCIdentifyEvent with @identify_idx.
// Left out: pc_can_give_items before the vending window opens.
using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

public static class MerchantSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new Mammonite());
        add(new VendingSkill());
        add(new ItemAppraisal());
    }

    /// <summary>MC_IDENTIFY: the list of unidentified items; nothing is paid when there is none.</summary>
    public sealed class ItemAppraisal() : SkillImpl(SkillIds.MC_IDENTIFY)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd) IdentifyList(sd);
        }

        // "failed, dont consume anything" (flag |= SKILL_NOCONSUME_REQ when the menu did not open)
        public override bool SkipConsume(Unit src) => src is Player sd && sd.SkillState.MenuSkillId != SkillId;
    }

    /// <summary>clif_item_identify_list: ZC_ITEMIDENTIFY_LIST of the unidentified items; opens the menu when there is one.</summary>
    public static void IdentifyList(Player sd)
    {
        var pkt = new ZcItemidentifyList();
        foreach (var it in sd.Inventory.Where(i => i.NameId > 0 && !i.Identify).OrderBy(i => i.Index))
            pkt.Items.Add(new ZcItemidentifyListSub { Index = (ushort)(it.Index + 2) }); // client_index
        if (pkt.Items.Count == 0) return;
        sd.Send(pkt);
        sd.SkillState.MenuSkillId = SkillIds.MC_IDENTIFY;
        sd.SkillState.MenuSkillVal = pkt.Items.Count;
    }

    /// <summary>CZ_REQ_ITEMIDENTIFY (clif_parse_ItemIdentify + skill_identify). clientIndex = inventory index + 2.</summary>
    public static void Identify(Player sd, GameData data, int clientIndex)
    {
        var st = sd.SkillState;
        if (st.MenuSkillId != SkillIds.MC_IDENTIFY) return;
        var idx = clientIndex - 2; // server_index
        var it = sd.Inventory.FirstOrDefault(i => i.Index == idx);
        st.MenuSkillId = st.MenuSkillVal = 0; // clif_menuskill_clear
        // invalid index, unknown item or already identified: cancel pressed
        if (it is null || it.NameId == 0 || data.Items.Get(it.NameId) is null || it.Identify) return;
        it.Identify = true;
        sd.Send(new ZcAckItemidentify { Index = (ushort)clientIndex, Result = 0 });
        sd.Map?.RaiseEvent(new GameApi.PlayerIdentifiedItem(sd.CharId, idx)); // skill.cpp:10582-10585: @identify_idx, NPCE_IDENTIFY
    }

    public sealed class Mammonite() : WeaponSkillImpl(SkillIds.MC_MAMMONITE)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag) =>
            ratio += 50 * lv;
    }

    /// <summary>MC_VENDING: open the shop window through the vending feature's entry.</summary>
    public sealed class VendingSkill() : SkillImpl(SkillIds.MC_VENDING)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd) Vending.Prepare(sd, lv);
        }
    }
}
