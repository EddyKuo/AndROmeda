namespace RoServer.GameApi;

/// <summary>The kind of a game object, as getunitdata sees it (rathena block_list types).</summary>
public enum UnitKind { None, Player, Monster, Npc, Homunculus, Pet, Mercenary, Elemental }

/// <summary>One getunitdata entry: Index is the rathena UMOB_* / UNPC_* constant (script.hpp unitdata_*types).</summary>
public sealed record UnitField(int Index, int Value);

/// <summary>What getunitdata fills for one unit.</summary>
public sealed record UnitData(UnitKind Kind, IReadOnlyList<UnitField> Fields);

/// <summary>
/// duplicate: a copy of an NPC at map x,y. Null fields take the source's display name, sprite, direction and
/// trigger span (Xs and Ys: -1 for none).
/// </summary>
public sealed record NpcDuplicateSpec(string Npc, string Map, int X, int Y, string? Name = null, int? Class = null, int? Dir = null,
    int? Xs = null, int? Ys = null);

/// <summary>The new NPC of duplicate: its unit id and unique name (exname), and the NPC id whose script it runs.</summary>
public sealed record NpcCopy(int NpcId, string ExName, int SourceNpcId);

/// <summary>makeitem2 details: the values the script gave (the server applies rathena's rules for the item type).</summary>
public sealed record ItemDetails(int Identify, int Refine, int Attribute, int Card0, int Card1, int Card2, int Card3);

/// <summary>
/// An item put on the floor by a script (makeitem / makeitem2). Map "this" is the subject's map.
/// AppraiseByType: makeitem with a negative item id (identified unless the type needs appraising).
/// </summary>
public sealed record FloorItemSpec(int ItemId, int Amount, string Map, int X, int Y, bool CanShowEffect)
{
    public bool AppraiseByType { get; init; }
    public ItemDetails? Details { get; init; }
}

