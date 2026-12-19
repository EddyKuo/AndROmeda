// Whitesmith skills. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skills/merchant/carttermination.cpp (WS_CARTTERMINATION), upgradeweapon.cpp (WS_WEAPONREFINE) and
//   skill_factory_merchant.cpp:364-373 (WS_CARTBOOST, WS_MELTDOWN, WS_OVERTHRUSTMAX as StatusSkillImpl);
//   src/map/skill.cpp: the equipment breaking of skill_additional_effect 1413-1456 (SC_MELTDOWN rates, bBreakWeaponRate /
//   bBreakArmorRate, not with Cart Termination or Tomahawk), skill_break_equip's SC_MELTDOWN bypass of break_mob_equip
//   1947-1951, the Unfair Trick zeny cut of skill_get_requirement 9958-9968 (RENEWAL 20%, Mammonite and Cart Termination),
//   skill_weaponrefine 10593-10699;
//   src/map/clif.cpp: clif_item_refine_list 7255-7300 (ZC_NOTIFY_WEAPONITEMLIST), clif_parse_WeaponRefine 13290-13307,
//   clif_upgrademessage (ZC_ACK_WEAPONREFINE);
//   src/map/status.cpp: SC_MELTDOWN start values 11626-11629, SC_CARTBOOST speed 8153-8154; src/map/battle.cpp:8971
//   (max_cart_weight is kept times 10).
// Coverage (Whitesmith, job 4011 / 4033 baby):
//   WS_MELTDOWN        done (SC_MELTDOWN: weapon break 1% a level, armor break 0.7% a level, also on monsters)
//   WS_CARTBOOST       done (SC_CARTBOOST: speed haste 20)
//   WS_WEAPONREFINE    done (the refine list and the refine with Phracon / Emveretarcon / Oridecon)
//   WS_CARTTERMINATION done (ratio by cart weight, stun 5% a level, 20% less zeny with BS_UNFAIRLYTRICK)
//   WS_OVERTHRUSTMAX   done (SC_MAXOVERTHRUST was already ported in StatusChange.cs / WeaponAttack.cs)
//   WS_CREATECOIN, WS_CREATENUGGET, WS_SYSTEMCREATE: no skill implementation in rathena 1c33058 (skill_db only)
// Fame points for one's own forged weapon refined to +10: Social/Fame.cs.
// SC_WEAPONBREAKER (NPC_WEAPONBRAKER, status.cpp:12960-12961) adds its val2 through NpcStatusSkills.WeaponBreakRate.
// rathena gives a summon none of its master's break rates: skill_additional_effect reads them from
// sd = BL_CAST(BL_PC, src) only (skill.cpp:1216, 1436, 1449), so there is nothing to inherit.
// Accepted difference: the item log (log_pick_pc / log_produce, skill.cpp:10655-10657, 13285-13287) is not written;
// ro_server has no item log tables.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

/// <summary>The Whitesmith sc_type values (status.hpp).</summary>
public static class WhitesmithSc
{
    public const int Meltdown = 122, CartBoost = 123;
}

public static class WhitesmithSkills
{
    public const int WS_MELTDOWN = 384, WS_CARTBOOST = 387, WS_WEAPONREFINE = 477, WS_CARTTERMINATION = 485, WS_OVERTHRUSTMAX = 486;
    private const int ITM_TOMAHAWK = 337;
    private const int EtHuk = 23; // ET_HUK (clif.hpp:287)
    private const uint EffectRefineFailure = 2, EffectRefineSuccess = 3; // NOTIFYEFFECT_REFINE_*
    // ITEMID_PHRACON, ITEMID_EMVERETARCON, ITEMID_ORIDECON, ITEMID_ORIDECON, RENEWAL weapon level 5: none
    private static readonly int[] RefineMaterial = [1010, 1011, 984, 984, 0];

    public static void Register(Action<SkillImpl> add)
    {
        add(new StatusSkillImpl(WS_MELTDOWN));
        add(new StatusSkillImpl(WS_CARTBOOST));
        add(new UpgradeWeapon());
        add(new CartTermination());
        add(new StatusSkillImpl(WS_OVERTHRUSTMAX));
    }

    /// <summary>status_change_start SC_MELTDOWN (status.cpp:11626-11629).</summary>
    public static void StartValues(int type, int val1, ref int val2, ref int val3)
    {
        if (type != WhitesmithSc.Meltdown) return;
        val2 = 100 * val1; // Chance to break weapon
        val3 = 70 * val1; // Change to break armor
    }

    /// <summary>status_calc_speed: SC_CARTBOOST is a haste of 20 (status.cpp:8153-8154).</summary>
    public static int Haste(StatusChanges sc) => sc.Has(WhitesmithSc.CartBoost) ? 20 : 0;

    /// <summary>skill_break_equip: SC_MELTDOWN breaks monster equipment even without break_mob_equip.</summary>
    public static bool BreaksMobEquip(Unit src) => src.Sc.Has(WhitesmithSc.Meltdown);

