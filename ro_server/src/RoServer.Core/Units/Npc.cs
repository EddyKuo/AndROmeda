// NPC units on a map: script NPCs, warps and shops (rathena npc_data).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:3794-3820 npc_create_npc (defaults), 3893-3960 npc_parse_warp (JT_WARPNPC,
//    warp destination and span), 4001-4215 npc_parse_shop (item list), 4380-4460 npc_parse_script
//    (OnTouch span, view class, DEFAULT_NPC_WALK_SPEED)
//  - src/map/clif.cpp:344-388 clif_bl_type (BL_NPC, PACKETVER >= 20170726), 1040-1195
//    clif_set_unit_idle (the BL_NPC fields), 1679-1690 clif_spawn and 5028-5040
//    clif_getareachar_unit (JT_INVISIBLE units are never sent)
//
//  - src/map/npc.cpp:1003-1010 npc_is_cloaked, src/map/clif.cpp:1112-1127 (the NPC option in clif_set_unit_idle)
//  - src/map/npc.hpp:229-233 dynamicnpc (owner_char_id, last_interaction, removal_tid), npc.cpp:1011-1014 npc_is_hidden_dynamicnpc
//
// Left out: NPC status changes other than the option bits, the per-viewer cloak in the appear packet, chat rooms, size effects, the guild flag
// emblem fields and walking NPCs. The look values of player-class sprites are the ones setunitdata set (Units/ScriptUnits.cs).
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Units;

/// <summary>
/// npc_subtype for the kinds the server places so far (Barter: NPCTYPE_BARTER, made from npc/barters.yml; Tomb:
/// NPCTYPE_TOMB, the MvP tombs of Units/MvpTomb.cs).
/// </summary>
public enum NpcSubtype { Warp, Shop, Script, Barter, Tomb }

/// <summary>NPCTYPE_SHOP, NPCTYPE_CASHSHOP, NPCTYPE_ITEMSHOP, NPCTYPE_POINTSHOP, NPCTYPE_MARKETSHOP (src/map/npc.hpp) for a Shop NPC.</summary>
public enum NpcShopType { Shop, CashShop, ItemShop, PointShop, MarketShop }

/// <summary>
/// npc_item_list: one item an NPC shop sells, with its price after item_db's buy price was filled in; Qty is the
/// marketshop stock (-1 unlimited, npc.hpp npc_item_list.qty).
/// </summary>
public sealed record NpcShopItem(int ItemId, int Price, int Qty = -1, int Flag = 0);

/// <summary>What the loader knows about an NPC before it is placed (one parsed definition line).</summary>
public sealed record NpcSpawn
{
    public required NpcSubtype Subtype { get; init; }
    public required string Map { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    public int Dir { get; init; }
    /// <summary>nd->name: display name, raw bytes as written in the script.</summary>
    public required byte[] Name { get; init; }
    /// <summary>nd->exname: unique name.</summary>
    public required string ExName { get; init; }
    /// <summary>nd->class_: the sprite (JT_* or a mob id); -1 for none.</summary>
    public required int Class { get; init; }
    /// <summary>OnTouch span of scripts, trigger span of warps; -1 for none.</summary>
    public int TouchXs { get; init; } = -1;
    public int TouchYs { get; init; } = -1;
    public string? WarpMap { get; init; }
    public int WarpX { get; init; }
    public int WarpY { get; init; }
    /// <summary>The state in w2, script(DISABLED) or warp(CLOAKED): how it stands there until enablenpc and the like.</summary>
    public NpcView State { get; init; } = NpcView.Enable;
    /// <summary>warp2: hidden players also trigger it.</summary>
    public bool TriggerOnHidden { get; init; }
    public IReadOnlyList<NpcShopItem> Shop { get; init; } = [];
    /// <summary>Which kind of shop a Shop NPC is (nd->subtype); Shop for every other subtype.</summary>
    public NpcShopType ShopType { get; init; }
    /// <summary>The exname of the NPC this one duplicates (npc_parse_duplicate src_id); null for an original.</summary>
    public string? SourceExName { get; init; }
    /// <summary>The shop line said discount yes (only matters with MC_DISCOUNT / RG_COMPULSION).</summary>
    public bool Discount { get; init; }
    /// <summary>The script has an OnTouch_ / OnTouch label (script_config ontouch_event_name / ontouch2_event_name).</summary>
    public bool HasOnTouchFirst { get; init; }
    public bool HasOnTouch { get; init; }
    /// <summary>The script has an OnTouchNPC label (script_config ontouchnpc_event_name): a monster walked into the area.</summary>
    public bool HasOnTouchNpc { get; init; }
    /// <summary>Where it was defined, for logs.</summary>
    public string Source { get; init; } = "";
    /// <summary>The barter_db entry of a Barter NPC (nd->u.barter.extended is its Extended); null for every other subtype.</summary>
    public Data.Barter? Barter { get; init; }
}

public sealed class Npc : Unit
{
    /// <summary>JT_WARPNPC (npc.hpp:250, value 45).</summary>
    public const int WarpClass = 45;
    /// <summary>JT_INVISIBLE (npc.hpp:1583): never shown.</summary>
    public const int InvisibleClass = 32767;
    /// <summary>JT_FAKENPC: floating NPCs.</summary>
    public const int FakeClass = -1;
    /// <summary>DEFAULT_NPC_WALK_SPEED (src/common/mmo.hpp:94).</summary>
    public const int DefaultSpeed = 200;
    private const int NameLength = 24; // NAME_LENGTH