/// <summary>
/// Units and players as rathena script commands use them: exp, action blocks, progress bars, unit talk / kill /
/// data, BGM, navigation, map cells, NPC skills and floor items. Ids are game ids (account id for players).
/// <para>
/// This is the script compatibility group: operations that exist because one rathena script command needs them,
/// one or a few per command, so the group grows with the command list rather than with a game system. New
/// operations that belong to a system (party, guild, inventory, ...) go to that system's group; an operation here
/// moves to a system group only with a version step, its old name kept as an obsolete alias for one version
/// (918-code-review-and-refactor-plan.md axis B 5; Game API 0.45 left the group whole).
/// </para>
/// </summary>
public partial interface IUnitApi
{
    /// <summary>getexp: the subject gains exp (quest_exp_rate applies; the homunculus gets its share). Both &gt;= 0, not both 0.</summary>
    ApiResult GainExp(CallContext ctx, long baseExp, long jobExp);
    /// <summary>setpcblock: sets (on) or clears the subject's PCBLOCK_* bits.</summary>
    ApiResult SetPcBlock(CallContext ctx, int flags, bool on);
    /// <summary>getpcblock: the subject's PCBLOCK_* bits.</summary>
    ApiResult<int> GetPcBlock(CallContext ctx);
    /// <summary>
    /// progressbar: shows the bar to the subject and completes when the client reports it done. Value true when the
    /// time was up, false when it was cancelled (moving, using an item, being hit).
    /// </summary>
    ValueTask<ApiResult<bool>> ProgressBar(CallContext ctx, int color, int seconds);
    /// <summary>progressbar_npc: shows a bar over the NPC (0: the calling NPC) to the area and blocks the subject, if any.</summary>
    ApiResult NpcProgressBar(CallContext ctx, int npcId, int color, int seconds);
    /// <summary>progressbar_npc's second call: the bar is over; the subject's block is lifted.</summary>
    ApiResult NpcProgressBarEnd(CallContext ctx, int npcId);
    /// <summary>unittalk: the unit says the message over its head to the area (selfOnly: a player hears only itself).</summary>
    ApiResult Talk(CallContext ctx, int unitId, TextBytes message, bool selfOnly);
    /// <summary>unitkill: status_kill on the unit.</summary>
    ApiResult Kill(CallContext ctx, int unitId);
    /// <summary>getunitdata: the unit's fields (monsters and NPCs). Unavailable for other kinds.</summary>
    ApiResult<UnitData> GetData(CallContext ctx, int unitId);
    /// <summary>GetData read on the unit's map queue without blocking the caller's actor (PRD §5.12).</summary>
    ValueTask<ApiResult<UnitData>> GetDataAsync(CallContext ctx, int unitId);
    /// <summary>setunitdata: one field (UMOB_* / UNPC_*); map is the name for the *_MAPID fields. Unavailable for a field not supported.</summary>
    ApiResult SetData(CallContext ctx, int unitId, int type, int value, string? map);
    /// <summary>playBGM: the subject hears the BGM.</summary>
    ApiResult PlayBgm(CallContext ctx, string bgm);
    /// <summary>playBGMall: everyone (map null), everyone on a map (x1 &lt; 0) or in an area of it.</summary>
    ApiResult PlayBgmAll(CallContext ctx, string bgm, string? map, int x0, int y0, int x1, int y1);
    /// <summary>getgmlevel: the subject's group level.</summary>
    ApiResult<int> GroupLevel(CallContext ctx);
    /// <summary>logmes: an NPC log line for the subject (or the calling NPC without one).</summary>
    ApiResult LogNpc(CallContext ctx, TextBytes message);
    /// <summary>rentalcountitem: how many of the item the subject has with an expiry time.</summary>
    ApiResult<int> CountRental(CallContext ctx, int itemId);
    /// <summary>pushpc: the subject is pushed cells cells in direction dir (unit_blown).</summary>
    ApiResult Push(CallContext ctx, int dir, int cells);
    /// <summary>setcell: sets or clears a cell_t flag on every cell of the rectangle.</summary>
    ApiResult SetCell(CallContext ctx, string map, int x1, int y1, int x2, int y2, int cell, bool flag);
    /// <summary>npcskill: the NPC the subject talks to casts the skill (name or id) on the subject or its cell.</summary>
    ApiResult NpcSkill(CallContext ctx, string skill, int level, int statPoint, int npcLevel);
    /// <summary>navigateto: opens the subject's navigation to a map / cell / monster.</summary>
    ApiResult NavigateTo(CallContext ctx, string map, int x, int y, int flag, bool hideWindow, int mobId);
    /// <summary>makeitem / makeitem2: drops the item on the floor. NotFound for an unknown item or map.</summary>
    ApiResult MakeItem(CallContext ctx, FloorItemSpec spec);

    // ---- status changes on any unit (sc_start / sc_end / sc_end_class / transform)

    /// <summary>
    /// status_change_start on unitId (a player's account id, a monster, an NPC; 0 = the subject): rate 1..10000, flag
    /// SCSTART_* bits; durationMs 0 with val1 above 0 takes the status's skill time. NotFound without the unit,
    /// InvalidArgument for an unknown status. Value = whether it started.
    /// </summary>
    ApiResult<bool> StartStatus(CallContext ctx, int unitId, int type, int durationMs, int val1, int val2, int val3, int val4,
        int rate, int flag);
    /// <summary>
    /// sc_end: status_change_end of type on unitId (0 = the subject); a negative type clears every status that is not
    /// NoClearBuff (status_change_clear(bl, 3)). Unavailable when the status is NoClearBuff and NoForcedEnd.
    /// </summary>
    ApiResult EndStatus(CallContext ctx, int unitId, int type);
    /// <summary>sc_end_class: ends the subject's statuses from the skills of job's tree (job &lt;= 0: the subject's job). InvalidArgument for an unknown job.</summary>
    ApiResult EndClassStatuses(CallContext ctx, int job);
    /// <summary>
    /// transform / active_transform: SC_(ACTIVE_)MONSTER_TRANSFORM into mobId for durationMs, plus status type with
    /// val1..val4 (type -1 none). NotFound for an unknown monster, InvalidArgument for the Emperium or an unknown status,
    /// Unavailable on a GvG map (mon_trans_disable_in_gvg).
    /// </summary>
    ApiResult Transform(CallContext ctx, int mobId, int durationMs, int type, int val1, int val2, int val3, int val4, bool active);