    /// <summary>skill_get_requirement: Unfair Trick takes 20% off the zeny of Mammonite and Cart Termination (RENEWAL).</summary>
    public static int UnfairTrickZeny(Player p, int skillId, int zeny) =>
        skillId is SkillIds.MC_MAMMONITE or WS_CARTTERMINATION && SkillTree.Check(p, SkillIds.BS_UNFAIRLYTRICK) > 0 ? zeny - zeny * 20 / 100 : zeny;

    /// <summary>skill_additional_effect's equipment breaking for weapon hits (skill.cpp:1413-1456).</summary>
    public static void BreakOnHit(MapInstance map, Unit src, Unit bl, int skillId, int attackType)
    {
        if ((attackType & BfWeapon) == 0) return;
        var bc = map.Data!.Battle;
        var sd = src as Player;
        if (sd is not null && bc.Get("equip_self_break_rate", 100) != 0)
        {
            // Self weapon breaking (RENEWAL: no Over Thrust bonus)
            var rate = bc.Get("equip_natural_break_rate", 0);
            if (rate != 0) EquipBreak.Break(map, src, src, EquipBreak.EqpWeapon, rate, SkillFlag.BctSelf);
        }
        // Cart Termination/Tomahawk won't trigger breaking data. Why? No idea, go ask Gravity.
        if (bc.Get("equip_skill_break_rate", 100) == 0 || skillId is WS_CARTTERMINATION or ITM_TOMAHAWK) return;
        var sc = src.Sc;
        // Target weapon breaking
        var weaponRate = (sd?.Status.Bonus.BreakWeaponRate ?? 0) + (sc.Get(WhitesmithSc.Meltdown)?.Val2 ?? 0) + NpcStatusSkills.WeaponBreakRate(sc); // + SC_WEAPONBREAKER (skill.cpp:1440-1441)
        if (weaponRate != 0) EquipBreak.Break(map, src, bl, EquipBreak.EqpWeapon, weaponRate, SkillFlag.BctEnemy);
        // Target armor breaking
        var armorRate = (sd?.Status.Bonus.BreakArmorRate ?? 0) + (sc.Get(WhitesmithSc.Meltdown)?.Val3 ?? 0);
        if (armorRate != 0) EquipBreak.Break(map, src, bl, EquipBreak.EqpArmor, armorRate, SkillFlag.BctEnemy);
    }

    /// <summary>WS_CARTTERMINATION: the cart's weight makes the ratio; may stun.</summary>
    public sealed class CartTermination() : WeaponSkillImpl(WS_CARTTERMINATION)
    {
        public override void CalculateSkillRatio(BattleUnit src, BattleUnit target, int lv, ref int ratio, int mflag)
        {
            var i = 10 * (16 - lv);
            if (i < 1) i = 1;
            //Preserve damage ratio when max cart weight is changed.
            if (src.Unit is Player sd)
            {
                var weight = CartState.Of(sd).Weight;
                if (weight != 0)
                {
                    var max = (sd.Map?.Data?.Battle.Get("max_cart_weight", 8000) ?? 8000) * 10; // battle_adjust_conf (battle.cpp:8971)
                    ratio += (int)((long)(weight / i) * 80000 / max) - 100;
                }
            }
            else ratio += 80000 / i - 100;
        }

        public override void ApplyAdditionalEffects(MapInstance map, Unit src, Unit target, int lv, long tick, int attackType, DamageLevel dmgLv) =>
            StatusChange.ScStart1(map, src, target, Sc.Stun, 5 * lv, lv, UnitSkill.Time2(map, SkillId, lv));
    }