    public Npc(NpcSpawn spawn, int id)
    {
        Spawn = spawn;
        Id = id;
        X = spawn.X;
        Y = spawn.Y;
        Dir = (Dir)(byte)spawn.Dir; // nd->ud.dir = (uint8)dir, not clamped: the guild flags face 8 (npc.cpp:4230)
        Speed = DefaultSpeed;
        // npc_enable_target(*nd, 0, nd->state) of npc_parse_warp, npc_parse_script and npc_parse_duplicate; nobody sees it yet
        IsInvisible = spawn.State == NpcView.Disable;
        Option = spawn.State switch
        {
            NpcView.Disable or NpcView.HideOn => OptionHide,
            NpcView.CloakOn => OptionCloak,
            _ => 0,
        };
    }

    public NpcSpawn Spawn { get; }
    public NpcSubtype Subtype => Spawn.Subtype;
    public int Class => ClassOverride ?? Spawn.Class;
    /// <summary>npc_setclass (setunitdata UNPC_CLASS); null keeps the spawn line's class.</summary>
    public int? ClassOverride { get; internal set; }

    /// <summary>
    /// nd->vd look values a script set (setunitdata UNPC_HAIRSTYLE... clif_changelook), keyed by look_type
    /// (LOOK_HAIR 1, LOOK_WEAPON 2, LOOK_HEAD_BOTTOM 3, LOOK_HEAD_TOP 4, LOOK_HEAD_MID 5, LOOK_HAIR_COLOR 6,
    /// LOOK_CLOTHES_COLOR 7, LOOK_SHIELD 8, LOOK_ROBE 12, LOOK_BODY2 13).
    /// Concurrent because getunitdata may read it from another actor (review I1; a stale value is acceptable there).
    /// </summary>
    internal System.Collections.Concurrent.ConcurrentDictionary<int, int> Look { get; } = new();
    /// <summary>nd->vd.sex (setunitdata UNPC_SEX).</summary>
    public int Sex { get; internal set; }
    /// <summary>nd->vd.dead_sit (setunitdata UNPC_DEADSIT).</summary>
    public int DeadSit { get; internal set; }
    /// <summary>nd->level and nd->stat_point (npcskill, setunitdata UNPC_LEVEL / UNPC_PLUSALLSTAT).</summary>
    public int NpcLevel { get; internal set; }
    public int StatPoint { get; internal set; }
    /// <summary>nd->status after status_calc_npc (null until npcskill or setunitdata needs it).</summary>
    public Data.StatusData? NpcStatus { get; internal set; }

