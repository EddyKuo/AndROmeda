// Inventory changes on the player's map queue. Ported from rathena
// src/map/pc.cpp (commit 1c33058), GPL-3.0: pc_additem 5991-6110 (with the item_db stack limit 6006-6009, 6026),
// pc_delitem 6123-6160, pc_equipitem (equip positions, look changes),
// pc_unequipitem; packets from clif.cpp clif_additem 2837, clif_delitem 2916,
// clif_equipitemack 4311, clif_unequipitemack 4337.
// Left out: itemdb_isNoEquip (db/re/item_noequip.txt: what may not be worn or used on a kind of map, docs 426 §7.3).
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.WeaponType;

namespace RoServer.Core.Items;

public enum AddItemResult : byte { Success, Invalid, Overweight, Item, OverItem, OverAmount, RefusedTime, StackLimit }

/// <summary>clif.hpp:523 for PACKETVER_MAIN_NUM >= 20121205.</summary>
public enum EquipAck : byte { Ok = 0, FailLevel = 1, Fail = 2 }

public static class InventoryOps
{
    public const int MaxAmount = GameConstants.MaxAmount; // mmo.hpp MAX_AMOUNT
    public const int MaxInventory = 200;  // mmo.hpp MAX_INVENTORY

    /// <summary>item_data::isStackable (itemdb.cpp:4932-4942): ammo stacks even though it is equipment.</summary>
    public static bool IsStackable(ItemData d) =>
        d.Type is not (ItemType.Weapon or ItemType.Armor or ItemType.PetEgg or ItemType.PetArmor or ItemType.ShadowGear);

    public static int Weight(Player p, ItemDb items) => p.Inventory.Sum(i => (items.Get(i.NameId)?.Weight ?? 0) * i.Amount);

    /// <summary>pc_additem. On success the client gets ZC_ITEM_PICKUP_ACK and the new weight.</summary>
    public static AddItemResult Add(Player p, GameData data, InventoryItem item, int amount) => Add(p, data, item, amount, out _);

    /// <summary>pc_additem; slot is the stack the amount went to (a cross-map trade can take it back, Items/Trade.Remote.cs).</summary>
    internal static AddItemResult Add(Player p, GameData data, InventoryItem item, int amount, out InventoryItem? added)
    {
        added = null;
        if (item.NameId == 0 || amount <= 0) return AddItemResult.Invalid;
        if (amount > MaxAmount) return AddItemResult.OverAmount;
        if (data.Items.Get(item.NameId) is not { } d) return AddItemResult.Invalid;
        if (OverStack(d.StackInventory, d, amount)) return AddItemResult.StackLimit; // item stack limitation (pc.cpp:6006-6009)
        var w = d.Weight * amount;
        if (p.Status.Weight + w > p.Status.MaxWeight) return AddItemResult.Overweight;

        InventoryItem? slot = null;
        if (IsStackable(d) && item.ExpireTime is null)
        {
            slot = p.Inventory.FirstOrDefault(i => i.NameId == item.NameId && i.Bound == item.Bound && i.ExpireTime is null
                                                   && i.UniqueId == item.UniqueId && i.Cards.AsSpan().SequenceEqual(item.Cards));
            if (slot is not null)
            {
                if (amount > MaxAmount - slot.Amount || OverStack(d.StackInventory, d, amount, slot.Amount)) return AddItemResult.OverAmount; // pc.cpp:6026
                if (slot.Index >= p.Character.InventorySlots) return AddItemResult.OverAmount;
                slot.Amount += amount;
            }
        }
        if (slot is null)
        {
            var index = FreeIndex(p);
            if (index < 0 || index >= p.Character.InventorySlots) return AddItemResult.OverItem;
            slot = item.Clone();
            slot.DbId = 0;
            slot.Index = index;
            slot.Equip = 0;
            slot.EquipSwitch = 0;
            slot.Amount = amount;
            p.Inventory.Add(slot);
        }
        added = slot;
        p.Send(PickupAck(slot, d, amount, 0));
        p.Status.Weight += w;
        WeightStatus.Par(p, data); // clif_updatestatus(SP_WEIGHT): pc_updateweightstatus first
        Achievements.AchievementHooks.Update(p, Achievements.AchievementGroup.GetItem, d.Sell); // pc.cpp:6087 (value_sell)
        Quests.QuestInfo.Show(p); // pc.cpp:6088 pc_show_questinfo
        if (slot.ExpireTime is not null) Rentals.Added(p, slot, slot.NameId); // rental item check (pc.cpp:6074-6085)
        return AddItemResult.Success;
    }

