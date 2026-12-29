// item_db (upstream/rathena/db/item_db.yml and its imports; field meanings in
// upstream/rathena/doc/item_db.txt, parsing in upstream/rathena/src/map/itemdb.cpp
// ItemDatabase::parseBodyNode). Only the fields the server uses so far.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>rAthena item_types (upstream/rathena/src/common/mmo.hpp:223-238).</summary>
public enum ItemType : byte
{
    Healing = 0, Unknown = 1, Usable = 2, Etc = 3, Armor = 4, Weapon = 5, Card = 6, PetEgg = 7, PetArmor = 8,
    Unknown2 = 9, Ammo = 10, DelayConsume = 11, ShadowGear = 12, Cash = 18,
}

/// <summary>rAthena equip_pos bits (upstream/rathena/src/common/mmo.hpp:336-362).</summary>
[Flags]
public enum EquipPos : uint
{
    None = 0,
    HeadLow = 0x000001, HandR = 0x000002, Garment = 0x000004, AccR = 0x000008, Armor = 0x000010, HandL = 0x000020,
    Shoes = 0x000040, AccL = 0x000080, HeadTop = 0x000100, HeadMid = 0x000200,
    CostumeHeadTop = 0x000400, CostumeHeadMid = 0x000800, CostumeHeadLow = 0x001000, CostumeGarment = 0x002000,
    Ammo = 0x008000, ShadowArmor = 0x010000, ShadowWeapon = 0x020000, ShadowShield = 0x040000, ShadowShoes = 0x080000,
    ShadowAccR = 0x100000, ShadowAccL = 0x200000,
    Arms = HandR | HandL, AccRL = AccR | AccL, ShadowAccRL = ShadowAccR | ShadowAccL,
    /// <summary>EQP_VISIBLE: slots whose look is drawn on the character.</summary>
    Visible = HeadLow | HeadMid | HeadTop | Garment | CostumeHeadTop | CostumeHeadMid | CostumeHeadLow | CostumeGarment,
}

/// <summary>item_db Trade restrictions (rathena item_data flag.trade_restriction, itemdb.cpp:918-1010).</summary>
[Flags]
public enum ItemTrade : ushort
{
    None = 0, NoDrop = 1, NoTrade = 2, TradePartner = 4, NoSell = 8, NoCart = 16, NoStorage = 32, NoGuildStorage = 64,
    NoMail = 128, NoAuction = 256,
}