    // ---- what the subject sees and hears

    /// <summary>soundeffect: plays file (type 0 once, 1 loop, 2 stop) for the subject.</summary>
    ApiResult Sound(CallContext ctx, string file, int type);
    /// <summary>
    /// soundeffectall: map null = around the subject (or the calling NPC); x1 &lt; 0 = the whole map; else the rectangle.
    /// </summary>
    ApiResult SoundAll(CallContext ctx, string file, int type, string? map, int x0, int y0, int x1, int y1);
    /// <summary>viewpoint (map null: the subject) / viewpointmap (every player on map): a mark on the minimap.</summary>
    ApiResult ViewPoint(CallContext ctx, string? map, int type, int x, int y, int id, int color);
    /// <summary>dispbottom: message in the subject's chat window; colored uses color (RGB), else light green.</summary>
    ApiResult ShowMessage(CallContext ctx, TextBytes message, bool colored, int color);
    /// <summary>showdigit: the digit counter (type 0 show, 1 / 2 count down / up, 3 two digits).</summary>
    ApiResult ShowDigit(CallContext ctx, int type, int value);
    /// <summary>removespecialeffect: stops effect on unitId (0 = the calling NPC) for target.</summary>
    ApiResult RemoveEffect(CallContext ctx, int unitId, int effect, NpcTalkTarget target);
    /// <summary>isnpccloaked: whether npcId (0 = the calling NPC) is cloaked for the subject.</summary>
    ApiResult<bool> IsNpcCloaked(CallContext ctx, int npcId);
    /// <summary>enable_items / disable_items: items may be used while talking to this NPC (sd->npc_item_flag).</summary>
    ApiResult SetItemUse(CallContext ctx, bool enabled);
    /// <summary>isequippedcnt: how many of the items (or cards in equipment) the subject has equipped.</summary>
    ApiResult<int> EquippedCount(CallContext ctx, IReadOnlyList<int> itemIds);

    // ---- warps

    /// <summary>
    /// warpparty: target is a map name, "Random", "SavePointAll", "SavePoint", "Leader" or "RandomAll"; fromMap limits it
    /// to members on that map; rx / ry spread the members. NotFound for no such party; Unavailable when a warp failed.
    /// </summary>
    ApiResult WarpParty(CallContext ctx, int partyId, string target, int x, int y, string? fromMap, int rx, int ry);
    /// <summary>warpguild: target is a map name, "Random", "SavePointAll" or "SavePoint". NotFound for no such guild.</summary>
    ApiResult WarpGuild(CallContext ctx, int guildId, string target, int x, int y);
    /// <summary>areawarp: every player in the rectangle of map to target ("Random", or x2,y2 / the area x2,y2-x3,y3).</summary>
    ApiResult AreaWarp(CallContext ctx, string map, int x0, int y0, int x1, int y1, string target, int x2, int y2, int x3, int y3);

    // ---- NPC display and walking