    // Ported from rathena src/map/pc.cpp:6006 and 6026, 5744/5753, 6602/6631, src/map/storage.cpp:251/267, 741/757
    // (commit 1c33058), GPL-3.0
    /// <summary>
    /// The item_db stack limit test: <c>stack.X &amp;&amp; amount &gt; stack.amount - have</c>, where X is the container's flag
    /// (inventory, cart, storage, guild storage) and have is what the stack being added to already holds (0 for a new one).
    /// </summary>
    public static bool OverStack(bool applies, ItemData d, int amount, int have = 0) => applies && amount > d.StackAmount - have;

    internal static int FreeIndex(Player p)
    {
        var used = p.Inventory.Select(i => i.Index).ToHashSet();
        for (var i = 0; i < MaxInventory; i++) if (!used.Contains(i)) return i;
        return -1;
    }

    public static ZcItemPickupAck PickupAck(InventoryItem it, ItemData d, int amount, byte fail) => fail != 0
        ? new ZcItemPickupAck { Index = (ushort)(it.Index + 2), Count = (ushort)amount, Result = fail, Slot = new Equipslotinfo(), OptionData = Enumerable.Range(0, 5).Select(_ => new ItemOptions()).ToArray() }
        : new ZcItemPickupAck
        {
            Index = (ushort)(it.Index + 2), Count = (ushort)amount, Nameid = (uint)it.NameId,
            IsIdentified = (byte)(it.Identify ? 1 : 0), IsDamaged = (byte)(it.Attribute != 0 ? 1 : 0), RefiningLevel = it.Refine,
            Slot = new Equipslotinfo { Card0 = (uint)it.Cards[0], Card1 = (uint)it.Cards[1], Card2 = (uint)it.Cards[2], Card3 = (uint)it.Cards[3] },
            Location = (uint)d.Locations, Type = (byte)d.ClientType, Result = 0,
            HireExpireDate = 0, BindOnEquipType = (ushort)(it.Bound != 0 && !IsStackable(d) ? 2 : d.BindOnEquip ? 1 : 0),
            OptionData = Enumerable.Range(0, 5).Select(k => k < it.Options.Length
                ? new ItemOptions { Index = it.Options[k].Id, Value = it.Options[k].Value, Param = it.Options[k].Param } : new ItemOptions()).ToArray(),
            Favorite = (byte)(it.Favorite ? 1 : 0), Look = (ushort)d.View, Grade = it.EnchantGrade,
        };

    /// <summary>pc_delitem: removes amount from the stack at index; reason goes to ZC_DELETE_ITEM_FROM_BODY.</summary>
    public static bool Delete(Player p, GameData data, int index, int amount, short reason = 0, bool notify = true)
    {
        var it = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (it is null || amount <= 0 || it.Amount < amount || data.Items.Get(it.NameId) is not { } d) return false;
        it.Amount -= amount;
        p.Status.Weight -= d.Weight * amount;
        if (it.Amount <= 0)
        {
            if (it.Equip != 0) Unequip(p, data, it, notify: false);
            p.Inventory.Remove(it);
        }
        if (notify) p.Send(new ZcDeleteItemFromBody { DeleteType = reason, Index = (ushort)(index + 2), Count = (short)amount });
        WeightStatus.Par(p, data); // clif_updatestatus(SP_WEIGHT): pc_updateweightstatus first
        Quests.QuestInfo.Show(p); // pc.cpp:6125 pc_show_questinfo
        return true;
    }

    public static int Count(Player p, int nameId) => p.Inventory.Where(i => i.NameId == nameId).Sum(i => i.Amount);

    /// <summary>
    /// The stacks of an item in the order a script takes them (buildin_delitem_search, script.cpp:8415-8565): first what is
    /// not worn, not refined and has no cards (nor a maker's name), then the rest; each by its slot. So the weapon in the
    /// hand is not handed in while a plain one is in the bag.
    /// </summary>
    public static List<InventoryItem> TakeOrder(Player p, GameData data, int nameId)
    {
        var egg = data.Items.Get(nameId)?.Type == ItemType.PetEgg; // an egg's cards are the pet in it: not looked at
        bool Plain(InventoryItem i) => i.Equip == 0 && i.Refine == 0 && (egg || i.Cards.All(c => c == 0));
        return p.Inventory.Where(i => i.NameId == nameId).OrderBy(i => Plain(i) ? 0 : 1).ThenBy(i => i.Index).ToList();
    }

