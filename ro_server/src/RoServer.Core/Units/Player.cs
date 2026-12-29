// A logged-in character on the map server (rathena map_session_data).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Protocol;
using System.Text;

namespace RoServer.Core.Units;

public sealed class Hotkey
{
    public int Slot { get; init; }
    public bool IsSkill { get; set; }
    public int Id { get; set; }
    public int Level { get; set; }
}

public sealed class Player : Unit
{
    public Player(IClient client, int accountId, int groupId, CharacterRow character)
    {
        Client = client;
        Id = accountId;
        AccountId = accountId;
        GroupId = groupId;
        Character = character;
        X = character.LastX;
        Y = character.LastY;
        Dir = (World.Dir)Math.Clamp(character.BodyDirection, (short)0, (short)7);
    }

    public IClient Client { get; private set; }

    /// <summary>
    /// The connection closed while @autotrade is on (rathena clif.cpp:25684-25688: session_data = nullptr, sd->fd = 0): the
    /// character stays with a client that sends nowhere (Items/Autotrade.cs).
    /// </summary>
    public void ReplaceClient(IClient client) => Client = client;
    public int AccountId { get; }
    public int GroupId { get; }
    public CharacterRow Character { get; }
    public int CharId => Character.CharId;
    public override string DisplayName => Character.Name;
    public List<InventoryItem> Inventory { get; } = [];
    public List<Hotkey> Hotkeys { get; } = [];
    public Dictionary<int, int> Skills { get; } = new();
    /// <summary>The skill tree view of status.skill[] (ids the tree shows, flags, cooldowns); Skills/SkillTree.cs.</summary>
    public Core.Skills.PlayerSkills SkillState { get; } = new();
    /// <summary>True after CZ_NOTIFY_ACTORINIT placed the player on the map (rathena sd->prev != nullptr).</summary>
    public bool OnMap { get; internal set; }

    // Ported from rathena src/map/pc.cpp:13170-13172 pc_has_permission, src/map/pc_groups.cpp:348-362 pc_group_pc_load,
    // src/map/script.cpp:27775-27795 BUILDIN_FUNC(permission_add) (commit 1c33058), GPL-3.0.
    // sd->permissions starts as the group's permissions at login (pc_authok, pc.cpp:2089) and permission_add /
    // permission_remove change this character's copy only. The group never changes during a session here (no
    // @adjgroup or groups reload), so the copy is kept as the bits added and removed on top of the group's.
    private ulong _permissionsAdded, _permissionsRemoved;

    /// <summary>
    /// pc_has_permission(sd, permission): sd->permissions, i.e. the group's permissions (conf/groups.yml) with this
    /// character's permission_add / permission_remove on top. Without a loaded groups.yml the group grants everything.
    /// </summary>
    public bool HasPermission(PlayerGroupDb groups, PcPermission permission)
    {
        var bit = 1UL << (int)permission;
        if ((Volatile.Read(ref _permissionsRemoved) & bit) != 0) return false;
        if ((Volatile.Read(ref _permissionsAdded) & bit) != 0) return true;
        return groups.HasPermission(GroupId, permission);
    }

    /// <summary>permission_add (on) / permission_remove (off): sd->permissions.set / reset for this character only.</summary>
    public void SetPermission(PcPermission permission, bool on)
    {
        var bit = 1UL << (int)permission;
        lock (_permissionLock)
        {
            if (on) { _permissionsAdded |= bit; _permissionsRemoved &= ~bit; }
            else { _permissionsRemoved |= bit; _permissionsAdded &= ~bit; }
        }
    }

    private readonly object _permissionLock = new();

    /// <summary>pc_can_give_items (pc.cpp:1319-1321) with sd->permissions.</summary>
    public bool CanGiveItems(PlayerGroupDb groups) =>
        HasPermission(groups, PcPermission.Trade) || HasPermission(groups, PcPermission.TradeUnconditional);