    public int LookOf(int type) => Look.GetValueOrDefault(type);
    /// <summary>nd->status.hp (setunitdata UNPC_HP).</summary>
    public int NpcHp { get; internal set; }
    /// <summary>nd->progressbar: progressbar_npc's end tick (0: none) and color.</summary>
    public long ProgressTimeout { get; internal set; }
    public int ProgressColor { get; internal set; }
    public string ExName => Spawn.ExName;
    public override string DisplayName => Encoding.Latin1.GetString(Name);
    /// <summary>nd->u.shop.shop_item: the spawn line's items, with the prices npcshopupdate changed.</summary>
    public IReadOnlyList<NpcShopItem> Shop => _shop ?? Spawn.Shop;
    private NpcShopItem[]? _shop;

    /// <summary>
    /// s_npc_barter_item.stock while the server runs, by item Index: only items with a limited stock (Economy/NpcBarter.cs
    /// changes it under a lock on the NPC and writes it to table barter).
    /// </summary>
    internal Dictionary<int, uint> BarterStock { get; } = [];

    /// <summary>The stock left of the barter item at index (0 when the item has no limit).</summary>
    public uint BarterStockOf(int index)
    {
        lock (this) return BarterStock.GetValueOrDefault(index);
    }

    /// <summary>npcshopdelitem: the items left in the shop.</summary>
    internal void SetShop(IReadOnlyList<NpcShopItem> items) => _shop = items.ToArray();

    /// <summary>npc_market_checkall_sub: the i-th shop item as table market has it.</summary>
    internal void SetShopEntry(int i, NpcShopItem item)
    {
        var copy = (NpcShopItem[])(_shop ?? Spawn.Shop.ToArray()).Clone();
        copy[i] = item;
        _shop = copy;
    }

    /// <summary>npcshopupdate: the price of the i-th shop item.</summary>
    internal void SetShopPrice(int i, int price, int? qty = null)
    {
        var copy = (NpcShopItem[])(_shop ?? Spawn.Shop.ToArray()).Clone();
        copy[i] = copy[i] with { Price = price, Qty = qty ?? copy[i].Qty };
        _shop = copy; // readers keep the list they took
    }
    /// <summary>nd->name: the spawn line's name until setnpcdisplay changes it (npc_setdisplayname).</summary>
    public byte[] Name => NameOverride ?? Spawn.Name;
    internal byte[]? NameOverride { get; set; }
    /// <summary>nd->size (setnpcdisplay): SZ_SMALL 0, SZ_MEDIUM 1, SZ_BIG 2.</summary>
    public int Size { get; internal set; }
    /// <summary>The map it stands on, also while the map is not loaded yet.</summary>
    public string MapName => Spawn.Map;

    /// <summary>clif_spawn / clif_getareachar_unit skip JT_INVISIBLE and units without view data.</summary>
    public bool Visible => Class >= 0 && Class != InvisibleClass;

    /// <summary>OPTION_HIDE, OPTION_CLOAK (src/map/status.hpp:3027-3028).</summary>

    /// <summary>nd->is_invisible: disabled (disablenpc); not sent to clients, no events, no OnTouch.</summary>
    public bool IsInvisible { get; internal set; }
    /// <summary>
    /// When movenpc last put the NPC into another map block while its map was not loaded (a count shared with
    /// LoadedBlockSeq, 0 for never): rathena has every map loaded, so map_moveblock files it at the head of the new block
    /// at once; MapInstance.PlaceNpcs files the NPCs in the order they entered their blocks once the map loads.
    /// </summary>
    internal long UnloadedBlockMove;
    /// <summary>When the NPC was registered (NpcRegistry.Add), on the same count: rathena's map_addblock as it is parsed.</summary>
    internal long LoadedBlockSeq;
    private static long _blockEvents;
    internal static long NextBlockEvent() => Interlocked.Increment(ref _blockEvents);

    /// <summary>nd->sc.option: OPTION_HIDE / OPTION_CLOAK set by hideonnpc / cloakonnpc.</summary>
    public int Option { get; internal set; }

