// Making items from produce_db: the Pharmacy list, weapon forging and ore refining. Ported from rathena (commit 1c33058),
// GPL-3.0: src/map/skill.cpp skill_can_produce_mix 12764-12834 and skill_produce_mix 12844-13560 (the branches of the
// second-job skills: BS_IRON / BS_STEEL / BS_ENCHANTEDSTONE ores, AM_PHARMACY, AL_HOLYWATER, SA_CREATECON, weapon
// forging, the menuskill_val 11-20 cooking dish and the 50% default); src/map/clif.cpp clif_skill_produce_mix_list
// 6358-6398 (ZC_MAKABLEITEMLIST), clif_parse_ProduceMix 13194-13222 (CZ_REQMAKINGITEM), clif_produceeffect 8195-8210
// (ZC_ACK_REQMAKINGITEM).
// Who opens the list: AM_PHARMACY (AlchemistSkills.cs, trigger 22) and the item scripts' `produce <level>` command
// (anvils and the ore furnace: trigger 1-3 weapons, 21 ores, menuskill_id -1). That script command belongs to the
// script layer; it can call SendList(p, -1, level).
// Genetic menus: clif_cooking_list 6413-6454 (ZC_MAKINGITEM_LIST), clif_parse_Cooking 13235-13260 (CZ_REQ_MAKINGITEM),
// skill_produce_mix's GN_* branches 13059-13170, 13298-13301, 13359-13388, 13401-13406, 13455-13494 (GeneticSkills.cs).
// Fame points (pc_addfame, Social/Fame.cs): skill.cpp:13291-13292 (forging), 13294-13332 (condensed potions in a row).
// Left out: produce logging, clif_solved_charname before ZC_ACK_REQMAKINGITEM, the cook_mastery parameter (0 here). An item that does
// not fit drops on the floor with skill_drop_items_full (GeneticSkills.AddProduced).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Skills;

public static class ProduceMix
{
    // itemdb.hpp:44-117
    private const int RedPotion = 501, YellowPotion = 503, WhitePotion = 504, RedSlimPotion = 545, YellowSlimPotion = 546,
        WhiteSlimPotion = 547, Alcohol = 970, Anvil = 986, OrideconAnvil = 987, GoldenAnvil = 988, EmperiumAnvil = 989,
        FlameHeart = 994, GreatNature = 997, Iron = 998, Steel = 999, StarCrumb = 1000, FireBottle = 7135, AcidBottle = 7136,
        ManEaterBottle = 7137, MiniBottle = 7138, CoatingBottle = 7139, HomunculusSupplement = 100371;
    private const uint NotifyRefineFailure = 2, NotifyRefineSuccess = 3, NotifyPharmacySuccess = 5, NotifyPharmacyFailure = 6; // clif.hpp:806-815
    private const short ProduceLog = 0; // LOG_TYPE_PRODUCE: the delete reason the client sees is 0
    private static readonly int[] EleTable = [3, 1, 4, 2]; // ELE_FIRE, ELE_WATER, ELE_WIND, ELE_EARTH

    /// <summary>skill_can_produce_mix: the recipe index + 1, or 0 when the player cannot make it.</summary>
    public static int CanProduce(Player sd, GameData data, int nameId, int trigger, int qty)
    {
        if (data.Items.Get(nameId) is null) return 0;
        ProduceEntry? e = null;
        foreach (var r in data.Produce.All)
        {
            if (r.NameId != nameId) continue;
            var j = r.ReqSkill;
            if (j > 0 && SkillTree.Check(sd, j) < r.ReqSkillLv) continue; // must iterate again to check other skills that produce it
            if (j > 0 && sd.SkillState.MenuSkillId > 0 && sd.SkillState.MenuSkillId != j) continue; // special case
            e = r;
            break;
        }
        if (nameId == HomunculusSupplement && SkillTree.Check(sd, SkillIds.AM_BIOETHICS) == 0) return 0;
        if (e is null) return 0;
        if (OverAmount(sd, data, nameId, qty)) return 0; // cannot carry the produced stuff
        if (trigger >= 0)
        {
            if (trigger > 20) { if (e.ItemLv != trigger) return 0; } // non-weapon, non-food item (itemlv must match)
            else if (trigger > 10) { if (e.ItemLv <= 10 || e.ItemLv > 20) return 0; } // food
            else if (e.ItemLv > trigger) return 0; // weapon (itemlv must be higher or equal)
        }
        foreach (var (id, amount) in e.Materials)
        {
            if (id == 0) continue;
            if (amount == 0) { if (Search(sd, id) is null) return 0; }
            else if (InventoryOps.Count(sd, id) < qty * amount) return 0;
        }
        return e.Id + 1;
    }