    /// <summary>pc_can_give_bounded_items (pc.cpp:1326-1328) with sd->permissions.</summary>
    public bool CanGiveBoundedItems(PlayerGroupDb groups) =>
        HasPermission(groups, PcPermission.TradeBounded) || HasPermission(groups, PcPermission.TradeUnconditional);
    /// <summary>sd->state.killable (@killable): battle_check_target makes the player everyone's enemy.</summary>
    public bool Killable { get; set; }
    /// <summary>
    /// sd->state.noask (@noask, pc.hpp:408): trade, party, guild, alliance, opposition and friend requests to this player
    /// are turned down with clif_noask_sub (Social/NoAsk.cs). Session state, off at login. Since local batch 30.
    /// </summary>
    public bool NoAsk { get; set; }
    /// <summary>sd->invincible_timer as the map-clock tick it ends at; 0 when none (Battle/WarpInvincibility.cs).</summary>
    public long InvincibleUntil { get; set; }
    /// <summary>sd->state.snovice_dead_flag: the angel of a Super Novice has saved this level already (Battle/DeathRevive.cs).</summary>
    public bool AngelUsed { get; set; }
    /// <summary>Last status_calc_pc result (battle_status); recalculated on equip and stat changes.</summary>
    public Data.StatusData Status { get; set; } = new();
    /// <summary>sd->hd: the homunculus (null when the character has none; rathena status.hom_id).</summary>
    public Homunculus? Homun { get; set; }
    /// <summary>sd->md: the mercenary under contract (null when none; rathena status.mer_id).</summary>
    public Mercenary? Merc { get; set; }
    /// <summary>sd->ed: the summoned elemental spirit (Units/ElementalPort.cs); not saved.</summary>
    public Elemental? Elem { get; set; }
    /// <summary>Mercenary guild calls and faith (rathena mercenary_owner, kept in mmo_charstatus).</summary>
    public MercenaryOwner MercOwner { get; set; } = new();
    /// <summary>The homunculus, mercenary and mercenary_owner rows were loaded (a save may write and delete them).</summary>
    public bool CompanionsLoaded { get; set; }

    private volatile World.MapInstance? _pendingMap;
    /// <summary>The map the player is entering: set before CZ_NOTIFY_ACTORINIT places them (rule 5: one owner at a time).</summary>
    public World.MapInstance? PendingMap
    {
        get => _pendingMap;
        set
        {
            _pendingMap = value;
            if (value is not null) MobAi.Wake(value); // sd->m: map_foreachpc wakes the monsters there (Units/MobAi.cs)
        }
    }
    /// <summary>
    /// sd->state.connect_new: set at login (pc.cpp:2119), cleared at the end of the first clif_parse_LoadEndAck
    /// (clif.cpp:11181). clif_efst_status_change_sub reads it for the Warlock spheres (Status/ScDisplay.cs).
    /// </summary>
    public bool ConnectNew { get; set; } = true;
    /// <summary>sd->state.changemap (pc.cpp:6951): the next load is onto another map (true for the login's first load).</summary>
    public bool ChangeMap { get; set; } = true;
    /// <summary>sd->state.pmap (pc.cpp:6983): the map the last map-changing warp left; null before the first one.</summary>
    public string? PrevMap { get; set; }
    /// <summary>
    /// The map the FLEE penalty (status_calc_flee) is taken from: set when LoadEnd refreshes FLEE. rathena only
    /// recalculates FLEE there (status_calc_bl SCB_FLEE, clif.cpp:11049-11054) and in status_calc_pc; ro_server's status
    /// changes recalculate everything, so a status started during the warp would send the new FLEE too early.
    /// </summary>
    public string? FleeMap { get; set; }
    /// <summary>
    /// sd->state.rewarp: the player was sent a first map move (a battleground member warped out goes to the entry point
    /// first, Battle/Battlegrounds.MapChanged); the next LoadEnd only sends ZC_NPCACK_MAPMOVE to the pending map and
    /// position (clif.cpp:10761-10765).
    /// </summary>
    public bool Rewarp { get; set; }
    /// <summary>
    /// map_quit has begun (Network/MapServer.cs LeaveAsync). Off the map, a leaving player still has its PendingMap, like
    /// a player loading that map; pc_setpos for one leaving only changes the position chrif_save writes (Status/Jail.cs),
    /// for one loading it is a warp with a rewarp (jail55).
    /// </summary>
    public bool LeavingServer { get; set; }

    private static long s_lastCloakSession;
    private long _cloakSession = Interlocked.Increment(ref s_lastCloakSession);
    /// <summary>
    /// Which sd->cloaked_npc list is current: unique per Player and map stay. A relog is a new Player (a new
    /// map_session_data with an empty list), and pc_setpos onto another map clears the list (pc.cpp:7035-7036), here by
    /// taking a new value (NewCloakSession). Npc.CloakToggled keeps the value an entry was made under, so the entries
    /// of an older value no longer count, on every map's NPCs at once and without touching other maps' actors.
    /// </summary>
    internal long CloakSession => Volatile.Read(ref _cloakSession);
    /// <summary>pc_setpos with sd->state.changemap: sd->cloaked_npc.clear() (pc.cpp:7035-7036).</summary>
    internal void NewCloakSession() => Volatile.Write(ref _cloakSession, Interlocked.Increment(ref s_lastCloakSession));
    /// <summary>sd->state.hpmeter_visible: counted in the map's HpMeterVisible (clif.cpp:11084-11087, unit.cpp:3722-3725).</summary>
    internal bool HpMeterVisible { get; set; }