public sealed class ItemData
{
    public int Id { get; init; }
    public string AegisName { get; init; } = "";
    public string Name { get; init; } = "";
    public ItemType Type { get; init; } = ItemType.Etc;
    public string? SubType { get; init; }
    public int Buy { get; init; }
    public int Sell { get; init; }
    public int Weight { get; init; }
    public int Attack { get; init; }
    public int MagicAttack { get; init; }
    public int Defense { get; init; }
    public int Range { get; init; }
    public int Slots { get; init; }
    public EquipPos Locations { get; init; }
    public int WeaponLevel { get; init; }
    public int ArmorLevel { get; init; }
    /// <summary>SEX_FEMALE 0, SEX_MALE 1, SEX_BOTH 2 (item_db Gender).</summary>
    public int Gender { get; init; } = 2;
    public int EquipLevelMin { get; init; }
    public int EquipLevelMax { get; init; }
    /// <summary>Jobs: the job flags in file order (resolved to class_base by InventoryOps); null = every job.</summary>
    public IReadOnlyList<(string Name, bool On)>? Jobs { get; init; }
    /// <summary>Classes: item->class_upper (ITEMJ_* bits, itemdb.hpp); default ITEMJ_ALL (RENEWAL 0x7F).</summary>
    public int ClassUpper { get; init; } = ItemJAll;
    public const int ItemJNormal = 0x01, ItemJUpper = 0x02, ItemJBaby = 0x04, ItemJThird = 0x08, ItemJThirdUpper = 0x10,
        ItemJThirdBaby = 0x20, ItemJFourth = 0x40, ItemJAll = 0x7F;
    public bool Refineable { get; init; }
    /// <summary>Gradable: the enchant grade window accepts the item (itemdb.cpp:584-594, flag.gradable).</summary>
    public bool Gradable { get; init; }
    /// <summary>View: item->look, the headgear / garment sprite (and a shield's type for ST_SHIELD).</summary>
    public int View { get; internal set; }
    /// <summary>AliasName: item->view_id, the id of the item whose sprite the client draws for a weapon or shield (itemdb.cpp:608-625); 0 = none.</summary>
    public int ViewId { get; internal set; }
    internal string? AliasName { get; init; }
    public bool BindOnEquip { get; init; }
    public string? Script { get; init; }
    public string? EquipScript { get; init; }
    public string? UnEquipScript { get; init; }
    /// <summary>Flags.BuyingStore: the item may be bought through a buying store (itemdb.cpp:630-643).</summary>
    public bool BuyingStore { get; init; }
    /// <summary>Flags.Container: item->flag.group, a box that hands out an item group (itemdb.cpp:658-669); pc_isUseitem
    /// checks weight and free slots before one is opened (pc.cpp:6392-6415).</summary>
    public bool Container { get; init; }
    /// <summary>Flags.NoConsume: using the item never takes it (DELAYCONSUME_NOCONSUME, itemdb.cpp:712-726).</summary>
    public bool NoConsume { get; init; }
    /// <summary>Delay.Duration / Delay.Status: item->delay, the time before the item may be used again, kept by the status
    /// when one is named (itemdb.cpp:762-801; pc_itemcd_check).</summary>
    public int DelayMs { get; init; }
    public string? DelayStatus { get; init; }
    /// <summary>NoUse.Sitting / NoUse.Override: item->item_usage, not while sitting below that group level (itemdb.cpp:880-907).</summary>
    public bool NoUseSitting { get; init; }
    public int NoUseOverride { get; init; } = 100;
    /// <summary>Flags.DeadBranch: item->flag.dead_branch, refused on MF_NOBRANCH maps (itemdb.cpp:645-656).</summary>
    public bool DeadBranch { get; init; }
    /// <summary>flag.delay_consume > 0 (DELAYCONSUME_TEMP or DELAYCONSUME_NOCONSUME): using the item does not take it at once.</summary>
    public bool IsDelayConsume => Type == ItemType.DelayConsume || NoConsume;
    /// <summary>Flags.DropAnnounce: item->flag.broadcast, the special item announcement (itemdb.cpp:700-710, Items/SpecialItemBroadcast.cs).</summary>
    public bool DropAnnounce { get; init; }
    /// <summary>Flags.UniqueId: item->flag.guid, each one gets a unique id; dropped for a non-stackable item (itemdb.cpp:671-686).</summary>
    public bool UniqueId { get; init; }
    /// <summary>Trade restrictions and the group level that ignores them (Trade.Override, default 100).</summary>
    public ItemTrade Trade { get; init; }
    public int TradeOverride { get; init; } = 100;
    /// <summary>Stack.Amount: the most of the item one stack holds (item_data stack.amount, 0 = MAX_AMOUNT; itemdb.cpp Stack node).</summary>
    public int StackAmount { get; init; }
    /// <summary>Stack.Inventory / Cart / Storage / GuildStorage: where StackAmount applies (item_data stack.inventory and the
    /// rest, itemdb.cpp:823-869; all default false in code, whatever the item_db.yml comment says).</summary>
    public bool StackInventory { get; init; }
    public bool StackCart { get; init; }
    public bool StackStorage { get; init; }
    public bool StackGuildStorage { get; init; }

    /// <summary>
    /// item->type as rathena has it after loading: a DelayConsume item becomes IT_USABLE with
    /// DELAYCONSUME_TEMP (itemdb.cpp:1121-1124, ItemDatabase::loadingFinished). ro_server keeps Type =
    /// DelayConsume for its own checks; every packet that carries item->type (itemdb_type, inventory_data->type)
    /// sends this.
    /// </summary>
    public ItemType LoadedType => Type == ItemType.DelayConsume ? ItemType.Usable : Type;