    /// <summary>setnpcdisplay: new display name (null keeps it), class (-1 keeps it), size (-1 keeps it). NotFound without the NPC.</summary>
    ApiResult NpcDisplay(CallContext ctx, int npcId, string? name, int classId, int size);
    /// <summary>npcspeed: InvalidArgument outside MIN_WALK_SPEED..MAX_WALK_SPEED.</summary>
    ApiResult NpcSpeed(CallContext ctx, int npcId, int speed);
    /// <summary>npcwalkto: InvalidArgument for a cell off the map, Unavailable when the NPC is not on a map.</summary>
    ApiResult NpcWalkTo(CallContext ctx, int npcId, int x, int y);
    /// <summary>npcstop: unit_stop_walking with USW_* flag bits.</summary>
    ApiResult NpcStop(CallContext ctx, int npcId, int flag);
    /// <summary>
    /// unitwalk (targetId 0: to x,y) / unitwalkto (to targetId): value = whether the cell or unit can be reached. doneEvent
    /// runs (as an NPC event, for the unit when it is a player) when the walk ends. Unavailable while a forced walk runs.
    /// </summary>
    ApiResult<bool> Walk(CallContext ctx, int unitId, int x, int y, int targetId, string? doneEvent);
    /// <summary>
    /// isequipped: 1 when the subject wears every item (a card counts once per slot for this status calculation), 0 when
    /// not, -1 when no id is above 0.
    /// </summary>
    ApiResult<int> IsEquipped(CallContext ctx, IReadOnlyList<int> itemIds);
    /// <summary>getequipcardid: the card in slot 0..3 of the item worn at EQI slot equipSlot; 0 for none.</summary>
    ApiResult<int> EquipCard(CallContext ctx, int equipSlot, int slot);
    /// <summary>getiteminfo: the item_db entry. NotFound for an unknown id.</summary>
    ApiResult<ItemDetail> ItemDetail(CallContext ctx, int itemId);
    /// <summary>
    /// npcshopupdate: the price of an item of an NPC shop (0 keeps it, below 0 item_db's buy price), and for a marketshop
    /// its stock (-1 unlimited). Any shop type (shop, cashshop, itemshop, pointshop, marketshop). NotFound when the
    /// NPC is not a shop, Unavailable for an empty shop, InvalidArgument for an unknown item with a price below 0 or a
    /// price below 0 in a cash/point/item shop.
    /// </summary>
    ApiResult ShopUpdate(CallContext ctx, string npcName, int itemId, int price, int stock = -1);
    /// <summary>npcshopdelitem: removes the items from an NPC shop. NotFound when the NPC is not a shop.</summary>
    ApiResult ShopDelete(CallContext ctx, string npcName, IReadOnlyList<int> itemIds);
    /// <summary>movenpc: moves the NPC to x,y (dir -1 keeps its direction). NotFound for no such NPC.</summary>
    ApiResult MoveNpc(CallContext ctx, string npcName, int x, int y, int dir);
    /// <summary>
    /// callshop: opens the shop (flag 1 buy, 2 sell, else the menu) for the subject. NotFound when it is not a shop. The
    /// value is rAthena's sd->state.callshop: true for a plain shop or a barter shop, whose window keeps the script's
    /// end from closing the dialog; false for a marketshop or cashshop, after which end closes it (script.cpp:10512-10517). 0.31
    /// </summary>
    ApiResult<bool> CallShop(CallContext ctx, string npcName, int flag);
    /// <summary>
    /// savepoint: sets the subject's save point; dx and dy at 0 or more pick a random free cell in that area. NotFound for
    /// an unknown map, InvalidArgument for a cell that cannot be walked on.
    /// </summary>
    ApiResult SavePoint(CallContext ctx, string map, int x, int y, int dx, int dy);
    /// <summary>
    /// unloadnpc: the NPC and its duplicates leave the world; value = their ids. NotFound for no such NPC,
    /// InvalidArgument for the calling NPC itself.
    /// </summary>
    ApiResult<IReadOnlyList<int>> UnloadNpc(CallContext ctx, string npcName);
    /// <summary>
    /// duplicate: places a copy of the NPC (its script, shop or warp) and returns it. NotFound for no such NPC or map,
    /// InvalidArgument for coordinates outside the map or a name over 24 bytes, Unavailable when the copy could not be
    /// made (a warp copy without a span). The caller runs the copy's OnInit.
    /// </summary>
    ApiResult<NpcCopy> DuplicateNpc(CallContext ctx, NpcDuplicateSpec spec);
    /// <summary>
    /// duplicate_dynamic: a copy of the NPC next to the subject that only the subject sees and uses, removed after
    /// feature.dynamicnpc_timeout without an interaction or when the subject logs out. NotFound for no such NPC,
    /// NoSubject without a player, Unavailable when no copy was made (the subject already has one of that NPC: the client
    /// is told; a nodynamicnpc map; no free cell). The caller runs the copy's OnInit.
    /// </summary>
    ApiResult<NpcCopy> DuplicateNpcForPlayer(CallContext ctx, string npcName);
    /// <summary>
    /// unitskilluseid: the unit casts skill (name or id) on targetId; casttime in seconds on top of the cast time, cancel
    /// -1 for the skill's own. NotFound for an unknown unit or skill.
    /// </summary>
    ApiResult SkillUseId(CallContext ctx, int unitId, string skill, int level, int targetId, int casttime, int cancel);
    /// <summary>unitskillusepos: the unit casts skill on x,y.</summary>
    ApiResult SkillUsePos(CallContext ctx, int unitId, string skill, int level, int x, int y, int casttime, int cancel);
    /// <summary>consumeitem: runs the item's use script for the subject (no item is taken). NotFound for an unknown item.</summary>
    ApiResult ConsumeItem(CallContext ctx, int itemId);
    /// <summary>The subject's option bits, cart and mount (checkoption, checkcart, checkfalcon ... ismounting).</summary>
    ApiResult<PlayerOptions> Options(CallContext ctx);
    /// <summary>setunittitle: the unit's title (sent with its name). NotFound for no such unit.</summary>
    ApiResult SetTitle(CallContext ctx, int unitId, string title);
    /// <summary>
    /// unitwarp: unit_warp of the unit (0: the subject) to map (null: its own map); value = unit_warp's result (0 done,
    /// 1 cannot be warped there, 2 no free cell). NotFound for no such unit or map; Unavailable for an NPC sent to
    /// another map (a monster goes there, Core Units/MobWarp.cs).
    /// </summary>
    ApiResult<int> Warp(CallContext ctx, int unitId, string? map, int x, int y);
    /// <summary>
    /// getitem2 / getitembound2 (RentSeconds null) and rentitem / rentitem2 (one item expiring after RentSeconds) for the
    /// subject. Details null: identified, no refine or cards (rentitem). NotFound for an unknown item, InvalidArgument
    /// for a bound type out of range; Overweight, InventoryFull or Unavailable when pc_additem fails (the client is told).
    /// </summary>
    ApiResult GiveItem(CallContext ctx, ItemGrant grant);
    /// <summary>
    /// setfalcon / setriding / setmadogear (on or off; Variant is the MADO_* type) and setdragon (a toggle; Variant is
    /// the color 1..5, else green) for the subject through pc_setoption. Nothing changes without the job or skill;
    /// value = what setdragon pushes (false without RK_DRAGONTRAINING or for a non-Rune Knight), true for the others.
    /// </summary>
    ApiResult<bool> SetMount(CallContext ctx, Mount mount, bool on, int variant);
    /// <summary>
    /// getequiprefinecost: for the item worn at EQI slot and cost type (REFINE_COST_*), the material item id (info 0) or
    /// zeny (info 1) of its next refine; -1 for a cost type out of range, nothing worn or no refine entry. Unavailable
    /// from a map actor that may not wait on the player's map.
    /// InvalidArgument for another info value.
    /// </summary>
    ApiResult<int> EquipRefineCost(CallContext ctx, int slot, int costType, int info);
    /// <summary>nude: everything the subject wears is taken off.</summary>
    ApiResult Nude(CallContext ctx);
    /// <summary>delequip: the item worn at EQI slot is taken off and deleted; value = deleted. NotFound when nothing is worn there.</summary>
    ApiResult<bool> DeleteEquip(CallContext ctx, int slot);
    /// <summary>
    /// setwall: an invisible wall named name from x,y, size cells in direction dir (map_iwall_set; nothing happens for
    /// a name in use, size &lt; 1 or an unwalkable start). NotFound for an unknown map.
    /// </summary>
    ApiResult SetWall(CallContext ctx, string map, int x, int y, int size, int dir, bool shootable, string name);
    /// <summary>checkwall: whether a wall of that name exists.</summary>
    ApiResult<bool> WallExists(CallContext ctx, string name);
    /// <summary>delwall: the wall's cells become walkable again. NotFound for no wall of that name.</summary>
    ApiResult RemoveWall(CallContext ctx, string name);
    /// <summary>
    /// openauction: with feature.auction off (the rAthena default) the subject gets msg_txt 517 in red; Unavailable when
    /// it is on (the auction window is not ported).
    /// </summary>
    ApiResult OpenAuction(CallContext ctx);
    /// <summary>jobname: job_name, the msg_txt line that names the class (msg 655 for an unknown one).</summary>
    ApiResult<TextBytes> JobName(CallContext ctx, int classId);
    /// <summary>
    /// roclass: pc_mapid2jobid, the job of a MAPID_* class for sex (1 male, 0 female; -1: the subject's, male without
    /// a subject); -1 when none.
    /// </summary>
    ApiResult<int> JobOfMapId(CallContext ctx, long mapId, int sex);
    /// <summary>
    /// getexp2: positive amounts are gained without the quest rate or the homunculus share (pc_gainexp flag 2),
    /// negative ones are lost (pc_lostexp). InvalidArgument when both are 0.
    /// </summary>
    ApiResult ChangeExp(CallContext ctx, long baseExp, long jobExp);
    /// <summary>readbook: ZC_READ_BOOK (book id, page) to the subject.</summary>
    ApiResult ReadBook(CallContext ctx, int bookId, int page);
    /// <summary>open_quest_ui: the quest window on questId (0: the list); value = questId is 0 or in progress for the subject.</summary>
    ApiResult<bool> OpenQuestUi(CallContext ctx, int questId);
    /// <summary>
    /// unitstopwalk: the unit (0: the subject) stops (USW_* flag bits); value = it was walking, or USW_FORCE_STOP was
    /// given. NotFound for no such unit.
    /// </summary>
    ApiResult<bool> StopWalk(CallContext ctx, int unitId, int flag);
    /// <summary>getgroupitem: pc_get_itemgroup, the subject gets the item group's items. NotFound for an unknown group.</summary>
    ApiResult GiveItemGroup(CallContext ctx, int groupId, bool identify);
    /// <summary>checkcell: map_getcell with a CELL_* check (cell_chk); 0 for an unknown map.</summary>
    ApiResult<int> GetCell(CallContext ctx, string map, int x, int y, int check);
    /// <summary>
    /// getbaseexp_ratio: percent (0..100) of the base exp the subject's class needs at level (0: the subject's level).
    /// InvalidArgument for a percent or level out of range, NotFound when the class has no exp there.
    /// </summary>
    ApiResult<long> BaseExpRatio(CallContext ctx, int percent, int level);
}