    /// <summary>The guild fields of map_session_data (Social/Guild.cs); changed under GuildService's lock.</summary>
    public RoServer.Core.Social.GuildSession GuildState { get; } = new();

    public void SetDirection(World.Dir dir, int headDir)
    {
        Dir = dir;
        HeadDir = headDir;
    }

    /// <summary>Copies the live position into the row that gets saved.</summary>
    // Ported from rathena src/map/pc.cpp:1385-1411 pc_makesavestatus (commit 1c33058), GPL-3.0: a dead character
    // and one on a MF_NOSAVE map are saved at the return point instead of where they stand.
    // Left out: the instance reconnect branch (instance_allow_reconnect) and the hp/sp copy, which live elsewhere.
    /// <param name="lastMap">On logout the player is already off its map: the map it left, for the MF_NOSAVE check.</param>
    public void SaveTo(CharacterRow row, World.MapInstance? lastMap = null)
    {
        var map = Map ?? PendingMap;
        row.BodyDirection = (short)Dir;
        var at = map ?? lastMap;
        var flags = at?.World?.MapFlags;
        if (Sc.Has(RoServer.Core.Status.Sc.Jailed) && at is not null) // When Jailed, do not move last point (pc.cpp:1372-1384)
        {
            (row.LastMap, row.LastX, row.LastY) = RoServer.Core.Status.Jail.LastPoint(this) is { } jail
                ? (jail.Map, (short)jail.X, (short)jail.Y) // jailed while leaving the server (Status/Jail.cs)
                : (at.Name, (short)X, (short)Y);
            return;
        }
        if (IsDead || (at is not null && flags is not null && flags.On(at.Name, World.MapFlags.NoSave)))
        {
            if (!IsDead && flags!.NoSavePoints.TryGetValue(World.GameWorld.MapName(at!.Name).ToLowerInvariant(), out var point))
            {
                row.LastMap = point.Map; // the map has a specific return point
                row.LastX = (short)point.X;
                row.LastY = (short)point.Y;
            }
            else if (row.SaveMap.Length > 0)
            {
                row.LastMap = row.SaveMap; // back to the character's save point
                row.LastX = row.SaveX;
                row.LastY = row.SaveY;
            }
            return;
        }
        if (map is not null) row.LastMap = map.Name;
        row.LastX = (short)X;
        row.LastY = (short)Y;
    }

    public void Send(IPacket packet)
    {
        if (Held() is { } held) held.Add(packet);
        else Client.Send(packet);
    }

    /// <summary>Send for a packet that goes to several players: encoded once (IClient.Send with the shared bytes).</summary>
    internal void Send(IPacket packet, ref byte[]? encoded)
    {
        if (Held() is { } held) held.Add(packet);
        else Client.Send(packet, ref encoded);
    }

    /// <summary>Send for the packets of one answer (IClient.SendBulk).</summary>
    internal void SendBulk(IReadOnlyList<IPacket> packets)
    {
        if (Held() is { } held) held.AddRange(packets);
        else Client.SendBulk(packets);
    }

    /// <summary>
    /// HeldPackets when this thread is the player's own map actor, else null. Code review R6-2: Send is also called from
    /// another map's actor (the macro detector's reporter, a GM's notice from the Game API) and from the thread pool (the
    /// login server's replies, a script atcommand's lines, the time request); those go straight to the client, so they
    /// neither race the list nor are dropped by a commit of this player's actor that rolls back. A player on no map (not
    /// placed yet, or gone: the logout save's trade settlement) has no actor, and the one holding the list keeps it.
    /// </summary>
    private List<IPacket>? Held() =>
        HeldPackets is { } held && ((Map ?? PendingMap) is not { } own || own.Actor.IsCurrent) ? held : null;

    /// <summary>
    /// While set, Send collects packets here instead of sending them: an economy change (Items/EconomyCommit.cs)
    /// answers the client only after its database transaction succeeded (PRD §5.8). Map actor only: Send from any
    /// other thread does not use it (Held).
    /// </summary>
    internal List<IPacket>? HeldPackets { get; set; }