    /// <summary>
    /// sd->cloaked_npc, kept on the NPC: account id -> the Player.CloakSession the entry was made under, for the players
    /// who see the cloak the other way round from Option. An entry of an older session is not in the player's list (a
    /// relog or a map change cleared it). Written only on the NPC's map actor (or under lock(nd) while unplaced); read
    /// from any actor (Unit.IsNpcCloaked), so a concurrent dictionary.
    /// </summary>
    internal System.Collections.Concurrent.ConcurrentDictionary<int, long> CloakToggled { get; } = new();

    /// <summary>
    /// The NPC is in sd->cloaked_npc of this player (std::find, npc.cpp:1006, 1051). An entry of an older session goes
    /// here (code review round 4, R4-3): only that exact (account, session) pair is removed, so a reader on another
    /// actor cannot drop an entry the NPC's map actor has just written for the current session.
    /// </summary>
    internal bool CloakListed(Player p)
    {
        if (!CloakToggled.TryGetValue(p.AccountId, out var session)) return false;
        if (session == p.CloakSession) return true;
        CloakToggled.TryRemove(KeyValuePair.Create(p.AccountId, session));
        return false;
    }

    /// <summary>sd->cloaked_npc.push_back / erase (npc.cpp:1053-1056) for this player's current list.</summary>
    internal void SetCloakListed(Player p, bool listed)
    {
        if (listed) CloakToggled[p.AccountId] = p.CloakSession;
        else CloakToggled.TryRemove(p.AccountId, out _);
    }

    /// <summary>npc_is_cloaked for one player (npc.cpp:1003-1009).</summary>
    public bool IsCloakedFor(Player p) => ((Option & OptionCloak) != 0) != CloakListed(p);

    /// <summary>nd-&gt;u.tomb of an NPCTYPE_TOMB NPC (Units/MvpTomb.cs); null for every other NPC.</summary>
    public MvpTomb.TombData? Tomb { get; internal set; }

    /// <summary>nd->u.scr.guild_id (flagemblem): the guild whose emblem the NPC shows, 0 for none.</summary>
    public int GuildId { get; internal set; }

    /// <summary>status_get_emblem_id for the NPC: the guild's emblem_id (GuildService keeps it current, guild_flags).</summary>
    public int GuildEmblemId { get; internal set; }

    /// <summary>nd->touching_id: the player OnTouch_ runs for.</summary>
    public int TouchingId { get; internal set; }

    /// <summary>
    /// nd-&gt;dynamicnpc.owner_char_id: the character a dynamic NPC was made for (duplicate_dynamic, npc_duplicate_npc_for_player);
    /// 0 for every other NPC. Only the owner sees and uses it (npc_is_hidden_dynamicnpc); monsters skip owned NPCs
    /// (npc.cpp:2009-2011). Cleared when the owner logs out, before the NPC is unloaded (unit.cpp:3999-4000).
    /// </summary>
    public int OwnerCharId { get; internal set; }

    private long _lastInteraction;
    /// <summary>nd-&gt;dynamicnpc.last_interaction: the last click, dialog step, close or end on a dynamic NPC.</summary>
    public long LastInteraction { get => Interlocked.Read(ref _lastInteraction); internal set => Interlocked.Exchange(ref _lastInteraction, value); }

    /// <summary>nd-&gt;dynamicnpc.removal_tid: the timer that removes a dynamic NPC, on its map's actor.</summary>
    internal World.TimerHandle? RemovalTimer { get; set; }

    // Ported from rathena src/map/npc.cpp:1011-1014 (commit 1c33058), GPL-3.0
    /// <summary>npc_is_hidden_dynamicnpc: a dynamic NPC of another character.</summary>
    public bool HiddenFor(Player tsd) => OwnerCharId != 0 && OwnerCharId != tsd.CharId;

    public bool HasArea => Spawn.TouchXs >= 0 && Spawn.TouchYs >= 0;

    /// <summary>Whether (x, y) is inside the OnTouch / warp span.</summary>
    public bool InArea(int x, int y) => HasArea
        && x >= X - Spawn.TouchXs && x <= X + Spawn.TouchXs && y >= Y - Spawn.TouchYs && y <= Y + Spawn.TouchYs;