    /// <summary>Type the client is told (clif.cpp:108-117 itemtype(): shadow gear and eggs are shown as equipment).</summary>
    public ItemType ClientType => LoadedType switch
    {
        ItemType.ShadowGear => (Locations & EquipPos.ShadowWeapon) != 0 ? ItemType.Weapon : ItemType.Armor,
        ItemType.PetEgg => ItemType.Armor,
        var t => t,
    };

    /// <summary>itemdb_isequip2: goes to the equipment tab.</summary>
    public bool IsEquip => Type is ItemType.Weapon or ItemType.Armor or ItemType.Ammo or ItemType.ShadowGear;
}

public sealed class ItemDb
{
    private readonly Dictionary<int, ItemData> _byId = new();
    private readonly Dictionary<string, ItemData> _byAegis = new(StringComparer.OrdinalIgnoreCase);

    public int Count => _byId.Count;
    public IEnumerable<ItemData> All => _byId.Values;
    /// <summary>item_combos.yml (itemdb_combo), read after the items.</summary>
    public ItemComboDb Combos { get; private set; } = ItemComboDb.Empty;
    public ItemData? Get(int id) => _byId.GetValueOrDefault(id);
    public ItemData? Get(string aegisName) => _byAegis.GetValueOrDefault(aegisName);
    private readonly Dictionary<string, ItemData> _byName = new(StringComparer.OrdinalIgnoreCase);

    // Ported from rathena src/map/itemdb.cpp:1262-1275 ItemDatabase::searchname and 115-132 (the nameToItemDataMap
    // of the reader) (commit 1c33058), GPL-3.0
    /// <summary>itemdb_searchname: by AegisName, else by English Name (case ignored).</summary>
    public ItemData? SearchName(string name) => _byAegis.GetValueOrDefault(name) ?? _byName.GetValueOrDefault(name);