    public InventoryItem? EquippedAt(EquipPos pos) => Inventory.FirstOrDefault(i => (i.Equip & (uint)pos) != 0);

    /// <summary>
    /// The item pc_equipitem is putting on while it frees the slots it takes. rAthena changes sd->weapontype1/2 only
    /// after that loop (pc.cpp:12172-12195), so the recalcs of the items coming off still see the old weapon type
    /// (StatusCalcPort.Calc leaves this item out of it). Map actor only.
    /// </summary>
    internal InventoryItem? Equipping { get; set; }

    // Ported from rathena src/map/pc.cpp:623-700 (map_session_data::update_look) (commit 1c33058), GPL-3.0
    /// <summary>
    /// update_look for a hand: the item's view_id (AliasName) if it has one, else its id; the left hand shows nothing when
    /// the right hand's item takes both hands (the weapon packet carries it). Not item->look (View): that is the headgear
    /// sprite and a shield's type.
    /// </summary>
    public int Look(ItemDb items, EquipPos pos)
    {
        var it = EquippedAt(pos);
        if (it is null) return 0;
        if (pos == EquipPos.HandL && it == EquippedAt(EquipPos.HandR)) return 0; // two-handed: sent on the weapon only
        var data = items.Get(it.NameId);
        if (data is null) return 0; // inventory_data[] is nullptr
        return data.ViewId != 0 ? data.ViewId : data.Id;
    }

    /// <summary>sd->vd.look[LOOK_WEAPON]: the weapon sprite the client draws (update_look); not stored.</summary>
    public int WeaponLook { get; private set; }
    /// <summary>sd->vd.look[LOOK_SHIELD] (update_look): 0 when the right hand's item takes both hands.</summary>
    public int ShieldLook { get; private set; }

    /// <summary>
    /// The looks that follow the equipment: sd->vd.look[LOOK_WEAPON / LOOK_SHIELD] (update_look), sd->status.weapon
    /// (pc_calcweapontype) and status.shield, and pc_set_costume_view's headgears and robe. Returns the headgears and
    /// robe from before, for <see cref="SendCostumeView"/>. <paramref name="map"/> is the map the nocostume flag is read
    /// from (the map being entered while loading one); null uses <see cref="Unit.Map"/>.
    /// </summary>
    public (int HeadBottom, int HeadMid, int HeadTop, int Robe) RefreshLook(World.GameData data, World.MapInstance? map = null)
    {
        var items = data.Items;
        var c = Character;
        var costume = (c.Option & Primitives.UnitOption.OptionCostume) != 0; // update_look: OPTION_COSTUME hides both hands
        WeaponLook = costume ? 0 : Look(items, EquipPos.HandR);
        ShieldLook = costume ? 0 : Look(items, EquipPos.HandL);
        c.Weapon = (short)data.Status.WeaponType(this);
        // pc_equipitem / pc_unequipitem: status.shield is a shield's look, W_FIST for a weapon or nothing (pc.cpp:12181-12195, 12442-12449)
        c.Shield = (short)(EquippedAt(EquipPos.HandL) is { } left && left != EquippedAt(EquipPos.HandR)
            && items.Get(left.NameId) is { Type: ItemType.Armor } shield ? shield.View : 0);
        var before = ((int)c.HeadBottom, (int)c.HeadMid, (int)c.HeadTop, (int)c.Robe);
        var noCostume = (map ?? Map) is { World: { } w } m && w.MapFlags.On(m.Name, Battle.Pvp.MfNoCostume);
        var (low, mid, top, robe) = CostumeView(items, noCostume);
        c.HeadBottom = (short)low;
        c.HeadMid = (short)mid;
        c.HeadTop = (short)top;
        c.Robe = (short)robe;
        return before;
    }