    // db/re/skill_db.yml ids
    private const int AsLeft = 133, AsVenomKnife = 1004;
    // clif.hpp:597 and the PACKETVER 20260219 branch at clif.hpp:634
    private const ushort MsiFailNeedEquippedBow = 1691, MsiWrongBullet = 2493;

    /// <summary>pc_isequip(sd, n) == ITEM_EQUIP_ACK_OK for a stack the player has (false for an unknown item).</summary>
    public static bool IsEquipOk(Player p, GameData data, InventoryItem it) =>
        data.Items.Get(it.NameId) is { } d && CanEquip(p, data, d, it) == EquipAck.Ok;

    // Ported from rathena src/map/pc.cpp:1850-1925 (commit 1c33058), GPL-3.0
    /// <summary>pc_isequip: level, gender, broken (attribute 1) and the ammo/weapon checks, the Super Novice link
    /// (pc.cpp:1864-1880). Not ported: PC_PERM_USE_ALL_EQUIPMENT, item map restrictions.</summary>
    private static EquipAck CanEquip(Player p, GameData data, ItemData d, InventoryItem it)
    {
        var lv = p.Character.BaseLevel;
        if (Skills.SoulLinkerSkills.HasSpirit(p, Skills.SoulLinkerSkills.SL_SUPERNOVICE))
        {
            // Spirit of Super Novice: every helm from 90, the level 4 daggers, one-handed swords, axes, maces and staves from 96
            if (lv >= 90 && (d.Locations & (EquipPos.HeadLow | EquipPos.HeadMid | EquipPos.HeadTop)) != 0) return EquipAck.Ok;
            if (lv >= 96 && (d.Locations & EquipPos.Arms) != 0 && d.Type == ItemType.Weapon && d.WeaponLevel == 4
                && d.SubType?.ToLowerInvariant() is "dagger" or "1hsword" or "1haxe" or "2haxe" or "mace" or "staff" or "2hstaff")
                return EquipAck.Ok;
        }
        if (d.EquipLevelMin > 0 && lv < d.EquipLevelMin) return EquipAck.FailLevel;
        if (d.EquipLevelMax > 0 && lv > d.EquipLevelMax) return EquipAck.FailLevel;
        if (d.Gender is 0 or 1 && d.Gender != (p.Character.Sex == "F" ? 0 : 1)) return EquipAck.Fail;
        if (it.Attribute == 1) return EquipAck.Fail; // broken equip (pc.cpp:1889-1891)
        if (!Skills.EquipBreak.CanWear(p, d)) return EquipAck.Fail; // strip statuses (pc.cpp:1942-1950)
        if ((d.Locations & EquipPos.Ammo) != 0)
        {
            var check = data.Battle.Get("ammo_check_weapon", 1) != 0;
            var w = p.Status.Weapon;
            switch (d.SubType?.ToLowerInvariant())
            {
                case "arrow": // AMMO_ARROW
                    if (check && w != WBow && w != WMusical && w != WWhip) { p.Send(new ZcMsg { MsgId = MsiFailNeedEquippedBow }); return EquipAck.Fail; }
                    break;
                case "dagger": // AMMO_DAGGER
                    if (Skills.SkillTree.Check(p, AsVenomKnife) <= 0) return EquipAck.Fail;
                    break;
                case "bullet" or "shell": // AMMO_BULLET, AMMO_SHELL (RENEWAL adds W_GRENADE)
                    if (check && w != WRevolver && w != WRifle && w != WGatling && w != WShotgun && w != WGrenade)
                    {
                        p.Send(new ZcMsg { MsgId = MsiWrongBullet });
                        return EquipAck.Fail;
                    }
                    break;
            }
        }
        if (!JobCanUse(p, data, d)) return EquipAck.Fail; // pc.cpp:1962-1963
        if (!IsItemClass(p, data, d)) return EquipAck.Fail; // pc.cpp:1965-1966
        return EquipAck.Ok;
    }

    private static int ClassIndex(long mapId) => (mapId & Jobl21) != 0 ? 1 : (mapId & Jobl22) != 0 ? 2 : 0;