    /// <summary>pc_checkadditem == CHKADDITEM_OVERAMOUNT: a stack would pass MAX_AMOUNT.</summary>
    private static bool OverAmount(Player sd, GameData data, int nameId, int qty)
    {
        if (data.Items.Get(nameId) is not { } d || !InventoryOps.IsStackable(d)) return false;
        var stack = sd.Inventory.FirstOrDefault(i => i.NameId == nameId);
        return stack is not null && stack.Amount + qty > InventoryOps.MaxAmount;
    }

    /// <summary>pc_search_inventory: the first stack of the item.</summary>
    private static InventoryItem? Search(Player sd, int nameId) =>
        sd.Inventory.Where(i => i.NameId == nameId && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault();

    /// <summary>clif_skill_produce_mix_list: ZC_MAKABLEITEMLIST of what the player can make; opens the menu when not empty.</summary>
    public static void SendList(Player sd, GameData data, int skillId, int trigger)
    {
        var st = sd.SkillState;
        if (st.MenuSkillId == skillId) return; // avoid resending the menu
        var pkt = new ZcMakableitemlist();
        foreach (var r in data.Produce.All)
        {
            if (CanProduce(sd, data, r.NameId, trigger, 1) == 0) continue;
            if (skillId > 0 && r.ReqSkill != skillId) continue;
            pkt.Items.Add(new ZcMakableitemlistSub { ItemId = (uint)r.NameId });
        }
        sd.Send(pkt);
        if (pkt.Items.Count > 0)
        {
            st.MenuSkillId = skillId;
            st.MenuSkillVal = trigger;
        }
    }

    /// <summary>clif_parse_ProduceMix (CZ_REQMAKINGITEM).</summary>
    public static void Request(MapInstance map, Player sd, int nameId, int slot1, int slot2, int slot3)
    {
        var st = sd.SkillState;
        if (st.MenuSkillId is not (-1 or SkillIds.AM_PHARMACY or RuneKnightSkills.RK_RUNEMASTERY or GuillotineCrossSkills.GC_RESEARCHNEWPOISON)) return;
        if (Trade.IsTrading(sd))
        {
            // make it fail to avoid shop exploits where you sell something different than you see
            UnitSkill.Fail(sd, sd.Cast.SkillId);
            st.MenuSkillId = st.MenuSkillVal = 0;
            return;
        }
        var data = map.Data!;
        var idx = CanProduce(sd, data, nameId, st.MenuSkillVal, 1);
        if (idx != 0) Produce(map, sd, 0, nameId, slot1, slot2, slot3, 1, idx - 1);
        st.MenuSkillId = st.MenuSkillVal = 0; // clif_menuskill_clear
    }

    /// <summary>skill_produce_mix (skill.cpp:13248-13275): the produce_item_name_input bit that names a non-equipment item
    /// made by this skill (forged weapons are always signed).</summary>
    // Ported from rathena src/map/skill.cpp:13248-13275 (commit 1c33058), GPL-3.0
    public static int NameFlag(int skillId, int named) => skillId switch
    {
        SkillIds.BS_DAGGER or SkillIds.BS_SWORD or SkillIds.BS_TWOHANDSWORD or SkillIds.BS_AXE or SkillIds.BS_MACE
            or SkillIds.BS_KNUCKLE or SkillIds.BS_SPEAR => named & 0x1,
        SkillIds.AM_PHARMACY or SkillIds.AM_TWILIGHT1 or SkillIds.AM_TWILIGHT2 or SkillIds.AM_TWILIGHT3 => named & 0x2,
        SkillIds.AL_HOLYWATER or ArchBishopSkills.AB_ANCILLA => named & 0x8,
        AssassinCrossSkills.ASC_CDP => named & 0x10,
        _ => named & 0x80,
    };

    /// <summary>skill_produce_mix. produceIdx -1 looks the recipe up. True on success.</summary>
    public static bool Produce(MapInstance map, Player sd, int skillId, int nameId, int slot1, int slot2, int slot3, int qty, int produceIdx = -1)
    {
        var data = map.Data!;
        var status = sd.Status;
        var rnd = map.Random;
        int idx;
        if (produceIdx == -1)
        {
            idx = CanProduce(sd, data, nameId, -1, qty);
            if (idx == 0) return false;
            idx--;
        }
        else idx = produceIdx;
        var recipe = data.Produce.All.First(r => r.Id == idx);
        if (qty < 1) qty = 1;
        if (skillId == 0) skillId = recipe.ReqSkill; // a skill can be specified for some override cases
        if (skillId == GuillotineCrossSkills.GC_RESEARCHNEWPOISON) skillId = GuillotineCrossSkills.GC_CREATENEWPOISON; // skill.cpp:12872-12873

        int sc = 0, ele = 0;
        foreach (var slot in new[] { slot1, slot2, slot3 }) // qty should always be one if you are using these
        {
            if (slot <= 0) continue;
            if (Search(sd, slot) is not { } it) continue;
            if (slot == StarCrumb)
            {
                InventoryOps.Delete(sd, data, it.Index, 1, ProduceLog);
                sc++;
            }
            if (slot >= FlameHeart && slot <= GreatNature && ele == 0)
            {
                InventoryOps.Delete(sd, data, it.Index, 1, ProduceLog);
                ele = EleTable[slot - FlameHeart];
            }
        }

        var num = -1; // exclude the recipe
        foreach (var (id, amount) in recipe.Materials)
        {
            if (data.Items.Get(id) is null) continue;
            num++;
            var x = qty * amount;
            while (x > 0)
            {
                if (Search(sd, id) is not { } it) return false; // material item error
                var y = Math.Min(it.Amount, x);
                InventoryOps.Delete(sd, data, it.Index, y, ProduceLog);
                x -= y;
            }
        }

        var d = data.Items.Get(nameId)!;
        var equip = d.IsEquip && skillId is not (GeneticSkills.GN_CHANGEMATERIAL or GeneticSkills.GN_MAKEBOMB); // skill.cpp:12923
        var wlv = equip && d.Type == ItemType.Weapon ? d.WeaponLevel : 0;
        var baby = ((data.Jobs.Get(sd.Character.Class)?.MapId ?? 0) & JoblBaby) != 0;
        int makePer;
        if (!equip)
        {
            switch (skillId)
            {
                case SkillIds.BS_IRON or SkillIds.BS_STEEL or SkillIds.BS_ENCHANTEDSTONE:
                {
                    // Ores & Metals Refining - skill bonuses are straight from kRO website
                    var i = SkillTree.Check(sd, skillId);
                    makePer = sd.Character.JobLevel * 20 + status.Dex * 10 + status.Luk * 10 + RndValue(rnd, 1, 100) * 10;
                    makePer = nameId switch
                    {
                        Iron => makePer + 4000 + i * 500,
                        Steel => makePer + 3000 + i * 500,
                        StarCrumb => 100000,
                        _ => makePer + 1000 + i * 500, // Enchanted Stones
                    };
                    break;
                }
                case SkillIds.AL_HOLYWATER:
                    makePer = 100000;
                    break;
                case SkillIds.AM_PHARMACY or SkillIds.AM_TWILIGHT1 or SkillIds.AM_TWILIGHT2 or SkillIds.AM_TWILIGHT3:
                    makePer = SkillTree.Check(sd, SkillIds.AM_LEARNINGPOTION) * 50 + SkillTree.Check(sd, SkillIds.AM_PHARMACY) * 300
                        + sd.Character.JobLevel * 20 + status.Int / 2 * 10 + status.Dex * 10 + status.Luk * 10;
                    // his homun is a vanil with instruction change: +1% per level (skill.cpp:12968-12972)
                    if (sd.Homun is { IsActive: true } hd) makePer += HomunSkillTree.Check(hd, HomunSkillTree.HVAN_INSTRUCT) * 100;
                    switch (nameId)
                    {
                        case RedPotion or YellowPotion or WhitePotion: makePer += (1 + rnd.Next(100)) * 10 + 2000; break;
                        case Alcohol: makePer += (1 + rnd.Next(100)) * 10 + 1000; break;
                        case FireBottle or AcidBottle or ManEaterBottle or MiniBottle: makePer += (1 + rnd.Next(100)) * 10; break;
                        case YellowSlimPotion: makePer -= (1 + rnd.Next(50)) * 10; break;
                        case WhiteSlimPotion or CoatingBottle: makePer -= (1 + rnd.Next(100)) * 10; break;
                    }
                    var pp = data.Battle.Get("potion_produce_rate", 100);
                    if (pp != 100) makePer = makePer * pp / 100;
                    if (baby) makePer = makePer * 70 / 100; // baby classes receive a 30% penalty for these skills
                    break;
                case GuillotineCrossSkills.GC_CREATENEWPOISON: // skill.cpp:13055-13058
                {
                    var research = SkillTree.Check(sd, GuillotineCrossSkills.GC_RESEARCHNEWPOISON);
                    makePer = 3000 + 500 * research;
                    qty = 1 + rnd.Next(Math.Max(research, 1));
                    break;
                }
                case RuneKnightSkills.RK_RUNEMASTERY: // skill.cpp:13014-13052
                    (makePer, qty) = RuneKnightSkills.RuneRate(sd, nameId, rnd);
                    break;
                case SkillIds.SA_CREATECON:
                    makePer = 100000; // should be 100% success rate
                    break;
                case AssassinCrossSkills.ASC_CDP: // skill.cpp:12955-12957
                    makePer = AssassinCrossSkills.CdpRate(status);
                    break;
                case MeisterSkills.MT_M_MACHINE: // skill.cpp:13171-13176
                    (makePer, qty) = MeisterSkills.MakeRate(sd, skillId)!.Value;
                    break;
                case BioloSkills.BO_BIONIC_PHARMACY: // skill.cpp:13172-13177
                    (makePer, qty) = BioloSkills.MakeRate(sd, skillId)!.Value;
                    break;
                case GeneticSkills.GN_CHANGEMATERIAL or GeneticSkills.GN_S_PHARMACY or GeneticSkills.GN_MAKEBOMB or GeneticSkills.GN_MIX_COOKING:
                    (makePer, qty) = GeneticSkills.MakeRate(sd, data, rnd, skillId, nameId, qty); // skill.cpp:13059-13170
                    break;
                default:
                    if (sd.SkillState.MenuSkillId == SkillIds.AM_PHARMACY && sd.SkillState.MenuSkillVal is > 10 and <= 20)
                    {
                        // assume cooking dish (cook_mastery 0: not kept by ro_server yet)
                        const int cookMastery = 0;
                        var mv = sd.SkillState.MenuSkillVal;
                        makePer = mv >= 15 ? 10000
                            : 1200 * (mv - 10) + 20 * (sd.Character.BaseLevel + 1) + 20 * (status.Dex + 1)
                              + 100 * (rnd.Next(30 + 5 * (cookMastery / 400) - (6 + cookMastery / 80)) + (6 + cookMastery / 80))
                              - 400 * (recipe.ItemLv - 11 + 1) - 10 * (100 - status.Luk + 1) - 500 * (num - 1) - 100 * (rnd.Next(4) + 1);
                        break;
                    }
                    makePer = 5000;
                    break;
            }
        }
        else
        {
            // weapon forging
            makePer = sd.Character.JobLevel * 20 + status.Dex * 10 + status.Luk * 10 + RndValue(rnd, 1, 100) * 10;
            if (wlv is > 0 and < 4) makePer += 4 / wlv * 1000; // +40/+20/+10
            makePer += SkillTree.Check(sd, skillId) * 500; // smithing skills bonus
            makePer += SkillTree.Check(sd, SkillIds.BS_WEAPONRESEARCH) * 100;
            if (data.Battle.Get("oridecon_research_fix", 0) == 1 && wlv >= 3) makePer += SkillTree.Check(sd, SkillIds.BS_ORIDEOCON) * 100;
            if (ele != 0) makePer -= 2500; // element stone: -25%
            makePer -= sc * 1500; // star crumb: -15% each
            if (Search(sd, EmperiumAnvil) is not null) makePer += 1000;
            else if (Search(sd, GoldenAnvil) is not null) makePer += 500;
            else if (Search(sd, OrideconAnvil) is not null) makePer += 250;
            else if (Search(sd, Anvil) is not null) makePer += 0;
            var wp = data.Battle.Get("weapon_produce_rate", 100);
            if (wp != 100) makePer = makePer * wp / 100;
            if (baby) makePer = makePer * 70 / 100;
        }
        if (makePer < 1) makePer = 1;

        if (qty > 1 || rnd.Next(10000) < makePer)
        {
            var tmp = new InventoryItem { NameId = nameId, Amount = 1, Identify = true };
            var charId = sd.CharId;
            if (equip)
            {
                tmp.Cards = [Card0Forge, (sc * 5 << 8) + ele, charId & 0xFFFF, (charId >> 16) & 0xFFFF];
                tmp.CrafterCharId = charId;
            }
            else
            {
                var flag = NameFlag(skillId, data.Battle.Get("produce_item_name_input", 0x3));
                if (flag != 0)
                {
                    tmp.Cards = [Card0Create, 0, charId & 0xFFFF, (charId >> 16) & 0xFFFF];
                    tmp.CrafterCharId = charId;
                }
            }
            if (equip)
            {
                Effect(sd, 0, nameId);
                Experience.MiscEffect(sd, NotifyRefineSuccess);
                if (wlv >= 3 && (ele != 0 ? 1 : 0) + sc >= 3) // Fame point system [DracoRPG] (skill.cpp:13291-13292)
                    Social.Fame.AddFame(sd, data, data.Battle.Get("fame_forge", 10)); // a lv3 weapon with 3 additional ingredients
            }
            else
            {
                var fame = 0;
                tmp.Amount = 0;
                for (var i = 0; i < qty; i++)
                {
                    if ((GeneticSkills.FixedQuantity(skillId) || skillId is MeisterSkills.MT_M_MACHINE or BioloSkills.BO_BIONIC_PHARMACY) && makePer > 1) { tmp.Amount = qty; break; } // skill.cpp:13298-13301
                    if (qty == 1 || rnd.Next(10000) < makePer)
                    {
                        tmp.Amount++;
                        if (nameId < RedSlimPotion || nameId > WhiteSlimPotion) continue;
                        if (skillId is not (SkillIds.AM_PHARMACY or SkillIds.AM_TWILIGHT1 or SkillIds.AM_TWILIGHT2 or SkillIds.AM_TWILIGHT3)) continue;
                        switch (++sd.SkillState.PotionSuccessCounter) // add fame as needed (skill.cpp:13311-13326)
                        {
                            case 3: fame += data.Battle.Get("fame_pharmacy_3", 1); break; // 3 Condensed Potions in a row
                            case 5: fame += data.Battle.Get("fame_pharmacy_5", 3); break;
                            case 7: fame += data.Battle.Get("fame_pharmacy_7", 10); break;
                            case 10:
                                fame += data.Battle.Get("fame_pharmacy_10", 50);
                                sd.SkillState.PotionSuccessCounter = 0;
                                break;
                        }
                    }
                    else sd.SkillState.PotionSuccessCounter = 0;
                }
                if (fame != 0) Social.Fame.AddFame(sd, data, fame); // skill.cpp:13331-13332
                switch (skillId)
                {
                    case RuneKnightSkills.RK_RUNEMASTERY: // skill.cpp:13397-13400
                        Effect(sd, 4, nameId);
                        Experience.MiscEffect(sd, NotifyPharmacySuccess);
                        break;
                    case SkillIds.AM_PHARMACY or SkillIds.AM_TWILIGHT1 or SkillIds.AM_TWILIGHT2 or SkillIds.AM_TWILIGHT3 or GuillotineCrossSkills.GC_CREATENEWPOISON
                        or AssassinCrossSkills.ASC_CDP: // skill.cpp:13339
                        Effect(sd, 2, nameId);
                        Experience.MiscEffect(sd, NotifyPharmacySuccess);
                        break;
                    case SkillIds.BS_IRON or SkillIds.BS_STEEL or SkillIds.BS_ENCHANTEDSTONE:
                        Effect(sd, 0, nameId);
                        Experience.MiscEffect(sd, NotifyRefineSuccess);
                        break;
                    case BioloSkills.BO_BIONIC_PHARMACY when tmp.Amount > 0: // skill.cpp:13413-13417
                        Effect(sd, 2, nameId);
                        Experience.MiscEffect(sd, NotifyPharmacySuccess);
                        GeneticSkills.MsgSkill(sd, skillId, GeneticSkills.MsiSkillSuccess);
                        break;
                    case MeisterSkills.MT_M_MACHINE when tmp.Amount > 0: // skill.cpp:13407-13411
                        Effect(sd, 0, nameId);
                        Experience.MiscEffect(sd, NotifyRefineSuccess);
                        GeneticSkills.MsgSkill(sd, skillId, GeneticSkills.MsiSkillSuccess);
                        break;
                    case GeneticSkills.GN_MIX_COOKING or GeneticSkills.GN_MAKEBOMB or GeneticSkills.GN_S_PHARMACY when tmp.Amount > 0: // skill.cpp:13401-13406
                        Effect(sd, 6, nameId);
                        Experience.MiscEffect(sd, NotifyPharmacySuccess);
                        GeneticSkills.MsgSkill(sd, skillId, GeneticSkills.MsiSkillSuccess);
                        break;
                }
            }
            if (skillId == GeneticSkills.GN_CHANGEMATERIAL)
            {
                if (tmp.Amount > 0 && GeneticSkills.ChangeMaterialOutput(sd, data, rnd, tmp, d, qty)) // skill.cpp:13359-13388
                {
                    Effect(sd, 6, nameId);
                    Experience.MiscEffect(sd, NotifyPharmacySuccess);
                    GeneticSkills.MsgSkill(sd, skillId, GeneticSkills.MsiSkillSuccess); // skill.cpp:13386
                    return true;
                }
            }
            else if (tmp.Amount > 0)
            {
                GeneticSkills.AddProduced(sd, data, tmp, d, tmp.Amount); // clif_additem(sd, 0, 0, flag), skill_drop_items_full
                return true;
            }
        }

        // failure
        if (equip)
        {
            Effect(sd, 1, nameId);
            Experience.MiscEffect(sd, NotifyRefineFailure);
        }
        else
        {
            switch (skillId)
            {
                case RuneKnightSkills.RK_RUNEMASTERY: // skill.cpp:13451-13454
                    Effect(sd, 5, nameId);
                    Experience.MiscEffect(sd, NotifyPharmacyFailure);
                    break;
                case AssassinCrossSkills.ASC_CDP or SkillIds.AM_PHARMACY or SkillIds.AM_TWILIGHT1 or SkillIds.AM_TWILIGHT2 or SkillIds.AM_TWILIGHT3
                    or GuillotineCrossSkills.GC_CREATENEWPOISON:
                    if (skillId == AssassinCrossSkills.ASC_CDP) // 25% damage yourself (skill.cpp:13433-13435)
                        Battle.Combat.StatusDamage(map, null, sd, (long)sd.Character.MaxHp * 25 / 100, 0);
                    Effect(sd, 3, nameId);
                    Experience.MiscEffect(sd, NotifyPharmacyFailure);
                    sd.SkillState.PotionSuccessCounter = 0;
                    break;
                case SkillIds.BS_IRON or SkillIds.BS_STEEL or SkillIds.BS_ENCHANTEDSTONE:
                    Effect(sd, 1, nameId);
                    Experience.MiscEffect(sd, NotifyRefineFailure);
                    break;
                case GeneticSkills.GN_MIX_COOKING: // skill.cpp:13455-13487: a failed dish leaves a lump
                    if (qty == 0)
                    {
                        GeneticSkills.CookingCompensation(sd, data, rnd);
                        Effect(sd, 7, nameId);
                        Experience.MiscEffect(sd, NotifyPharmacyFailure);
                        GeneticSkills.MsgSkill(sd, skillId, GeneticSkills.MsiSkillFail); // skill.cpp:13485
                    }
                    break;
                case BioloSkills.BO_BIONIC_PHARMACY: // skill.cpp:13500-13504
                    Effect(sd, 3, nameId);
                    Experience.MiscEffect(sd, NotifyPharmacyFailure);
                    GeneticSkills.MsgSkill(sd, skillId, GeneticSkills.MsiSkillFail);
                    break;
                case GeneticSkills.GN_MAKEBOMB or GeneticSkills.GN_S_PHARMACY or GeneticSkills.GN_CHANGEMATERIAL: // skill.cpp:13488-13494
                    Effect(sd, 7, nameId);
                    Experience.MiscEffect(sd, NotifyPharmacyFailure);
                    GeneticSkills.MsgSkill(sd, skillId, GeneticSkills.MsiSkillFail);
                    break;
            }
        }
        return false;
    }

    /// <summary>clif_cooking_list (clif.cpp:6413-6454): ZC_MAKINGITEM_LIST; list type 4-6 for the Genetic menus.</summary>
    public static void CookingList(Player sd, GameData data, int trigger, int skillId, int qty, int listType)
    {
        var st = sd.SkillState;
        if (st.MenuSkillId == skillId) return; // avoid resending the menu
        var pkt = new ZcMakingitemList { MakeItem = (ushort)listType };
        foreach (var r in data.Produce.All)
            if (CanProduce(sd, data, r.NameId, trigger, qty) != 0)
                pkt.Items.Add(new ZcMakingarrowListSub { ItemId = (uint)r.NameId });
        if (pkt.Items.Count > 0 || skillId == SkillIds.AM_PHARMACY)
        {
            sd.Send(pkt);
            st.MenuSkillId = skillId;
            st.MenuSkillVal = trigger;
            st.MenuSkillVal2 = qty;
        }
        else st.MenuSkillId = st.MenuSkillVal = st.MenuSkillVal2 = 0; // clif_menuskill_clear (MSI_SKILL_INVENTORY_KINDCNT_OVER not sent)
    }

    /// <summary>clif_parse_Cooking (CZ_REQ_MAKINGITEM, clif.cpp:13235-13260).</summary>
    public static void Cooking(MapInstance map, Player sd, int type, int nameId)
    {
        var st = sd.SkillState;
        var amount = st.MenuSkillVal2 != 0 ? st.MenuSkillVal2 : 1;
        if (type == 6 && st.MenuSkillId is not (GeneticSkills.GN_MIX_COOKING or GeneticSkills.GN_S_PHARMACY)) return;
        if (Trade.IsTrading(sd))
        {
            UnitSkill.Fail(sd, sd.Cast.SkillId);
            st.MenuSkillId = st.MenuSkillVal = st.MenuSkillVal2 = 0;
            return;
        }
        var idx = CanProduce(sd, map.Data!, nameId, st.MenuSkillVal, amount);
        if (idx != 0) Produce(map, sd, type > 1 ? st.MenuSkillId : 0, nameId, 0, 0, 0, amount, idx - 1);
        st.MenuSkillId = st.MenuSkillVal = st.MenuSkillVal2 = 0;
    }

    /// <summary>rnd_value(min, max): inclusive.</summary>
    private static int RndValue(IRandom rnd, int min, int max) => min + rnd.Next(max - min + 1);

    /// <summary>clif_produceeffect: ZC_ACK_REQMAKINGITEM (0 success, 1 failure, 2 / 3 the alchemist ones).</summary>
    public static void Effect(Player sd, int flag, int nameId) =>
        sd.Send(new ZcAckReqmakingitem { Result = (short)flag, ItemId = (uint)nameId });
}