    // Ported from rathena src/map/pc.cpp:15490-15563 (pc_set_costume_view) (commit 1c33058), GPL-3.0
    /// <summary>
    /// The headgear and robe looks of pc_set_costume_view: the normal slots first, then the costume slots over them unless the
    /// map has nocostume. A lower slot whose item also takes a higher one shows nothing there (the higher slot draws it).
    /// Left out: sd->status.disable_showcostumes (no CZ_CONFIG for it yet, World/PlayerConfiguration.cs) and the
    /// setlook_head_* / setlook_robe of the setlook script command.
    /// </summary>
    private (int Low, int Mid, int Top, int Robe) CostumeView(ItemDb items, bool noCostume)
    {
        int low = 0, mid = 0, top = 0, robe = 0;
        ItemData? At(EquipPos pos) => EquippedAt(pos) is { } it ? items.Get(it.NameId) : null;
        if (At(EquipPos.HeadLow) is { } hl) low = (hl.Locations & (EquipPos.HeadMid | EquipPos.HeadTop)) == 0 ? hl.View : 0;
        if (At(EquipPos.HeadMid) is { } hm) mid = (hm.Locations & EquipPos.HeadTop) == 0 ? hm.View : 0;
        if (At(EquipPos.HeadTop) is { } ht) top = ht.View;
        if (At(EquipPos.Garment) is { } g) robe = g.View;
        if (!noCostume)
        {
            if (At(EquipPos.CostumeHeadLow) is { } cl) low = (cl.Locations & (EquipPos.CostumeHeadMid | EquipPos.CostumeHeadTop)) == 0 ? cl.View : 0;
            if (At(EquipPos.CostumeHeadMid) is { } cm) mid = (cm.Locations & EquipPos.CostumeHeadTop) == 0 ? cm.View : 0;
            if (At(EquipPos.CostumeHeadTop) is { } ct) top = ct.View;
            if (At(EquipPos.CostumeGarment) is { } cg) robe = cg.View;
        }
        return (low, mid, top, robe);
    }

    /// <summary>
    /// The end of pc_set_costume_view (pc.cpp:15556-15563): clif_changelook for each of LOOK_HEAD_BOTTOM, LOOK_HEAD_MID,
    /// LOOK_HEAD_TOP and LOOK_ROBE whose value changed from <paramref name="before"/>, in that order; <paramref name="send"/>
    /// sends one (type, value).
    /// </summary>
    public void SendCostumeView((int HeadBottom, int HeadMid, int HeadTop, int Robe) before, Action<int, int> send)
    {
        var c = Character;
        if (before.HeadBottom != c.HeadBottom) send(PlayerLook.LookHeadBottom, c.HeadBottom);
        if (before.HeadMid != c.HeadMid) send(PlayerLook.LookHeadMid, c.HeadMid);
        if (before.HeadTop != c.HeadTop) send(PlayerLook.LookHeadTop, c.HeadTop);
        if (before.Robe != c.Robe) send(PlayerLook.LookRobe, c.Robe);
    }

    /// <summary>sd->disguise: the monster or NPC class @disguise shows the player as (Units/Disguise.cs); 0 = none.</summary>
    public int Disguise { get; internal set; }

    /// <summary>sd->vd while disguised (status_set_viewdata of the disguise); null for a job class (the own look).</summary>
    internal MobView? DisguiseView { get; set; }

    private int? _viewClass;
    /// <summary>
    /// sd->vd.look[LOOK_BASE] of the player's own view: the class unless status_set_viewdata gave another (a rider's
    /// mounted sprite at login, script changebase). Units/ViewData.cs.
    /// </summary>
    public int ViewClass { get => _viewClass ?? Character.Class; internal set => _viewClass = value; }
    /// <summary>sd->vd copied from a monster or NPC class by changebase (status_set_viewdata's memcpy); null for a job.</summary>
    internal MobView? BaseView { get; set; }

    private ZcNotifyStandentry Idle()
    {
        var i = OwnIdle();
        if (DisguiseView is { } vd) return Disguised(i, vd);
        if (Disguise != 0) i.Job = (short)Disguise; // a job class: status_set_viewdata's BL_PC branch with that class
        else if (BaseView is { } bv)
        {
            i = Disguised(i, bv); // the class's whole view, but clif_bl_type stays PC_TYPE: not disguised (clif.cpp:346)
            i.Objecttype = 0;
        }
        return i;
    }

    /// <summary>clif_set_unit_idle with the disguise's view data: clif_bl_type 0x1 unless the view is a job (clif.cpp:346).</summary>
    private static ZcNotifyStandentry Disguised(ZcNotifyStandentry i, MobView vd)
    {
        var look = vd.Look;
        i.Objecttype = (byte)(vd.PcSprite ? 0 : 1);
        i.Job = (short)look[MobView.LookBase];
        i.Head = (ushort)look[MobView.LookHair];
        i.Weapon = (uint)look[MobView.LookWeapon];
        i.Shield = (uint)look[MobView.LookShield];
        i.Accessory = (ushort)look[MobView.LookHeadBottom];
        i.Accessory2 = (ushort)look[MobView.LookHeadTop];
        i.Accessory3 = (ushort)look[MobView.LookHeadMid];
        i.Headpalette = (short)look[MobView.LookHairColor];
        i.Bodypalette = (short)look[MobView.LookClothesColor];
        i.Robe = (ushort)look[MobView.LookRobe];
        i.Sex = (byte)vd.Sex;
        i.Body = (ushort)look[MobView.LookBody2]; // PACKETVER >= 20231220
        return i;
    }