    /// <summary>WS_WEAPONREFINE (SkillUpgradeWeapon): opens the list of weapons the Whitesmith can refine.</summary>
    public sealed class UpgradeWeapon() : SkillImpl(WS_WEAPONREFINE)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is Player sd) RefineList(sd, map.Data!);
        }
    }

    /// <summary>clif_item_refine_list: the identified, unworn weapons below the skill level whose material the player has.</summary>
    public static void RefineList(Player sd, GameData data)
    {
        var lv = SkillTree.Check(sd, WS_WEAPONREFINE);
        bool Has(int nameId) => nameId != 0 && sd.Inventory.Any(i => i.NameId == nameId && i.Amount > 0);
        var items = new List<ZcNotifyWeaponitemlistSub>();
        foreach (var it in sd.Inventory.OrderBy(i => i.Index))
        {
            if (it.NameId <= 0 || it.Refine >= lv || !it.Identify || (it.Equip & (uint)EquipPos.Arms) != 0) continue;
            if (data.Items.Get(it.NameId) is not { Type: ItemType.Weapon } d || d.WeaponLevel < 1 || d.WeaponLevel > RefineMaterial.Length) continue;
            if (!Has(RefineMaterial[d.WeaponLevel - 1])) continue;
            items.Add(new ZcNotifyWeaponitemlistSub
            {
                Index = (short)(it.Index + 2), ItemId = (uint)it.NameId, Refine = it.Refine,
                Slot = new Equipslotinfo { Card0 = (uint)it.Cards[0], Card1 = (uint)it.Cards[1], Card2 = (uint)it.Cards[2], Card3 = (uint)it.Cards[3] },
            });
        }
        sd.Send(new ZcNotifyWeaponitemlist { Items = items });
        if (items.Count > 0)
        {
            sd.SkillState.MenuSkillId = WS_WEAPONREFINE;
            sd.SkillState.MenuSkillVal = lv;
        }
    }

    /// <summary>clif_parse_WeaponRefine: CZ_REQ_WEAPONREFINE with the client index of the chosen weapon.</summary>
    public static void WeaponRefineRequest(MapInstance map, Player sd, int clientIndex)
    {
        var st = sd.SkillState;
        if (st.MenuSkillId != WS_WEAPONREFINE) return; //Packet exploit?
        if (Trade.IsTrading(sd))
        {
            //Make it fail to avoid shop exploits where you sell something different than you see.
            UnitSkill.Fail(sd, sd.Cast.SkillId);
            st.MenuSkillId = st.MenuSkillVal = 0;
            return;
        }
        WeaponRefine(map, sd, clientIndex - 2);
        st.MenuSkillId = st.MenuSkillVal = 0; // clif_menuskill_clear
    }

    private static void UpgradeMessage(Player sd, int result, int nameId) =>
        sd.Send(new ZcAckWeaponrefine { Result = result, ItemId = (uint)nameId });

    /// <summary>skill_weaponrefine.</summary>
    private static void WeaponRefine(MapInstance map, Player sd, int idx)
    {
        var data = map.Data!;
        if (sd.Inventory.FirstOrDefault(i => i.Index == idx) is not { NameId: > 0 } item) return;
        if (data.Items.Get(item.NameId) is not { Type: ItemType.Weapon } ditem) return;
        if (!ditem.Refineable || ditem.WeaponLevel < 1 || ditem.WeaponLevel > RefineMaterial.Length)
        {
            UnitSkill.Fail(sd, sd.SkillState.MenuSkillId); // if the item isn't refinable
            return;
        }
        if (item.Refine >= sd.SkillState.MenuSkillVal || item.Refine >= 10)
        {
            UpgradeMessage(sd, 2, item.NameId);
            return;
        }
        var material = RefineMaterial[ditem.WeaponLevel - 1];
        var have = material == 0 ? null : sd.Inventory.Where(i => i.NameId == material && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault();
        if (have is null)
        {
            UpgradeMessage(sd, 3, material);
            return;
        }
        var cost = data.Refine.Next(ditem, item.Refine)?.Costs.FirstOrDefault(c => c.Type == RefineCostType.Normal);
        if (cost is null || data.Items.Get(cost.Material)?.Id != material)
        {
            UnitSkill.Fail(sd, sd.SkillState.MenuSkillId);
            return;
        }
        var per = cost.Rate / 100;
        if (((data.Jobs.Get(sd.Character.Class)?.MapId ?? 0) & JoblThird) != 0) per += 10;
        else per += (sd.Character.JobLevel - 50) / 2; //Updated per the new kro descriptions. [Skotlex]
        InventoryOps.Delete(sd, data, have.Index, 1);
        if (per > map.Random.Next(100))
        {
            item.Refine++;
            var ep = item.Equip;
            if (ep != 0) InventoryOps.Unequip(sd, data, item, notify: true, recalc: false);
            RandomOptions.Resend(sd, ditem, item, 3); // clif_delitem(type 3) + the item again
            UpgradeMessage(sd, 0, item.NameId);
            sd.Send(Refine.Ack(item, RefineResult.Success));
            Achievements.AchievementHooks.Update(sd, Achievements.AchievementGroup.EnchantSuccess, 2, ditem.WeaponLevel, item.Refine);
            if (ep != 0) InventoryOps.Equip(sd, data, item.Index, ep);
            Status.Experience.MiscEffect(sd, EffectRefineSuccess);
            if (item.Refine == 10) Social.Fame.RefinedOwnForge(sd, data, item.Cards, ditem.WeaponLevel); // skill.cpp:10672-10688
        }
        else
        {
            item.Refine = 0;
            if (item.Equip != 0) InventoryOps.Unequip(sd, data, item);
            UpgradeMessage(sd, 1, item.NameId);
            sd.Send(Refine.Ack(item, RefineResult.Failure));
            Achievements.AchievementHooks.Update(sd, Achievements.AchievementGroup.EnchantFail, 1, 1);
            InventoryOps.Delete(sd, data, item.Index, 1, reason: 2);
            Status.Experience.MiscEffect(sd, EffectRefineFailure);
            map.SendArea(sd.X, sd.Y, new ZcEmotion { Gid = sd.Id, Type = EtHuk });
        }
    }
}
