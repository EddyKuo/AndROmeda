// Blacksmith skills. Ported from rathena src/map/skills/merchant/adrenalinerush.cpp, advancedadrenalinerush.cpp,
// powerthrust.cpp, weaponperfection.cpp, hammerfall.cpp and greed.cpp, and skill_factory_merchant.cpp (BS_MAXIMIZE)
// (commit 1c33058), GPL-3.0.
// Coverage (12 of 23 BS_ skills):
//   BS_ADRENALINE, BS_ADRENALINE2, BS_OVERTHRUST, BS_WEAPONPERFECT (party buffs; SC_ADRENALINE / SC_ADRENALINE2 ASPD
//   and HIT, SC_OVERTHRUST skill ratio, SC_WEAPONPERFECTION no size penalty, in Status/ and Battle/WeaponAttack.cs),
//   BS_MAXIMIZE (SC_MAXIMIZEPOWER: maximum weapon variance, 1 SP per interval), BS_HAMMERFALL (stun after 1 s,
//   SkillTimers.cs), BS_GREED; passives BS_HILTBINDING (+1 STR in StatusCalcPort, +4 mastery ATK in WeaponAttack.cs,
//   10% longer buffs), BS_WEAPONRESEARCH (WeaponAttack.cs), BS_SKINTEMPER (neutral / fire subele in StatusCalcPort).
// BS_REPAIRWEAPON (weaponrepair.cpp, clif_item_repair_list clif.cpp:7193-7222, clif_parse_RepairItem 13266-13288,
// skill_repairweapon skill.cpp:10500-10561; the broken flag itself is cleared by Items/BrokenItems.Repair). Forging and
// the ore skills (BS_IRON .. BS_SPEAR, BS_ENCHANTEDSTONE, BS_ORIDEOCON) are the produce rules in Skills/ProduceMix.cs.
// The `produce` script command is Scripting/Commands/Produce.cs (Game API Unit.OpenProduceList); BS_FINDINGORE is a drop
// in Items/MobRewards.cs (OreDiscovery, mob.cpp:3357-3370); BS_UNFAIRLYTRICK is read by Mammonite / Cart Termination.
// Left out: the pre-renewal weapon break chance of Power-Thrust (not in RENEWAL).
using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class BlacksmithSkills
{
    public static void Register(Action<SkillImpl> add)
    {
        add(new PartyWeaponBuff(SkillIds.BS_ADRENALINE));
        add(new PartyWeaponBuff(SkillIds.BS_ADRENALINE2));
        add(new PartyWeaponBuff(SkillIds.BS_OVERTHRUST));
        add(new PartyWeaponBuff(SkillIds.BS_WEAPONPERFECT));
        add(new StatusSkillImpl(SkillIds.BS_MAXIMIZE, endIfRunning: true));
        add(new HammerFall());
        add(new Greed());
        add(new WeaponRepair());
    }

    /// <summary>BS_REPAIRWEAPON: the list of the target's broken items (ZC_REPAIRITEMLIST).</summary>
    public sealed class WeaponRepair() : SkillImpl(SkillIds.BS_REPAIRWEAPON)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd || target is not Player dst) return;
            var items = dst.Inventory.Where(i => i.NameId > 0 && i.Attribute != 0 && !BrokenItems.IsHatchedEgg(i)).OrderBy(i => i.Index)
                .Select(i => new Protocol.RepairitemInfo2
                {
                    Index = (short)i.Index, ItemId = (uint)i.NameId, Refine = (byte)i.Refine,
                    Slot = new Protocol.Equipslotinfo { Card0 = (uint)i.Cards[0], Card1 = (uint)i.Cards[1], Card2 = (uint)i.Cards[2], Card3 = (uint)i.Cards[3] },
                }).ToList();
            if (items.Count == 0) { UnitSkill.Fail(sd, SkillId); return; }
            sd.Send(new Protocol.ZcRepairitemlist { Items = items });
            sd.SkillState.MenuSkillId = SkillId;
            sd.SkillState.MenuSkillVal = dst.Id;
            sd.SkillState.MenuSkillVal2 = lv;
        }
    }

    private static readonly int[] WeaponMaterials = [1002, 998, 999, 756, 0]; // iron ore, iron, steel, oridecon stone; RENEWAL lv 5
    private static readonly int[] ArmorMaterials = [999, 0];

    // Ported from rathena src/map/clif.cpp:13266-13288 and src/map/skill.cpp:10500-10561 (commit 1c33058), GPL-3.0
    /// <summary>clif_parse_RepairItem + skill_repairweapon: CZ_REQ_ITEMREPAIR2 with the chosen item's index.</summary>
    public static void Repair(MapInstance map, Player sd, int idx)
    {
        var st = sd.SkillState;
        if (st.MenuSkillId != SkillIds.BS_REPAIRWEAPON) return;
        if (Trade.IsTrading(sd))
        {
            UnitSkill.Fail(sd, sd.Cast.SkillId);
            st.MenuSkillId = st.MenuSkillVal = 0;
            return;
        }
        RepairWeapon(map, sd, idx);
        st.MenuSkillId = st.MenuSkillVal = 0; // clif_menuskill_clear
    }

    private static void RepairWeapon(MapInstance map, Player sd, int idx)
    {
        var data = map.Data!;
        if (map.Find(sd.SkillState.MenuSkillVal) is not Player target) return; // the target left this map
        if (idx == 0xFFFF || idx < 0) return; // cancel
        var item = target.Inventory.FirstOrDefault(i => i.Index == idx);
        if (item is null || item.NameId == 0 || item.Attribute == 0 || BrokenItems.IsHatchedEgg(item)) return;
        if (sd.CharId != target.CharId && !Combat.BattleCheckRange(sd, target,
                SkillTree.Range2(sd, data.Skills.Get(SkillIds.BS_REPAIRWEAPON)!, sd.SkillState.MenuSkillVal2, data)))
        {
            sd.Send(new Protocol.ZcAckItemrepair { Index = (ushort)(idx + 2), Result = 1 });
            return;
        }
        var d = data.Items.Get(item.NameId);
        var material = d?.Type switch
        {
            Data.ItemType.Weapon when d.WeaponLevel is >= 1 and <= 5 => WeaponMaterials[d.WeaponLevel - 1],
            Data.ItemType.Armor when d.ArmorLevel is >= 1 and <= 2 => ArmorMaterials[d.ArmorLevel - 1],
            _ => 0,
        };
        var have = material == 0 ? null : sd.Inventory.Where(i => i.NameId == material).OrderBy(i => i.Index).FirstOrDefault();
        if (have is null)
        {
            UnitSkill.Fail(sd, SkillIds.BS_REPAIRWEAPON);
            return;
        }
        UnitSkill.NoDamage(map, sd, target, SkillIds.BS_REPAIRWEAPON, 1);
        BrokenItems.Repair(target, data, item); // clears the broken state, clif_equiplist
        InventoryOps.Delete(sd, data, have.Index, 1);
        sd.Send(new Protocol.ZcAckItemrepair { Index = (ushort)(idx + 2), Result = 0 });
        if (sd.CharId != target.CharId) target.Send(new Protocol.ZcAckItemrepair { Index = (ushort)(idx + 2), Result = 0 });
    }

    /// <summary>
    /// Adrenaline Rush, Advanced Adrenaline Rush, Power-Thrust and Weapon Perfection: the status on the caster and,
    /// in a party, on every member near. val2 tells whether it was cast on oneself.
    /// </summary>
    public sealed class PartyWeaponBuff(int skillId) : SkillImpl(skillId)
    {
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            var data = map.Data!;
            var sk = data.Skills.Get(SkillId)!;
            var sd = src as Player;
            if (sd is null || (sd.Character.PartyId ?? 0) == 0 || (flag & 1) != 0)
            {
                var weapontype = sk.Require.Weapon;
                if (weapontype == 0 || target is not Player dstsd || UnitSkill.WeaponOk(dstsd, weapontype))
                    UnitSkill.NoDamage(map, target, target, SkillId, lv,
                        StatusChange.ScStart2(map, src, target, sk.Sc, 100, lv, src == target ? 1 : 0, UnitSkill.Time(map, SkillId, lv)));
                return;
            }
            var range = sk.GetSplash(lv);
            PriestSkills.ForEachPartyMember(map, sd, range,
                m => UnitSkill.CastEndNoDamageId(map, src, m, SkillId, lv, tick, flag | SkillFlag.BctParty | 1));
        }
    }

    public sealed class HammerFall() : SkillImpl(SkillIds.BS_HAMMERFALL)
    {
        // the stun lands 1 s later; the timer skill's type is the chance
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag) =>
            SkillTimers.Add(map, src, tick + 1000, target.Id, 0, 0, SkillId, lv, Math.Min(20 + 10 * lv, 50 + 5 * lv), flag);

        public override void CastEndPos2(MapInstance map, Unit src, int x, int y, int lv, long tick, int flag)
        {
            var i = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            var f = flag | SkillFlag.BctEnemy | 2;
            SkillAttack.ForEachInArea(map, x - i, y - i, x + i, y + i, src, f,
                bl => UnitSkill.CastEndNoDamageId(map, src, bl, SkillId, lv, tick, f));
        }
    }

    public sealed class Greed() : SkillImpl(SkillIds.BS_GREED)
    {
        // map_foreachinallrange(skill_greed, target, splash, BL_ITEM): pick up every item around
        public override void CastEndNoDamageId(MapInstance map, Unit src, Unit target, int lv, long tick, int flag)
        {
            if (src is not Player sd) return;
            UnitSkill.NoDamage(map, src, target, SkillId, lv);
            var range = map.Data!.Skills.Get(SkillId)!.GetSplash(lv);
            foreach (var fitem in map.UnitsInRange(target.X, target.Y, range, mobs: false).OfType<FloorItem>().Where(f => Combat.CheckDistance(target, f, range)).ToList())
                FloorItems.TakeItem(sd, map.Data!, fitem);
        }
    }
}