    /// <summary>EAJ_{name} of the item_db Jobs key: the MAPID_ of the same name (SoulLinker = SOUL_LINKER and the like).</summary>
    private static long? ItemJobMapId(JobDb jobs, string name) =>
        jobs.MapIdOf(name.ToUpperInvariant())
        ?? jobs.MapIdOf(System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", "_").ToUpperInvariant());

    // Ported from rathena src/map/pc.cpp:1771-1792 and itemdb.cpp:3201-3229 (itemdb_jobid2mapid) (commit 1c33058), GPL-3.0
    /// <summary>pc_job_can_use_item: the item's class_base bit for the player's first job, in the 2-1 / 2-2 / base row.</summary>
    internal static bool JobCanUse(Player p, GameData data, ItemData d)
    {
        if (d.Jobs is null) return true;
        var classBase = new ulong[3];
        foreach (var (name, on) in d.Jobs)
        {
            var mask = new ulong[3];
            long? m = name == "All" ? null : ItemJobMapId(data.Jobs, name);
            var all = name == "All" || m is null;
            if (all) mask[0] = mask[1] = mask[2] = ulong.MaxValue; // MAPID_ALL
            else if ((m!.Value & JobDb.FirstMask) < 64) mask[ClassIndex(m.Value)] = 1UL << (int)(m.Value & JobDb.FirstMask);
            var active = on || (name != "All" && m is null); // an unknown job defaults to All (itemdb.cpp:355-358)
            for (var i = 0; i < 3; i++)
                if (mask[i] != 0) classBase[i] = active ? classBase[i] | mask[i] : classBase[i] & ~mask[i];
            if (name != "All" && m is null) break;
        }
        var cls = data.Jobs.Get(p.Character.Class)?.MapId ?? 0;
        var first = cls & JobDb.FirstMask;
        return first < 64 && (classBase[ClassIndex(cls)] & (1UL << (int)first)) != 0;
    }

    // Ported from rathena src/map/pc.cpp:1804-1842 (RENEWAL branch) (commit 1c33058), GPL-3.0
    /// <summary>pc_isItemClass: item->class_upper against normal / trans / baby / third / fourth.</summary>
    internal static bool IsItemClass(Player p, GameData data, ItemData d)
    {
        var c = data.Jobs.Get(p.Character.Class)?.MapId ?? 0;
        var u = d.ClassUpper;
        bool Has(long bits) => (c & bits) != 0;
        if ((u & ItemData.ItemJNormal) != 0 && !Has(JoblUpper | JoblBaby | JoblThird | JoblFourth)) return true;
        if ((u & ItemData.ItemJUpper) != 0 && Has(JoblUpper) && !Has(JoblThird)) return true;
        if ((u & ItemData.ItemJBaby) != 0 && Has(JoblBaby) && !Has(JoblThird)) return true;
        if ((u & ItemData.ItemJThird) != 0 && Has(JoblThird) && !Has(JoblUpper | JoblBaby) && !Has(JoblFourth)) return true;
        if ((u & ItemData.ItemJThirdUpper) != 0 && Has(JoblThird) && Has(JoblUpper) && !Has(JoblFourth)) return true;
        if ((u & ItemData.ItemJThirdBaby) != 0 && Has(JoblThird) && Has(JoblBaby) && !Has(JoblFourth)) return true;
        if ((u & ItemData.ItemJFourth) != 0 && Has(JoblFourth)) return true;
        return false;
    }

    // Ported from rathena src/map/pc.cpp:1464-1482 (commit 1c33058), GPL-3.0
    /// <summary>pc_equippoint_sub: daggers, one-handed swords and axes go in either hand for Assassin-class
    /// jobs, Kagerou/Oboro and anyone with AS_LEFT (review I6).</summary>
    public static uint EquipPoint(Player p, GameData data, ItemData d)
    {
        if (!d.IsEquip) return 0;
        var ep = (uint)d.Locations;
        if (d.Type == ItemType.Weapon && d.SubType is { } sub
            && (sub.Equals("Dagger", StringComparison.OrdinalIgnoreCase) || sub.Equals("1hSword", StringComparison.OrdinalIgnoreCase) || sub.Equals("1hAxe", StringComparison.OrdinalIgnoreCase)))
        {
            var cls = data.Jobs.Get(p.Character.Class)?.MapId ?? 0;
            if (Skills.SkillTree.Check(p, AsLeft) > 0 || data.Jobs.IsJob(cls, JobDb.SecondMask, "ASSASSIN") || data.Jobs.IsJob(cls, JobDb.SecondMask, "KAGEROUOBORO"))
            {
                if (ep == (uint)EquipPos.HandR) return (uint)EquipPos.Arms;
                if (ep == (uint)EquipPos.ShadowWeapon) return (uint)(EquipPos.ShadowWeapon | EquipPos.ShadowShield);
            }
        }
        return ep;
    }

    /// <summary>pc_equipitem (index is the server index; reqPos the client's wearLocation).</summary>
    public static bool Equip(Player p, GameData data, int index, uint reqPos)
    {
        var it = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (it is null || data.Items.Get(it.NameId) is not { } d) return false;
        var pos = EquipPoint(p, data, d); // pc_equippoint (pc.cpp:12043)
        var res = CanEquip(p, data, d, it);
        if (res != EquipAck.Ok) { p.Send(EquipAckPacket(it, d, res, 0)); return false; }
        if ((pos & reqPos) == 0 || it.Equip != 0 || !d.IsEquip) { p.Send(EquipAckPacket(it, d, EquipAck.Fail, 0)); return false; }
        if (Skills.MinstrelSkills.EquipLocked(p)) { p.Send(EquipAckPacket(it, d, EquipAck.Fail, 0)); return false; } // canequip_tick (pc.cpp:12032-12039)
        // sc.cant.equip (Berserk, Saturday Night Fever, Kyougaku) or a weapon under SC_PYROCLASTIC (pc.cpp:12072-12079)
        if (StatusLocked(p, data, "NoEquipItem", d)) { p.Send(EquipAckPacket(it, d, EquipAck.Fail, 0)); return false; }

        const uint acc = (uint)EquipPos.AccRL, arms = (uint)EquipPos.Arms;
        const uint shadowArms = (uint)(EquipPos.ShadowWeapon | EquipPos.ShadowShield);
        if (pos == acc)
        {
            pos = reqPos & acc;
            if (pos == acc) pos = p.EquippedAt(EquipPos.AccR) is not null && p.EquippedAt(EquipPos.AccL) is null ? (uint)EquipPos.AccL : (uint)EquipPos.AccR;
        }
        else if (pos == arms && (uint)d.Locations == (uint)EquipPos.HandR)
        {
            // Dual wield capable weapon (pc.cpp:12100-12107, RENEWAL branch)
            pos = reqPos & arms;
            if (pos == arms) pos = p.EquippedAt(EquipPos.HandR) is not null && p.EquippedAt(EquipPos.HandL) is null ? (uint)EquipPos.HandL : (uint)EquipPos.HandR;
        }
        else if (pos == shadowArms && (uint)d.Locations == (uint)EquipPos.ShadowWeapon)
        {
            // pc.cpp:12112-12116
            pos = reqPos & shadowArms;
            if (pos == shadowArms) pos = p.EquippedAt(EquipPos.ShadowWeapon) is not null ? (uint)EquipPos.ShadowShield : (uint)EquipPos.ShadowWeapon;
        }
        // Free the slots the item takes: pc_unequipitem flag 1|2|4 (pc.cpp:12150-12158), so status_calc_pc runs after each
        // one (flag 1, pc.cpp:12350-12352) and its changed stats go out before the new item's ack; flag 4 skips
        // pc_checkallowskill (pc.cpp:12320-12321) and keeps the ammo (pc.cpp:12460). Live batch 46 (ex, item 212): a
        // Cotton Shirt over another, rAthena sent DEF 0 then DEF 10, ro_server nothing.
        // The loop goes over the slots in EQI order and sets sd->equip_index[i] = n as it goes, so an item taken off a
        // later slot already sees the new one in the earlier slots (a bow over a knife: the bow is in EQI_HAND_L while the
        // knife comes off EQI_HAND_R, so the look and the recalc count it as a left-hand item).
        // The weapon type (pc_calcweapontype) takes the new item only after the loop: p.Equipping (live batch 47, cl).
        p.Equipping = it;
        try
        {
            foreach (var bit in EqiOrder)
            {
                if ((pos & (uint)bit) == 0) continue;
                if (p.Inventory.FirstOrDefault(o => o != it && (o.Equip & (uint)bit) != 0) is { } other
                    && Unequip(p, data, other, notify: true, recalc: false, keepAmmo: true, script: false))
                {
                    StatusNotify.Recalc(p, data);
                    EquipScripts.Run(p, data, other, equip: false); // pc_unequipitem_sub: after status_calc_pc (pc.cpp:12350-12382)
                }
                it.Equip |= (uint)bit;
            }
        }
        finally { p.Equipping = null; }
        it.Equip = pos;
        if (pos == (uint)EquipPos.Ammo) ArrowEquip(p, it); // pc.cpp:12163-12165: clif_arrowequip + clif_arrow_fail(ARROWFAIL_SUCCESS)
        else p.Send(EquipAckPacket(it, d, EquipAck.Ok, pos));
        AfterLookChange(p, data, pos);
        if ((pos & (uint)EquipPos.Arms) != 0 && d.Type == ItemType.Weapon) AmmoForWeapon(p, data, d);
        StatusNotify.Recalc(p, data);
        Skills.UnitSkill.CheckAllowSkill(p, data); // pc.cpp:12231 (after the recalc here: Status.Weapon is set by it)
        EquipScripts.Run(p, data, it, equip: true); // OnEquip script after status_calc_pc (pc.cpp:12253-12282)
        return true;
    }

    /// <summary>equip_bitmask (pc.cpp:693-715): the EQI_* slot order.</summary>
    internal static readonly EquipPos[] EqiOrder =
    [
        EquipPos.AccL, EquipPos.AccR, EquipPos.Shoes, EquipPos.Garment, EquipPos.HeadLow, EquipPos.HeadMid, EquipPos.HeadTop,
        EquipPos.Armor, EquipPos.HandL, EquipPos.HandR, EquipPos.CostumeHeadTop, EquipPos.CostumeHeadMid, EquipPos.CostumeHeadLow,
        EquipPos.CostumeGarment, EquipPos.Ammo, EquipPos.ShadowArmor, EquipPos.ShadowWeapon, EquipPos.ShadowShield,
        EquipPos.ShadowShoes, EquipPos.ShadowAccR, EquipPos.ShadowAccL,
    ];

    private static readonly string[] AmmoWeapons = ["Bow", "Musical", "Whip", "Revolver", "Rifle", "Gatling", "Shotgun", "Grenade"];

    private static bool SubIs(ItemData d, params string[] names) =>
        d.SubType is { } sub && names.Any(n => sub.Equals(n, StringComparison.OrdinalIgnoreCase));

    private static InventoryItem? WornAmmo(Player p) => p.Inventory.FirstOrDefault(i => (i.Equip & (uint)EquipPos.Ammo) != 0);

    /// <summary>pc_equipitem with ammo_unequip: worn ammo the new weapon cannot shoot comes off (flag 2|4).</summary>
    // Ported from rathena src/map/pc.cpp:12201-12226 (commit 1c33058), GPL-3.0
    private static void AmmoForWeapon(Player p, GameData data, ItemData weapon)
    {
        if (data.Battle.Get("ammo_unequip", 1) == 0 || WornAmmo(p) is not { } ammo || data.Items.Get(ammo.NameId) is not { } a) return;
        var off = SubIs(a, "Arrow") ? !SubIs(weapon, "Bow", "Musical", "Whip")
            : SubIs(a, "Bullet", "Shell") && !SubIs(weapon, "Revolver", "Rifle", "Gatling", "Shotgun", "Grenade"); // RENEWAL: W_GRENADE too
        if (off) Unequip(p, data, ammo, notify: true, recalc: false, keepAmmo: true);
    }

    private static bool StatusLocked(Player p, GameData data, string state, ItemData? d) =>
        !p.Sc.Empty && (Status.StatusChange.HasState(data, p, state) || (p.Sc.Has(Skills.HomunSSkills.ScPyroclastic) && d?.Type == ItemType.Weapon));

    /// <summary>
    /// The client's unequip request (pc_unequipitem flag 0): sc.cant.unequip (Berserk, Saturday Night Fever, Bloody Lust,
    /// Kyougaku) or a weapon under SC_PYROCLASTIC keeps it on (pc.cpp:12411-12417). The internal callers pass flag 2.
    /// </summary>
    public static bool UnequipRequest(Player p, GameData data, InventoryItem it)
    {
        if (it.Equip != 0 && StatusLocked(p, data, "NoUnEquipItem", data.Items.Get(it.NameId)))
        {
            p.Send(new ZcReqTakeoffEquipAck { Index = (ushort)(it.Index + 2), WearLocation = 0, Flag = 1 }); // clif_unequipitemack(sd, n, 0, false)
            return false;
        }
        return Unequip(p, data, it);
    }

    /// <summary>pc_unequipitem. keepAmmo is flag 4: a weapon that shoots ammo does not take the ammo off with it. script: run
    /// the UnEquipScript at the end (false: the caller runs it after its own status calculation).</summary>
    public static bool Unequip(Player p, GameData data, InventoryItem it, bool notify = true, bool recalc = true, bool keepAmmo = false,
        bool script = true)
    {
        if (it.Equip == 0) { if (notify) p.Send(new ZcReqTakeoffEquipAck { Index = (ushort)(it.Index + 2), WearLocation = 0, Flag = 1 }); return false; }
        var pos = it.Equip;
        Status.AutoBonus.Unequipped(p, pos); // pc_deleteautobonus x3 (pc.cpp:12315-12317)
        it.Equip = 0;
        // pc.cpp:12427-12457: clif_changelook LOOK_WEAPON / LOOK_SHIELD go out before clif_unequipitemack; the headgear and
        // garment looks come later from status_calc_pc. Live batch 27 (@jobchange 8 taking a Knife off): rAthena sends the
        // weapon's ZC_SPRITE_CHANGE2 first, ro_server sent the ack first.
        // Ported from rathena src/map/pc.cpp:12427-12457 (commit 1c33058), GPL-3.0
        var lookBefore = AfterLookChange(p, data, pos, LookPart.Hands);
        if (notify) p.Send(new ZcReqTakeoffEquipAck { Index = (ushort)(it.Index + 2), WearLocation = pos, Flag = 0 }); // success is 0 since 20110824
        // pc.cpp:12459-12478: a bow, instrument, whip or gun coming off takes the worn ammo off too (ammo_unequip)
        if (!keepAmmo && (pos & (uint)EquipPos.Arms) != 0 && data.Items.Get(it.NameId) is { Type: ItemType.Weapon } wd
            && SubIs(wd, AmmoWeapons) && data.Battle.Get("ammo_unequip", 1) != 0 && WornAmmo(p) is { } worn)
        {
            p.Send(new ZcReqTakeoffEquipAck { Index = (ushort)(worn.Index + 2), WearLocation = worn.Equip, Flag = 0 });
            worn.Equip = 0;
        }
        Skills.AssassinCrossSkills.Unequipped(p, data, pos); // SC_EDP ends with the weapon (pc.cpp:12436-12440)
        // status_db.removeByStatusFlag: SCF_REMOVEONUNEQUIP, ..WEAPON (endows, Aura Blade, Enchant Poison ...), ..ARMOR (pc.cpp:12457-12489)
        if (p.Map is { } smap && !p.Sc.Empty)
        {
            EndByFlag(smap, p, data, "RemoveOnUnequip");
            if ((pos & (uint)EquipPos.Arms) != 0 && data.Items.Get(it.NameId) is { Type: ItemType.Weapon }) EndByFlag(smap, p, data, "RemoveOnUnequipWeapon");
            if ((pos & (uint)EquipPos.Armor) != 0) EndByFlag(smap, p, data, "RemoveOnUnequipArmor");
        }
        // On ammo change: SC_P_ALTER ends; the bullet check is always true in rathena (pc.cpp:12491-12493)
        if (p.Map is { } amap && data.Items.Get(it.NameId) is { Type: ItemType.Ammo })
            Status.StatusChange.End(amap, p, Skills.RebellionSc.PAlter);
        AfterLookChange(p, data, pos, LookPart.Others, lookBefore);
        if (recalc)
        {
            StatusNotify.Recalc(p, data);
            Skills.UnitSkill.CheckAllowSkill(p, data); // pc_unequipitem_sub without flag 4 (pc.cpp:12320-12321)
        }
        if (script) EquipScripts.Run(p, data, it, equip: false); // OnUnEquip script last (pc.cpp:12357-12382)
        return true;
    }

    /// <summary>StatusDatabase::removeByStatusFlag: every status with the flag ends.</summary>
    private static void EndByFlag(World.MapInstance map, Player p, GameData data, string flag)
    {
        foreach (var e in p.Sc.All.ToList())
            if (data.StatusChanges.Get(e.Type)?.Flags.Contains(flag) == true) Status.StatusChange.End(map, p, e.Type);
    }

    /// <summary>clif_arrowequip (clif.cpp:4203-4216): EFST_CLIENT_ONLY_EQUIP_ARROW, then ZC_EQUIP_ARROW with the ammo's index;
    /// after an equip also ZC_ACTION_FAILURE 3 ("ammunition equipped", clif_arrow_fail ARROWFAIL_SUCCESS).</summary>
    public static void ArrowEquip(Player p, InventoryItem ammo, bool equipped = true)
    {
        if (p.Map is { } map && p.OnMap) Status.StatusChange.Icon(map, p, Status.Efst.ClientOnlyEquipArrow, true, -1, 0, 0, 0);
        else p.Send(new ZcMsgStateChange3 { Index = (short)Status.Efst.ClientOnlyEquipArrow, Aid = (uint)p.Id, State = 1, Total = 9999, Left = 9999 });
        p.Send(new ZcEquipArrow { Index = (ushort)(ammo.Index + 2) });
        if (equipped) Skills.Ammo.ArrowFail(p, 3);
    }

    private static ZcReqWearEquipAck EquipAckPacket(InventoryItem it, ItemData d, EquipAck flag, uint pos) => new()
    {
        Index = (ushort)(it.Index + 2), WearLocation = pos,
        WItemSpriteNumber = (ushort)(flag == EquipAck.Ok && (d.Locations & EquipPos.Visible) != 0 ? d.View : 0),
        Result = (byte)flag,
    };

    /// <summary>clif_changelook after equip changes: weapon/shield, headgear, garment.</summary>
    private enum LookPart { All, Hands, Others }

    private static (int, int, int, int) AfterLookChange(Player p, GameData data, uint pos, LookPart part = LookPart.All,
        (int, int, int, int)? earlier = null)
    {
        var before = p.RefreshLook(data);
        before = earlier ?? before; // pc_unequipitem: the hands go before the ack, the headgears after it
        if (part == LookPart.Others) pos &= ~((uint)EquipPos.HandR | (uint)EquipPos.HandL | (uint)EquipPos.Shoes);
        else if (part == LookPart.Hands) pos &= (uint)EquipPos.HandR | (uint)EquipPos.HandL | (uint)EquipPos.Shoes;
        var map = p.Map;
        void Look(byte type, int val, int val2 = 0)
        {
            var pkt = new ZcSpriteChange2 { Aid = (uint)p.Id, Type = type, Val = (uint)val, Val2 = (uint)val2 };
            // a disguised player: AREA_WOS and its copy (clif.cpp:4101-4103)
            if (map is not null) Units.Disguise.SendAreaWos(map, p, p.X, p.Y, pkt, x => x.Aid = Units.Disguise.SelfId(p)); else p.Send(pkt);
        }
        // pc_equipitem / pc_unequipitem send clif_changelook(LOOK_WEAPON) for EQP_HAND_R and clif_changelook(LOOK_SHIELD)
        // for EQP_HAND_L, and clif_changelook turns LOOK_SHIELD into LOOK_WEAPON with both values (pc.cpp:12172-12197,
        // 12427-12449, clif.cpp:4096-4099): a two-handed weapon sends it twice. rAthena did so for the Six Shooter
        // (acceptance batch 18); ro_server sent it once. The values are update_look's (Player.WeaponLook / ShieldLook).
        // Ported from rathena src/map/pc.cpp:12172-12200, 12427-12452 (commit 1c33058), GPL-3.0
        if ((pos & (uint)EquipPos.HandR) != 0) Look(2, p.WeaponLook, p.ShieldLook);                   // LOOK_WEAPON
        if ((pos & (uint)EquipPos.HandL) != 0) Look(2, p.WeaponLook, p.ShieldLook);                   // LOOK_SHIELD
        if ((pos & (uint)EquipPos.Shoes) != 0) Units.PlayerLook.Send(p, data, Units.PlayerLook.LookShoes, 0); // clif_changelook(sd,LOOK_SHOES,0)
        // pc_set_costume_view (pc.cpp:12229, 12455): only the headgears and robe that changed, bottom, mid, top, robe.
        // An item over several slots sends one look (its highest slot), a costume over a normal item the costume's.
        if (part != LookPart.Hands) p.SendCostumeView(before, (type, val) => Look((byte)type, val));
        return before;
    }

}