/// <summary>What SetMount changes: OPTION_FALCON, OPTION_RIDING, OPTION_MADOGEAR or OPTION_DRAGON*.</summary>
public enum Mount { Falcon, Riding, Madogear, Dragon }

/// <summary>A Sorcerer's elemental: the row in the elemental table (0 until the first save), the unit id and the class.</summary>
public sealed record ElementalInfo(int ElementalId, int UnitId, int Class);

/// <summary>What getitem2 / rentitem give: Bound is BOUND_* (0 none .. 4 character).</summary>
public sealed record ItemGrant(int ItemId, int Amount, ItemDetails? Details = null, int Bound = 0, int? RentSeconds = null);

/// <summary>sd->sc.option (OPTION_*), pc_iscarton and SC_ALL_RIDING of a player.</summary>
public sealed record PlayerOptions(int Option, bool Cart, bool Mounting);

/// <summary>An item_db entry as getiteminfo reads it (ITEMINFO_*). MaxChance -1: only sold in NPC shops.</summary>
public sealed record ItemDetail(
    int Id, string AegisName, string Name, int Buy, int Sell, int Type, int MaxChance, int Gender, int Locations, int Weight,
    int Attack, int Defense, int Range, int Slots, int View, int SubType, int EquipLevelMin, int EquipLevelMax, int WeaponLevel,
    int ArmorLevel, int ViewId, int MagicAttack);