    private ZcNotifyStandentry OwnIdle() => new()
    {
        Objecttype = 0, // BL_PC (clif_bl_type)
        Aid = (uint)AccountId,
        Gid = (uint)CharId,
        Speed = (short)Speed,
        EffectState = Character.Option,
        Job = (short)ViewClass, // vd->look[LOOK_BASE] (clif.cpp:1129)
        Head = (ushort)Character.Hair,
        Weapon = (uint)WeaponLook, // vd->look[LOOK_WEAPON] (clif.cpp:1132)
        Shield = (uint)ShieldLook,
        Accessory = (ushort)Character.HeadBottom,
        Accessory2 = (ushort)Character.HeadTop,
        Accessory3 = (ushort)Character.HeadMid,
        Headpalette = Character.HairColor,
        Bodypalette = Character.ClothesColor,
        HeadDir = (short)HeadDir,
        Robe = (ushort)Character.Robe,
        Guid = (uint)(Character.GuildId ?? 0), // status.guild_id (clif_set_unit_idle)
        GEmblemVer = (short)GuildState.EmblemId, // guild_emblem_id
        Honor = Character.Manner,
        Sex = (byte)(Character.Sex == "F" ? 0 : 1),
        PosDir = new Pos((ushort)X, (ushort)Y, (byte)Dir),
        XSize = 5,
        YSize = 5,
        State = (byte)(IsDead ? 1 : Sitting.IsSitting(this) ? 2 : 0), // vd.dead_sit: 1 dead (pc_dead), 2 sitting (Units/Sitting.cs)
        Clevel = Character.BaseLevel,
        Font = Character.Font,
        MaxHp = -1, // only damaged monsters show an HP bar (upstream/rathena/src/map/clif.cpp:1164-1171)
        Hp = -1,
        Body = (ushort)Character.Body,
        UnitName = Encoding.Latin1.GetBytes(Character.Name),
    };

    public override IPacket AppearPacket(long now, bool spawned)
    {
        var i = Idle();
        if (IsWalking)
            return new ZcNotifyMoveentry
            {
                Objecttype = i.Objecttype, Aid = i.Aid, Gid = i.Gid, Speed = i.Speed, EffectState = i.EffectState, Job = i.Job,
                Head = i.Head, Weapon = i.Weapon, Shield = i.Shield, Accessory = i.Accessory, MoveStartTime = (uint)now,
                Accessory2 = i.Accessory2, Accessory3 = i.Accessory3, Headpalette = i.Headpalette, Bodypalette = i.Bodypalette,
                HeadDir = i.HeadDir, Robe = i.Robe, Guid = i.Guid, GEmblemVer = i.GEmblemVer, Honor = i.Honor, Sex = i.Sex,
                MoveData = new Pos2((ushort)X, (ushort)Y, (ushort)ToX, (ushort)ToY, 8, 8),
                XSize = 5, YSize = 5, Clevel = i.Clevel, Font = i.Font, MaxHp = -1, Hp = -1, Body = i.Body, UnitName = i.UnitName,
            };
        if (spawned)
            return new ZcNotifyNewentry
            {
                Objecttype = i.Objecttype, Aid = i.Aid, Gid = i.Gid, Speed = i.Speed, EffectState = i.EffectState, Job = i.Job,
                Head = i.Head, Weapon = i.Weapon, Shield = i.Shield, Accessory = i.Accessory,
                Accessory2 = i.Accessory2, Accessory3 = i.Accessory3, Headpalette = i.Headpalette, Bodypalette = i.Bodypalette,
                HeadDir = i.HeadDir, Robe = i.Robe, Guid = i.Guid, GEmblemVer = i.GEmblemVer, Honor = i.Honor, Sex = i.Sex, PosDir = i.PosDir,
                XSize = 5, YSize = 5, Clevel = i.Clevel, Font = i.Font, MaxHp = -1, Hp = -1, Body = (short)i.Body, UnitName = i.UnitName,
            };
        return i;
    }
}