    // Location names as script constants "EQP_" + name (itemdb.cpp:453; script_constants.hpp:887-918).
    private static readonly Dictionary<string, EquipPos> LocationNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Head_Low"] = EquipPos.HeadLow, ["Head_Mid"] = EquipPos.HeadMid, ["Head_Top"] = EquipPos.HeadTop,
        ["Right_Hand"] = EquipPos.HandR, ["Left_Hand"] = EquipPos.HandL, ["Both_Hand"] = EquipPos.Arms,
        ["Hand_R"] = EquipPos.HandR, ["Hand_L"] = EquipPos.HandL, ["Arms"] = EquipPos.Arms,
        ["Armor"] = EquipPos.Armor, ["Shoes"] = EquipPos.Shoes, ["Garment"] = EquipPos.Garment,
        ["Right_Accessory"] = EquipPos.AccR, ["Left_Accessory"] = EquipPos.AccL, ["Both_Accessory"] = EquipPos.AccRL,
        ["Acc_R"] = EquipPos.AccR, ["Acc_L"] = EquipPos.AccL, ["Acc_RL"] = EquipPos.AccRL,
        ["Costume_Head_Top"] = EquipPos.CostumeHeadTop, ["Costume_Head_Mid"] = EquipPos.CostumeHeadMid,
        ["Costume_Head_Low"] = EquipPos.CostumeHeadLow, ["Costume_Garment"] = EquipPos.CostumeGarment,
        ["Ammo"] = EquipPos.Ammo,
        ["Shadow_Armor"] = EquipPos.ShadowArmor, ["Shadow_Weapon"] = EquipPos.ShadowWeapon, ["Shadow_Shield"] = EquipPos.ShadowShield,
        ["Shadow_Shoes"] = EquipPos.ShadowShoes, ["Shadow_Right_Accessory"] = EquipPos.ShadowAccR,
        ["Shadow_Left_Accessory"] = EquipPos.ShadowAccL, ["Shadow_Acc_R"] = EquipPos.ShadowAccR, ["Shadow_Acc_L"] = EquipPos.ShadowAccL,
        ["Shadow_Acc_RL"] = EquipPos.ShadowAccRL,
    };

    public static ItemDb Load(RathenaPaths paths)
    {
        var db = new ItemDb();
        foreach (var node in Bodies(paths, "db/item_db.yml", "ITEM_DB"))
            db.Add(node);
        db.Finish();
        db.Combos = ItemComboDb.Load(paths, db);
        return db;
    }

    // Ported from rathena src/map/itemdb.cpp:608-625 (AliasName) and 1195-1199 (ItemDatabase::loadingFinished) (commit
    // 1c33058), GPL-3.0
    /// <summary>
    /// After every file: AliasName to the aliased item's id (item->view_id; an unknown name leaves it 0, rAthena warns), and
    /// a shield without a View gets 1 ("Defaulting to Guard"), so ST_SHIELD and status.shield see it.
    /// </summary>
    private void Finish()
    {
        foreach (var item in _byId.Values)
        {
            item.ViewId = item.AliasName is { } alias && _byAegis.GetValueOrDefault(alias) is { } aliased ? aliased.Id : 0;
            if (item.Type == ItemType.Armor && (item.Locations & EquipPos.HandL) != 0 && item.View == 0) item.View = 1;
        }
    }

    // Follows rathena src/map/itemdb.cpp:202-238 and 1184-1193 (ItemDatabase::parseBodyNode, loadingFinished) (commit
    // 1c33058)
    /// <summary>
    /// A price that is not given comes from the one that is: buying costs twice what selling brings. The last entry that
    /// names a price decides, so an import with only Buy moves Sell along. What would make money by buying at a discount and
    /// selling overcharged sells for 1 zeny. An import that names neither keeps both (rAthena forgets there a Sell that was
    /// derived from Buy; that is not followed).
    /// </summary>
    private static (int Buy, int Sell) Prices(YamlMappingNode n, ItemData? old)
    {
        var (buy, sell) = (Int(n, "Buy", old?.Buy ?? 0), Int(n, "Sell", old?.Sell ?? 0));
        if (Has(n, "Sell") && !Has(n, "Buy")) buy = (int)Math.Min(int.MaxValue, sell * 2L);
        else if (Has(n, "Buy") && !Has(n, "Sell")) sell = buy / 2;
        return (buy, buy / 124.0 < sell / 75.0 ? 1 : sell);
    }

    private void Add(YamlMappingNode n)
    {
        var id = Int(n, "Id");
        if (id <= 0) return;
        var old = _byId.GetValueOrDefault(id);
        // An entry for an existing id only replaces the fields it lists (rAthena behaviour).
        var type = Str(n, "Type") is { } t && Enum.TryParse<ItemType>(t, true, out var parsed) ? parsed : old?.Type ?? ItemType.Etc;
        var locations = old?.Locations ?? EquipPos.None;
        if (Has(n, "Locations"))
        {
            locations = EquipPos.None;
            foreach (var (name, on) in Flags(n, "Locations"))
                if (on && LocationNames.TryGetValue(name, out var pos)) locations |= pos;
        }
        var (buy, sell) = Prices(n, old);
        var item = new ItemData
        {
            Id = id,
            AegisName = Str(n, "AegisName") ?? old?.AegisName ?? "",
            Name = Str(n, "Name") ?? old?.Name ?? "",
            Type = type,
            SubType = Str(n, "SubType") ?? old?.SubType,
            Buy = buy,
            Sell = sell,
            Weight = Int(n, "Weight", old?.Weight ?? 0),
            Attack = Int(n, "Attack", old?.Attack ?? 0),
            MagicAttack = Int(n, "MagicAttack", old?.MagicAttack ?? 0),
            Defense = Int(n, "Defense", old?.Defense ?? 0),
            Range = Int(n, "Range", old?.Range ?? 0),
            Slots = Int(n, "Slots", old?.Slots ?? 0),
            Locations = locations,
            WeaponLevel = Int(n, "WeaponLevel", old?.WeaponLevel ?? (type == ItemType.Weapon ? 1 : 0)),
            ArmorLevel = Int(n, "ArmorLevel", old?.ArmorLevel ?? (type == ItemType.Armor ? 1 : 0)),
            Gender = Str(n, "Gender") switch { "Female" => 0, "Male" => 1, "Both" => 2, _ => old?.Gender ?? 2 },
            EquipLevelMin = Int(n, "EquipLevelMin", old?.EquipLevelMin ?? 0),
            EquipLevelMax = Int(n, "EquipLevelMax", old?.EquipLevelMax ?? 0),
            Jobs = Has(n, "Jobs") ? JobFlags(n) : old?.Jobs,
            ClassUpper = Has(n, "Classes") ? ClassFlags(n, old?.ClassUpper ?? 0) : old?.ClassUpper ?? ItemData.ItemJAll,
            Refineable = Bool(n, "Refineable", old?.Refineable ?? false),
            Gradable = Bool(n, "Gradable", old?.Gradable ?? false),
            View = Int(n, "View", old?.View ?? 0),
            AliasName = Str(n, "AliasName") ?? old?.AliasName,
            BindOnEquip = Bool(n, "BindOnEquip", old?.BindOnEquip ?? false),
            Script = Str(n, "Script") ?? old?.Script,
            // EquipScript / UnEquipScript (itemdb.cpp:1077-1110); ro_server read OnEquip_Script / OnUnequip_Script, keys no
            // item_db has, so no equip or unequip script ever ran (look59)
            EquipScript = Str(n, "EquipScript") ?? old?.EquipScript,
            UnEquipScript = Str(n, "UnEquipScript") ?? old?.UnEquipScript,
            BuyingStore = Map(n, "Flags") is { } flags ? Bool(flags, "BuyingStore", old?.BuyingStore ?? false) : old?.BuyingStore ?? false,
            Container = Map(n, "Flags") is { } fl3 ? Bool(fl3, "Container", old?.Container ?? false) : old?.Container ?? false,
            NoConsume = Map(n, "Flags") is { } fl2 ? Bool(fl2, "NoConsume", old?.NoConsume ?? false) : old?.NoConsume ?? false,
            DeadBranch = Map(n, "Flags") is { } fl6 ? Bool(fl6, "DeadBranch", old?.DeadBranch ?? false) : old?.DeadBranch ?? false,
            DelayMs = Map(n, "Delay") is { } dl1 ? Int(dl1, "Duration", old?.DelayMs ?? 0) : old?.DelayMs ?? 0,
            DelayStatus = Map(n, "Delay") is { } dl2 ? Str(dl2, "Status") ?? old?.DelayStatus : old?.DelayStatus,
            NoUseSitting = Map(n, "NoUse") is { } nu1 ? Bool(nu1, "Sitting", old?.NoUseSitting ?? false) : old?.NoUseSitting ?? false,
            NoUseOverride = Map(n, "NoUse") is { } nu2 ? Int(nu2, "Override", old?.NoUseOverride ?? 100) : old?.NoUseOverride ?? 100,
            DropAnnounce = Map(n, "Flags") is { } fl4 ? Bool(fl4, "DropAnnounce", old?.DropAnnounce ?? false) : old?.DropAnnounce ?? false,
            UniqueId = Map(n, "Flags") is { } fl5 ? Bool(fl5, "UniqueId", old?.UniqueId ?? false) : old?.UniqueId ?? false,
            Trade = Has(n, "Trade") ? TradeFlags(n) : old?.Trade ?? ItemTrade.None,
            TradeOverride = Map(n, "Trade") is { } trade ? Int(trade, "Override", old?.TradeOverride ?? 100) : old?.TradeOverride ?? 100,
            // Ported from rathena src/map/itemdb.cpp:803-877 (commit 1c33058), GPL-3.0: a non-stackable item gets amount 0
            StackAmount = Map(n, "Stack") is { } stack
                ? (Has(stack, "Amount") && !IsStackableType(type) ? 0 : Int(stack, "Amount", old?.StackAmount ?? 0))
                : old?.StackAmount ?? 0,
            StackInventory = Map(n, "Stack") is { } s1 ? Bool(s1, "Inventory", old?.StackInventory ?? false) : old?.StackInventory ?? false,
            StackCart = Map(n, "Stack") is { } s2 ? Bool(s2, "Cart", old?.StackCart ?? false) : old?.StackCart ?? false,
            StackStorage = Map(n, "Stack") is { } s3 ? Bool(s3, "Storage", old?.StackStorage ?? false) : old?.StackStorage ?? false,
            StackGuildStorage = Map(n, "Stack") is { } s4 ? Bool(s4, "GuildStorage", old?.StackGuildStorage ?? false) : old?.StackGuildStorage ?? false,
        };
        if (old is not null) _byAegis.Remove(old.AegisName);
        if (old is not null && _byName.TryGetValue(old.Name, out var named) && named == old) _byName.Remove(old.Name);
        _byId[id] = item;
        if (item.AegisName.Length > 0) _byAegis[item.AegisName] = item;
        if (item.Name.Length > 0) _byName[item.Name] = item;
    }

    /// <summary>itemdb_isstackable2 by type (itemdb.cpp:3270; the same list as InventoryOps.IsStackable).</summary>
    private static bool IsStackableType(ItemType t) =>
        t is not (ItemType.Weapon or ItemType.Armor or ItemType.PetEgg or ItemType.PetArmor or ItemType.ShadowGear);

    // Ported from rathena src/map/itemdb.cpp:330-372 (commit 1c33058), GPL-3.0: "All" first, then the others in order
    private static (string, bool)[] JobFlags(YamlMappingNode n)
    {
        var all = Flags(n, "Jobs").ToList();
        return [.. all.Where(f => f.Name == "All"), .. all.Where(f => f.Name != "All")];
    }

    // Ported from rathena src/map/itemdb.cpp:376-421 (commit 1c33058), GPL-3.0
    private static int ClassFlags(YamlMappingNode n, int start)
    {
        var upper = start;
        var all = Flags(n, "Classes").ToList();
        foreach (var (_, on) in all.Where(f => f.Name == "All"))
            upper = on ? upper | ItemData.ItemJAll : upper & ~ItemData.ItemJAll;
        foreach (var (name, on) in all.Where(f => f.Name != "All"))
        {
            int? bit = name.ToUpperInvariant() switch
            {
                "NORMAL" => ItemData.ItemJNormal, "UPPER" => ItemData.ItemJUpper, "BABY" => ItemData.ItemJBaby,
                "THIRD" => ItemData.ItemJThird, "THIRD_UPPER" => ItemData.ItemJThirdUpper, "THIRD_BABY" => ItemData.ItemJThirdBaby,
                "FOURTH" => ItemData.ItemJFourth, "ALL_UPPER" => ItemData.ItemJUpper | ItemData.ItemJThirdUpper | ItemData.ItemJFourth,
                "ALL_BABY" => ItemData.ItemJBaby | ItemData.ItemJThirdBaby,
                "ALL_THIRD" => ItemData.ItemJThird | ItemData.ItemJThirdUpper | ItemData.ItemJThirdBaby, _ => null,
            };
            if (bit is null) { upper |= ItemData.ItemJAll; break; } // "Invalid class upper %s, defaulting to All."
            upper = on ? upper | bit.Value : upper & ~bit.Value;
        }
        return upper;
    }

    private static ItemTrade TradeFlags(YamlMappingNode n)
    {
        var t = ItemTrade.None;
        foreach (var (name, on) in Flags(n, "Trade"))
            if (on && name != "Override" && Enum.TryParse<ItemTrade>(name, out var f)) t |= f;
        return t;
    }
}