    /// <summary>clif_bl_type for BL_NPC (PACKETVER &gt;= 20170726): a mob sprite is 0xC, everything else 0x6.</summary>
    public static byte ObjectType(int cls, Data.MobDb? mobs) => mobs?.Get(cls) is not null ? (byte)0xC : (byte)0x6;

    internal Data.MobDb? Mobs { get; set; }
    internal Data.JobDb? Jobs { get; set; }

    public override IPacket AppearPacket(long now, bool spawned) => Appearance(Option, now);

    /// <summary>
    /// clif_set_unit_idle with tbl a player: whoever has the NPC in sd-&gt;cloaked_npc is sent the cloak the other way
    /// round. Without it somebody uncloaked by cloakoffnpcself out of sight came into view cloaked all the same.
    /// </summary>
    // Ported from rathena src/map/clif.cpp:1112-1127 (commit 1c33058), GPL-3.0
    public override IPacket AppearPacketFor(Player viewer, long now, bool spawned) =>
        Appearance(DeadSit == 0 && CloakListed(viewer) ? Option ^ OptionCloak : Option, now);

    private IPacket Appearance(int option, long now)
    {
        var name = Name.Length >= NameLength ? Name[..(NameLength - 1)] : Name;
        // clif_spawn and clif_getareachar_unit send ZC_NOTIFY_STANDENTRY for an NPC that is not dead/sitting
        var i = new ZcNotifyStandentry
        {
            Objecttype = ObjectType(Class, Mobs),
            Aid = (uint)Id,
            Gid = 0,
            Speed = (short)Speed,
            Job = (short)Class,
            Head = (ushort)LookOf(1), // vd->look[LOOK_HAIR]
            Weapon = (uint)LookOf(2),
            Accessory = (ushort)LookOf(3),
            Shield = (uint)LookOf(8),
            Accessory2 = (ushort)LookOf(4),
            Accessory3 = (ushort)LookOf(5),
            Headpalette = (short)LookOf(6),
            Bodypalette = (short)LookOf(7),
            Robe = (ushort)LookOf(12),
            Body = (ushort)LookOf(13),
            Sex = (byte)Sex,
            Guid = (uint)GuildId, // status_get_guild_id: nd->u.scr.guild_id
            GEmblemVer = (short)GuildEmblemId, // status_get_emblem_id
            PosDir = new Pos((ushort)X, (ushort)Y, (byte)Dir),
            XSize = 0,
            YSize = 0,
            State = (byte)DeadSit, // vd->dead_sit
            EffectState = option, // sc->option
            Clevel = (short)NpcLevel, // nd->level
            MaxHp = -1,
            Hp = -1,
            IsBoss = 0,
            UnitName = name,
        };
        if (!IsWalking) return i;
        // clif_move (clif.cpp:2065-2110) and clif_getareachar_unit with ud->walktimer set: clif_set_unit_walking, as for any other unit.
        // Else nobody sees unitwalk and npcwalkto: the NPC stands where it set out, or where it came into sight, for good.
        return new ZcNotifyMoveentry
        {
            Objecttype = Jobs?.Get(Class) is null ? i.Objecttype : (byte)0, // clif_bl_type: with the sprite of a player
            Aid = i.Aid, Gid = i.Gid, Speed = i.Speed, EffectState = Option, Job = i.Job, Head = i.Head,
            Weapon = i.Weapon, Shield = i.Shield, Accessory = i.Accessory, MoveStartTime = (uint)now, Accessory2 = i.Accessory2,
            Accessory3 = i.Accessory3, Headpalette = i.Headpalette, Bodypalette = i.Bodypalette, Robe = i.Robe, Body = i.Body, Sex = i.Sex,
            Guid = i.Guid, GEmblemVer = i.GEmblemVer, MoveData = new Pos2((ushort)X, (ushort)Y, (ushort)ToX, (ushort)ToY, 8, 8),
            Clevel = i.Clevel, MaxHp = i.MaxHp, Hp = i.Hp, IsBoss = i.IsBoss, UnitName = i.UnitName,
        };
    }
}
