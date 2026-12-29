// Operation groups (§5.4). Interfaces only; RoServer.Core implements them.
// ValueTask is used only where the call waits for a player or time (§5.3).
namespace RoServer.GameApi;

/// <summary>Dialog with a player (§5.7).</summary>
public interface IDialogApi
{
    /// <summary>Starts a session between an NPC and the subject; fails if the player already talks to someone.</summary>
    ApiResult<long> Open(CallContext ctx, int npcId);
    ApiResult Say(CallContext ctx, TextBytes line);
    /// <summary>Waits for "next". Cancelled when the player leaves, dies, warps or the session times out.</summary>
    ValueTask<ApiResult> Next(CallContext ctx);
    /// <summary>Shows a menu (entries separated as rAthena's select does) and waits; the value is the 1-based choice, 255 for cancel.</summary>
    ValueTask<ApiResult<int>> Choose(CallContext ctx, TextBytes menu);
    ValueTask<ApiResult<int>> InputNumber(CallContext ctx);
    ValueTask<ApiResult<TextBytes>> InputText(CallContext ctx);
    /// <summary>Shows the close button and waits for it (rAthena close).</summary>
    ValueTask<ApiResult> Close(CallContext ctx);
    /// <summary>Ends the session without a close button (rAthena end after next / close2).</summary>
    ApiResult End(CallContext ctx);
    ApiResult Cutin(CallContext ctx, TextBytes image, int position);
    /// <summary>Shows the close button and waits for it; the session stays open and the script goes on (rAthena close2).</summary>
    ValueTask<ApiResult> CloseButton(CallContext ctx);
    /// <summary>
    /// Ends the session without telling the client (rAthena script end: script_detach_state clears npc_id and
    /// sends nothing). A step still waiting gets SessionClosed.
    /// </summary>
    ApiResult Release(CallContext ctx);
}

public interface IPlayerApi
{
    ApiResult<PlayerInfo> Get(CallContext ctx, int charId);
    ApiResult<PlayerInfo> GetByName(CallContext ctx, string name);
    ApiResult<IReadOnlyList<int>> Online(CallContext ctx);
    /// <summary>
    /// map_id2sd(account id) for scripts (attachrid, isloggedin, bindatcmd): the character id the account has online,
    /// NotFound when the account is not online. One lookup in the online index, not a scan of Online (0.44).
    /// </summary>
    ApiResult<int> CharOfAccount(CallContext ctx, int accountId);
    /// <summary>
    /// checkidle: seconds since the online character's last action that battle_config.idletime_option counts (walking,
    /// skills, items, attacks, chat, sitting, emotions, dropping, commands, NPC answers); NotFound when offline. (0.47)
    /// </summary>
    ApiResult<long> IdleSeconds(CallContext ctx, int charId);
    /// <summary>
    /// checkidlehom / checkidlemer (0.48): seconds since the online character's last action that
    /// idletime_hom_option / idletime_mer_option counts while hom_idle_no_share / mer_idle_no_share is on. The clock starts
    /// at 0 (the Unix epoch) at login, like rAthena's, so it is large until the first such action. Player is the same as
    /// IdleSeconds(ctx, charId). NotFound when offline.
    /// </summary>
    ApiResult<long> IdleSeconds(CallContext ctx, int charId, IdleClock clock);
    /// <summary>Stats, points, death state and inventory of an online character; NotFound when offline.</summary>
    ApiResult<PlayerDetail> GetDetail(CallContext ctx, int charId);
    /// <summary>
    /// pc_readparam: a script parameter (enum _sp, e.g. 119 BaseJob, 120 BaseClass, 21 Sex, 56 Upper) of an online character;
    /// NotFound when offline. Types the server does not keep read 0, like rathena's default case.
    /// </summary>
    ApiResult<long> ReadParam(CallContext ctx, int charId, int type);
    /// <summary>
    /// pc_has_permission: whether the online character's group in conf/groups.yml has the permission (enum
    /// e_pc_permission, 0 PC_PERM_TRADE .. 30 PC_PERM_TRADE_UNCONDITIONAL; e.g. 10 PC_PERM_WARP_ANYWHERE "any_warp").
    /// NotFound when offline, InvalidArgument outside that range. Since 0.37.
    /// </summary>
    ApiResult<bool> HasPermission(CallContext ctx, int charId, int permission);
    /// <summary>
    /// permission_add (on) / permission_remove (off): sets or clears one permission (same range as HasPermission) on the
    /// online character only, on top of its group's; lasts until the character logs out. NotFound when offline,
    /// InvalidArgument outside the range. Since 0.38.
    /// </summary>
    ApiResult SetPermission(CallContext ctx, int charId, int permission, bool on);

    // ---- writes (M2). All act on ctx.Subject: NoSubject without one. ----

    /// <summary>
    /// status_heal: positive amounts heal up to the maximum, negative amounts damage (and can kill, like
    /// status_damage). A dead player is not healed. The value is the HP + SP actually healed.
    /// </summary>
    ApiResult<int> Heal(CallContext ctx, int hp, int sp);
    /// <summary>
    /// status_heal(sd, 0, 0, ap, 1) for the healap script command (script.cpp:6024-6033): a positive amount heals AP up to
    /// the maximum, a negative one takes it (status_damage). A dead player gets nothing. The value is the AP healed.
    /// Since 0.32.
    /// </summary>
    ApiResult<int> HealAp(CallContext ctx, int ap);
    /// <summary>
    /// Heal the way atcommand @heal does it (atcommand.cpp:1397-1412): the same as <see cref="Heal"/>, and a negative HP
    /// amount is also shown as a hit on the player itself (clif_damage DMG_ENDURE, which turns the player with
    /// unit_setdir). Same permission as Heal. Since 0.23.
    /// </summary>
    ApiResult<int> HealAsCommand(CallContext ctx, int hp, int sp);
    /// <summary>status_kill (atcommand @die/@kill): Unavailable when already dead.</summary>
    ApiResult Kill(CallContext ctx);
    /// <summary>status_revive with the given percent of max HP / SP: Unavailable when not dead; InvalidArgument outside 0..100.</summary>
    ApiResult Revive(CallContext ctx, int hpPercent, int spPercent);
    /// <summary>
    /// Sets the base level the way atcommand @blvl does (status and trait points follow, exp goes to 0). The level is
    /// clamped to 1..the job's maximum; Unavailable when that leaves it unchanged; InvalidArgument below 1. Value = new level.
    /// <paramref name="notice"/> (0.48): a line for the calling GM's own character (Caller.AccountId online) or, from a script (0.51), the online subject, sent where
    /// ACMD_FUNC(baselevelup) sends "Base level raised." / "lowered.": after the level-up effect of a rise, before the
    /// status recalculation of a fall, ahead of the status updates. Not sent when the level does not change or the
    /// caller is neither a GM with a character online nor a script with an online subject.
    /// </summary>
    ApiResult<int> SetBaseLevel(CallContext ctx, int level, string? notice = null);
    /// <summary>Same as SetBaseLevel for the job level (atcommand @jlvl; skill points follow); the notice goes before the
    /// job level updates like ACMD_FUNC(joblevelup)'s "Job level raised." / "lowered." (0.48).</summary>
    ApiResult<int> SetJobLevel(CallContext ctx, int level, string? notice = null);
    /// <summary>
    /// pc_getzeny for amount &gt; 0 (capped at MAX_ZENY), pc_payzeny for amount &lt; 0 (NotEnoughZeny when short,
    /// nothing taken). InvalidArgument for 0. Value = zeny afterwards.
    /// </summary>
    ApiResult<int> AddZeny(CallContext ctx, int amount);
    /// <summary>
    /// atcommand @allstats: adds amount to each of STR..LUK within 1..job maximum; amount 0 raises all six to the maximum.
    /// Unavailable when no stat changed. Value = how many stats changed.
    /// </summary>
    ApiResult<int> AdjustAllStats(CallContext ctx, int amount);
    /// <summary>
    /// atcommand @trait_all: adds amount to each of POW..CRT within 0..max_trait_parameter (bypass_max_stat lifts it to
    /// 32767 for a given amount); amount 0 raises all six to the maximum. NotFound when the character is not a 4th class;
    /// Unavailable when no stat changed. Value = how many stats changed. Since 0.39.
    /// </summary>
    ApiResult<int> AdjustAllTraits(CallContext ctx, int amount);
    /// <summary>
    /// atcommand @clonestat: pc_resetstate on the subject, then the online character fromCharId's STR..LUK (and POW..CRT
    /// when the subject is a 4th class) copied within the subject's maximum (bypass_stat_onclone: 32767). NotFound when
    /// that character is offline. Value = the stats that were over the maximum (msg 737 lines), in rAthena's order.
    /// Since 0.39.
    /// </summary>
    ApiResult<IReadOnlyList<StatCloneLimit>> CloneStats(CallContext ctx, int fromCharId);
    /// <summary>
    /// atcommand @str/@agi/@vit/@int/@dex/@luk and @pow/@sta/@wis/@spl/@con/@crt: adds amount to one stat (stat 0 STR ..
    /// 5 LUK within 1..job maximum, 6 POW .. 11 CRT within 0..max_trait_parameter; the group permission bypass_max_stat
    /// lifts the maximum to 32767). InvalidArgument for amount 0 or another stat; NotFound for a trait stat when the
    /// character is not a 4th class; Unavailable when the stat did not change. Value = the new stat.
    /// </summary>
    ApiResult<int> AdjustStat(CallContext ctx, int stat, int amount);
    /// <summary>atcommand @killable: toggles sd->state.killable (anyone may attack the player). Value = killable now.</summary>
    ApiResult<bool> ToggleKillable(CallContext ctx);
    /// <summary>
    /// atcommand @noask (0.42): toggles sd->state.noask; while on, trade, party, guild, alliance, opposition and friend
    /// requests to the subject are turned down (clif_noask_sub). Value = noask now. NoSubject without an online subject.
    /// </summary>
    ApiResult<bool> ToggleNoAsk(CallContext ctx);
    /// <summary>
    /// atcommand @feelreset / @hatereset: pc_resetfeel / pc_resethate (the PC_FEEL_* or PC_HATE_MOB_* variables to 0).
    /// Unavailable when the player is not a Star Gladiator.
    /// </summary>
    ApiResult ResetFeelHate(CallContext ctx, bool hate);
    /// <summary>atcommand @itemreset: deletes every stack that is not equipped. Value = stacks deleted.</summary>
    ApiResult<int> ResetItems(CallContext ctx);
    /// <summary>
    /// pc_addfame (atcommand @addfame, script addfame): adds count fame points (negative takes them, the total stays within
    /// 0..1,000,000,000), tells the client and updates the fame list. Unavailable when the class has no fame list
    /// (Blacksmith, Alchemist and Taekwon lines only). The points are read with ReadParam type 59 (SP_FAME). Since 0.26.
    /// </summary>
    ApiResult AddFame(CallContext ctx, int count);
    /// <summary>pc_famerank (script getfamerank): the place 1..10 in the fame list of the class, 0 when not listed or the class has none. Since 0.26.</summary>
    ApiResult<int> FameRank(CallContext ctx);
}

/// <summary>Monsters (rathena monster / killmonster, mob_once_spawn).</summary>
public interface IMonsterApi
{
    /// <summary>Mob id from an AegisName, a number or a name (atcommand @monster lookup order); NotFound otherwise.</summary>
    ApiResult<int> Find(CallContext ctx, string idOrName);
    /// <summary>
    /// mobdb_searchname (mob.cpp:262-306): the first monster, in mob_db's walking order, whose AegisName, name or Japanese
    /// name equals the text (case ignored; one with no exp and no spawn only by AegisName). No AegisName-first step, so a
    /// name several monsters share can give another id than <see cref="Find"/> (@showmobs). NotFound otherwise. Since 0.40.
    /// </summary>
    ApiResult<int> SearchName(CallContext ctx, string name);
    /// <summary>
    /// One-time monsters that do not respawn. NotFound for an unknown map or monster, InvalidArgument for amount &lt; 1,
    /// NoSubject when X/Y ask for "next to the subject" without one. Value = unit ids of the monsters spawned.
    /// </summary>
    ApiResult<IReadOnlyList<int>> Spawn(CallContext ctx, MonsterSpawn spawn);
    /// <summary>
    /// atcommand @killmonster (drops = true: status_zap, rewards given) / @killmonster2 (drops = false: status_kill,
    /// no drops or exp). Value = monsters killed.
    /// </summary>
    ApiResult<int> KillAll(CallContext ctx, string map, bool drops);
    /// <summary>Monsters alive on a map; NotFound for an unknown map.</summary>
    ApiResult<IReadOnlyList<MonsterInfo>> List(CallContext ctx, string map);
    /// <summary>
    /// rathena killmonster: status_kill every monster of the map whose event label is eventLabel, or with eventLabel
    /// null ("All") every monster without a spawn line. runEvents false strips the label first (state.npc_killmonster),
    /// so its event does not run. Value = monsters killed (-1 when called from another map's actor: the kill is queued
    /// on that map, maps never wait for each other); NotFound for an unknown map.
    /// </summary>
    ApiResult<int> KillScripted(CallContext ctx, string map, string? eventLabel, bool runEvents);
    /// <summary>rathena killmonsterall: status_kill every monster of the map; runEvents false clears their event labels first. Value as KillScripted.</summary>
    ApiResult<int> KillEverything(CallContext ctx, string map, bool runEvents);
    /// <summary>rathena mobcount: alive monsters of the map whose event label is eventLabel ("all" counts every monster). NotFound for an unknown map.</summary>
    ApiResult<int> CountByEvent(CallContext ctx, string map, string eventLabel);
    /// <summary>CountByEvent without blocking the caller's actor: counted on the map's own queue (PRD §5.12).</summary>
    ValueTask<ApiResult<int>> CountByEventAsync(CallContext ctx, string map, string eventLabel);
    /// <summary>
    /// The mob_db entry of a monster (rathena getmonsterinfo): by aegisName (case-insensitive, mobdb_search_aegisname)
    /// when given, otherwise by mobId. NotFound when there is none.
    /// </summary>
    ApiResult<MonsterTemplate> Template(CallContext ctx, int mobId, string? aegisName = null);
    /// <summary>
    /// mob_clone_spawn: a clone of an online character. Value = the clone's unit id. NotFound for an unknown map or a
    /// character not online; Unavailable when the clone cannot be made (a dead character as a friendly slave, no free
    /// clone id, no cell to spawn on). Since 0.27.
    /// </summary>
    ApiResult<int> Clone(CallContext ctx, MonsterClone spec);
    /// <summary>
    /// mob_countslave: monsters on the online character's map whose master is that character (its clones and summons).
    /// NotFound when the character is not online. Since 0.28.
    /// </summary>
    ApiResult<int> CountSlaves(CallContext ctx, int charId);
    /// <summary>
    /// atcommand @showmobs: a white cross on the subject's minimap (clif_viewpoint, npc id 1) for each monster of mobId on
    /// the subject's map, leaving out slaves, summons and monsters waiting to respawn. Value = how many were marked.
    /// NoSubject without an online subject. Since 0.39.
    /// </summary>
    ApiResult<int> ShowOnMinimap(CallContext ctx, int mobId);
}

/// <summary>Maps and the server as a whole (read only).</summary>
public interface IWorldApi
{
    ApiResult<MapInfo> GetMap(CallContext ctx, string map);
    /// <summary>
    /// @mapinfo's data for a map (rathena ACMD_FUNC(mapinfo)): counts, the per-skill damage rates, the nosave point and
    /// the player, NPC and chat room lists, read on the map's own queue. NotFound for an unknown map. Since 0.43.
    /// </summary>
    ValueTask<ApiResult<MapReport>> MapReportAsync(CallContext ctx, string map);
    ApiResult<ServerInfo> Info(CallContext ctx);
    /// <summary>
    /// @reloadbarterdb (atcommand.cpp:4560-4567, barter_db.reload): the barter NPCs go away, npc/barters.yml is read again
    /// and its NPCs come back with the stock kept in table barter. Unavailable when no NPCs are loaded. (0.49)
    /// </summary>
    Task<ApiResult> ReloadBarterDbAsync(CallContext ctx);
    /// <summary>Players on the map inside x0..x1, y0..y1 (rathena getareausers). NotFound for an unknown map.</summary>
    ApiResult<int> UsersInArea(CallContext ctx, string map, int x0, int y0, int x1, int y1);
    /// <summary>UsersInArea without blocking the caller's actor: counted on the map's own queue (PRD §5.12).</summary>
    ValueTask<ApiResult<int>> UsersInAreaAsync(CallContext ctx, string map, int x0, int y0, int x1, int y1);
    /// <summary>
    /// rathena setmapflag / removemapflag (value 0) for a flag number of enum e_mapflag. The value is stored; what the
    /// flag does is up to the systems that read it. Removing MF_SKILL_DAMAGE also drops the map's 'skill_damage'
    /// rates (map.cpp:4963-4965). NotFound for an unknown map, InvalidArgument for a flag out of range.
    /// </summary>
    ApiResult SetMapFlag(CallContext ctx, string map, int flag, int value);
    /// <summary>rathena getmapflag: the stored value, 0 when unset. NotFound for an unknown map.</summary>
    ApiResult<int> GetMapFlag(CallContext ctx, string map, int flag);
    /// <summary>
    /// rathena getmapflag(map, MF_SKILL_DAMAGE, type) (map_getmapflag_sub, map.cpp:4705-4718): types 0-3 (SKILLDMG_PC,
    /// MOB, BOSS, OTHER) give the 'skill_damage' mapflag's "all" rate for that target, 5 (SKILLDMG_CASTER) its caster
    /// mask, any other type the flag itself. NotFound for an unknown map. Since 0.32.
    /// </summary>
    ApiResult<int> GetSkillDamageMapFlag(CallContext ctx, string map, int type);
    /// <summary>battle_get_value: a battle_config value by name (conf/battle/*.conf); NotFound when it is not set.</summary>
    ApiResult<int> BattleFlag(CallContext ctx, string name);
    /// <summary>pc_jobid2mapid: the bit-coded job tree id (e_mapid) of a job; -1 for an unknown job.</summary>
    ApiResult<long> JobMapId(CallContext ctx, int job);
    /// <summary>
    /// jobcanentermap / pc_job_can_entermap: whether a job (with this GM group level) may enter the map, after
    /// job_noenter_map.txt. NotFound for an unknown map.
    /// </summary>
    ApiResult<bool> JobCanEnterMap(CallContext ctx, string map, int jobId, int groupLevel);
}

/// <summary>Where an announce goes, seen from its source unit (rathena bc_all, bc_map, bc_area, bc_self).</summary>
public enum BroadcastTarget { All, Map, Area, Self }

/// <summary>Broadcasts (§5.4 Broadcast; rathena announce, mapannounce, areaannounce).</summary>
public interface IBroadcastApi
{
    /// <summary>
    /// clif_broadcast / clif_broadcast2 to target around sourceUnit (an NPC or a player's account id). sourceUnit 0 sends to
    /// every client (intif_broadcast). NotFound when the source is not on a map.
    /// </summary>
    ApiResult Announce(CallContext ctx, BroadcastMessage message, BroadcastTarget target, int sourceUnit);
    /// <summary>Every player on the map. NotFound for an unknown map.</summary>
    ApiResult MapAnnounce(CallContext ctx, string map, BroadcastMessage message);
    /// <summary>Every player on the map inside x0..x1, y0..y1. NotFound for an unknown map.</summary>
    ApiResult AreaAnnounce(CallContext ctx, string map, int x0, int y0, int x1, int y1, BroadcastMessage message);
}

public interface IMovementApi
{
    /// <summary>Moves the subject. X = Y = 0 picks a random free cell (rAthena warp "map",0,0).</summary>
    ValueTask<ApiResult> Warp(CallContext ctx, MapPosition to);
    /// <summary>
    /// pc_setpos(charId, to, clearType) for any online character (the GM commands @go, @load, @recall ...): clearType is
    /// clr_type (0 CLR_OUTSIGHT, 2 CLR_RESPAWN, 3 CLR_TELEPORT); a cell outside the map or 0,0 is a random cell. Value =
    /// e_setpos: 0 SETPOS_OK, 1 SETPOS_MAPINDEX (no such map, or no cell to stand on), 3 SETPOS_AUTOTRADE (the character
    /// autotrades with a shop open and is not moved). NotFound when the character is offline. Since 0.39.
    /// </summary>
    ValueTask<ApiResult<int>> WarpPlayer(CallContext ctx, int charId, MapPosition to, int clearType);
    ApiResult SetSavePoint(CallContext ctx, MapPosition at);
    /// <summary>
    /// mapwarp: the players on fromMap to toMap x,y; type 1 only members of guild id, 2 only members of party id, else
    /// everyone. Value = how many were sent. NotFound when either map is unknown.
    /// </summary>
    ApiResult<int> MapWarp(CallContext ctx, string fromMap, string toMap, int x, int y, int type, int id);
}

public sealed record WeightCheck(bool Fits, int Weight, int MaxWeight, int FreeSlots);

/// <summary>Items of the subject (rAthena countitem, getitem, delitem, checkweight).</summary>
public interface IInventoryApi
{
    /// <summary>countitem: how many the subject has, without rented ones.</summary>
    ApiResult<int> Count(CallContext ctx, int itemId);
    /// <summary>Item id from a number or an AegisName (rAthena item_db); NotFound otherwise.</summary>
    ApiResult<int> FindItem(CallContext ctx, string idOrName);
    /// <summary>The item_db entry of an item id (getitemname, the stack check of getitem). NotFound for an unknown id.</summary>
    ApiResult<ItemInfo> ItemInfo(CallContext ctx, int itemId);
    /// <summary>
    /// ItemDatabase::create_item_link of a plain item (itemdb.cpp:1283-1382): the &lt;ITEML&gt; tag with feature.itemlink on,
    /// else the name with the slots of equipment. NotFound for an unknown id. (0.49)
    /// </summary>
    ApiResult<string> ItemLink(CallContext ctx, int itemId);
    ApiResult<WeightCheck> CheckWeight(CallContext ctx, IReadOnlyList<ItemAmount> items);
    /// <summary>Overweight, InventoryFull or NotFound (unknown item) leave the inventory unchanged.</summary>
    ApiResult Give(CallContext ctx, ItemAmount item);
    /// <summary>NotEnoughItems leaves the inventory unchanged; otherwise takes what is not worn, refined or carded first (delitem).</summary>
    ApiResult Take(CallContext ctx, ItemAmount item);
}

public interface IAdminApi
{
    ApiResult Kick(CallContext ctx, int charId);
    ApiResult<IReadOnlyList<PlayerInfo>> Who(CallContext ctx);
    /// <summary>
    /// @commands / @charcommands (atcommand.cpp:10032-10128): the lines atcommand_commands_sub shows the subject, from msg
    /// 273 to msg 274: the commands its group may use (atcommand_db's order, 70-character lines) and the bindatcmd commands
    /// its group level reaches, in their binding order. (0.51)
    /// </summary>
    ApiResult<IReadOnlyList<string>> CommandList(CallContext ctx, bool charCommands);
    /// <summary>
    /// @hide: toggles OPTION_INVISIBLE on the subject through clif_changeoption (a disguised player's copy included).
    /// Value = true when now hidden. <paramref name="noticeHidden"/> / <paramref name="noticeShown"/> (0.51): the line for
    /// the calling GM's own character (from a script: the online subject), sent before the packets as rAthena does (atcommand.cpp:1135, 1151).
    /// </summary>
    ApiResult<bool> Hide(CallContext ctx, string? noticeHidden = null, string? noticeShown = null);
    /// <summary>
    /// @trade &lt;name&gt; (atcommand.cpp:7755-7775): trade_traderequest from the subject to an online character, on its map
    /// or another one (a group with the trade command trades from afar and across maps, trade.cpp:79-84). The answer
    /// is the trade packets; NotFound when the character is offline. (0.53)
    /// </summary>
    ApiResult Trade(CallContext ctx, int charId);
    /// <summary>
    /// @refresh (atcommand.cpp:7951-7956): clif_refresh on the subject - the map, inventory, stats and everything around
    /// sent again; a chat room is left, a trade cancelled, a buying store closed, a disguise put on again and an open
    /// storage listed again. (0.54)
    /// </summary>
    ApiResult Refresh(CallContext ctx);
    /// <summary>
    /// @refreshall (atcommand.cpp:7958-7969): clif_refresh on every online player. Value = players refreshed. From a map
    /// actor the other maps' refreshes are posted, not waited for. (0.54)
    /// </summary>
    ApiResult<int> RefreshAll(CallContext ctx);
    /// <summary>
    /// @mute: the subject (the GM, when online) gets ZC_ACK_GIVE_MANNER_POINT 0, the player 5; a manner above the player's
    /// lowers it by manner and starts SC_NOCHAT, else the manner becomes 0 and SC_NOCHAT ends; then
    /// ZC_NOTIFY_MANNER_POINT_GIVEN with the GM's name. NotFound when the player is offline; NotPermitted for a GM whose
    /// group level is below the player's. (0.47)
    /// </summary>
    ApiResult Mute(CallContext ctx, int charId, int manner);
    /// <summary>@unmute: manner 0 and SC_NOCHAT ends. NotFound when offline; Unavailable when the player is not muted. (0.47)</summary>
    ApiResult Unmute(CallContext ctx, int charId);
    /// <summary>
    /// @mutearea: every other player of group level 0 within AREA_SIZE of the subject loses minutes of manner, then gets
    /// SC_NOCHAT while it is negative (or loses it). Value = how many players were changed. (0.47)
    /// </summary>
    ApiResult<int> MuteArea(CallContext ctx, int minutes);
    /// <summary>
    /// @macrochecker (atcommand.cpp:11441-11483): starts the macro detector on every player of the map (the subject's map
    /// when <paramref name="mapName"/> is empty) but the subject, players of the same or a higher group level and
    /// autotraders, and sends the subject ZC_GM_CHECKER. Value.Result is e_macro_checker_result: 1 MF_NOMACROCHECKER,
    /// 2 within macrochecker_delay of the map's last check, 3 unknown map, 4 started; Value.Count the players counted
    /// (also when db/captcha_db.yml has no image, as in rAthena). NoSubject without the GM online. (0.52)
    /// </summary>
    ApiResult<MacroCheckerResult> MacroChecker(CallContext ctx, string mapName);
    /// <summary>
    /// Script macro_detector (script.cpp:27543-27560): pc_macro_reporter_process on the subject with the server as the
    /// reporter. Nothing happens without images or while a check runs. NoSubject when the subject is offline. (0.52)
    /// </summary>
    ApiResult StartMacroDetector(CallContext ctx);
    /// <summary>
    /// pc_jail (pc.cpp:15671-15701) on an online character, as @jail (minutes int.MaxValue: no end), @jailfor (minutes)
    /// and @unjail / @discharge (0) do it: a positive time starts SC_JAILED (or changes the minutes of a running one),
    /// which sends the character to sec_pri 49,75 or 24,75 and keeps where it came from; 0 or less ends SC_JAILED, which
    /// sends it back there. The macro detector's jail is the same pc_jail. NotFound when offline; NotPermitted for a GM
    /// whose group level is below the character's. (0.56)
    /// </summary>
    ApiResult Jail(CallContext ctx, int charId, int minutes);
    /// <summary>
    /// SC_JAILED val1 of an online character (@jailtime, atcommand.cpp:5693-5722): the minutes left, int.MaxValue for no
    /// end, 0 or less when it was not jailed with a time. Unavailable when the character is not jailed; NotFound when
    /// offline. (0.56)
    /// </summary>
    ApiResult<int> JailTime(CallContext ctx, int charId);
}

/// <summary>@macrochecker's answer (IAdminApi.MacroChecker). (0.52)</summary>
public sealed record MacroCheckerResult(int Result, int Count);

/// <summary>
/// Status modifiers and recovery (§5.4 Status; rathena bonus..bonus5, itemheal, percentheal). sc_start and
/// sc_end come with status changes (M6).
/// </summary>
public interface IStatusApi
{
    /// <summary>
    /// pc_bonus..pc_bonus5 for the subject while its status is being calculated (an equipment, card or ammo
    /// script run by status_calc_pc). Unavailable outside a calculation: rathena keeps such a bonus only until
    /// the next status_calc_pc, so it has no lasting effect. NotFound for a bonus type the server does not know yet.
    /// </summary>
    ApiResult AddModifier(CallContext ctx, StatusModifier modifier);
    /// <summary>
    /// autobonus (kind 1, on attack), autobonus2 (2, when hit), autobonus3 (3, on skill use) for the subject while its status
    /// is being calculated: the item whose script runs gives the equip positions. flag is the battle flag (BF_*) or, for
    /// kind 3, the skill id. Success also when rathena skips it (no rate, duration or position, or already added);
    /// Unavailable outside a calculation; NotFound for an unknown skill id; InvalidArgument for another kind.
    /// </summary>
    ApiResult AddAutoBonus(CallContext ctx, int kind, string script, int rate, long durationMs, int flag, string? otherScript);
    /// <summary>
    /// petautobonus (kind 1, on attack), petautobonus2 (2, when hit), petautobonus3 (3, on skill use): the same for the
    /// subject's pet that is out, kept with the pet (pd->autobonus). Success also when rathena skips it (no rate or duration,
    /// or the same bonus script already there); NoSubject without a pet; NotFound for an unknown skill id;
    /// InvalidArgument for another kind. (0.25)
    /// </summary>
    ApiResult AddPetAutoBonus(CallContext ctx, int kind, string script, int rate, long durationMs, int flag, string? otherScript);
    /// <summary>pc_itemheal: heal with the item-use bonuses (VIT/INT, bAddItemHealRate...); value = HP + SP healed.</summary>
    ApiResult<int> ItemHeal(CallContext ctx, int itemId, int hp, int sp);
    /// <summary>pc_percentheal: rates in percent of max HP/SP (-100..100; negative damages). Value = HP + SP healed.</summary>
    ApiResult<int> PercentHeal(CallContext ctx, int hpRate, int spRate);
    /// <summary>
    /// areapercentheal: pc_percentheal for every player in the area of the map (corners inclusive, either order).
    /// Runs on the map's queue; NotFound for an unknown map.
    /// </summary>
    ApiResult AreaPercentHeal(CallContext ctx, string mapName, int x0, int y0, int x1, int y1, int hpRate, int spRate);
}

/// <summary>Skills (§5.4 Skill): item skills here; jobs, learned skills and status changes in Skills.cs (M6).</summary>
public partial interface ISkillApi
{
    /// <summary>
    /// itemskill: the subject may cast a skill once at the given level (skill = name such as "AL_TELEPORT" or a number).
    /// The client is told to cast it (ZC_AUTORUN_SKILL); keepRequirement makes the cast pay the skill's usual costs.
    /// NotFound for an unknown skill.
    /// </summary>
    ApiResult ItemSkill(CallContext ctx, string skill, int level, bool keepRequirement = false);
}

/// <summary>Where npctalk sends its text (rathena send_target of buildin_npctalk: bc_area, bc_map, bc_all, bc_self).</summary>
public enum NpcTalkTarget { Area, Map, All, Self }

/// <summary>NPC units (§5.4 Npc).</summary>
public interface INpcApi
{
    /// <summary>
    /// npctalk: the NPC says message over its head (ZC_NPC_CHAT). NpcId 0 is the calling NPC. Color is RGB as scripts
    /// write it. Self needs a subject. NotFound for an NPC that is not on a map.
    /// </summary>
    ApiResult Talk(CallContext ctx, int npcId, TextBytes message, NpcTalkTarget target, int color);
    /// <summary>emotion: unitId shows an emotion to everyone around it; 0 is the calling NPC. NotFound when not on a map.</summary>
    ApiResult Emotion(CallContext ctx, int unitId, int type);
    /// <summary>An NPC by unit id (also warps and shops; not yet on a loaded map is fine). NotFound otherwise.</summary>
    ApiResult<NpcInfo> Get(CallContext ctx, int npcId);
    /// <summary>Get read on the NPC's map queue without blocking the caller's actor (PRD §5.12).</summary>
    ValueTask<ApiResult<NpcInfo>> GetAsync(CallContext ctx, int npcId);
    /// <summary>npc_name2id: the unit id of the NPC with this unique name. NotFound otherwise.</summary>
    ApiResult<int> Find(CallContext ctx, string exName);
    /// <summary>
    /// npc_enable_target: show, hide or cloak an NPC (rathena enablenpc, disablenpc, hideonnpc, hideoffnpc, cloakonnpc,
    /// cloakoffnpc). charId above 0 with a cloak view changes it for that player only (Unavailable when offline).
    /// </summary>
    ApiResult SetView(CallContext ctx, int npcId, NpcView view, int charId);
    /// <summary>
    /// clif_specialeffect: unitId (an NPC, a monster or a player's account id; 0 the calling NPC) shows effect type to
    /// target (Area, Map or All around the unit; Self = only the subject). NotFound when the unit is not on a map.
    /// </summary>
    ApiResult Effect(CallContext ctx, int unitId, int type, NpcTalkTarget target);
    /// <summary>
    /// classchange: the NPC (0: the calling NPC) looks like classId to the area, or to the subject alone when self is
    /// true (ZC_NPCSPRITE_CHANGE; nothing is sent for a player job). NotFound for no such NPC on a map; NoSubject for
    /// self without a subject.
    /// </summary>
    ApiResult ClassChange(CallContext ctx, int npcId, int classId, bool self);
}

/// <summary>The whole API as one object (what a caller gets).</summary>
public interface IGameApi
{
    IDialogApi Dialog { get; }
    IPlayerApi Player { get; }
    IMovementApi Movement { get; }
    IInventoryApi Inventory { get; }
    IAdminApi Admin { get; }
    IMonsterApi Monster { get; }
    IWorldApi World { get; }
    IStatusApi Status { get; }
    ISkillApi Skill { get; }
    INpcApi Npc { get; }
    IBroadcastApi Broadcast { get; }
    IGameEvents Events { get; }
    // M5 systems (M5Systems.cs)
    IAchievementApi Achievement { get; }
    /// <summary>Cash points, the cash shop and the bank (M5Systems.cs; since 0.45, replacing CashShop and Bank).</summary>
    IEconomyApi Economy { get; }
    [Obsolete("Use Economy (Game API 0.45); removed in 1.0.")]
    ICashShopApi CashShop => Economy;
    [Obsolete("Use Economy (Game API 0.45); removed in 1.0.")]
    IBankApi Bank => Economy;
    IClanApi Clan { get; }
    IFamilyApi Family { get; }
    // M3 quests and storage (QuestsStorage.cs)
    IQuestApi Quest { get; }
    IStorageApi Storage { get; }
    /// <summary>Memorial dungeons (Instances.cs).</summary>
    IInstanceApi Instance { get; }
    /// <summary>Pets (Pets.cs).</summary>
    IPetApi Pet { get; }
    /// <summary>Item windows: enchant, enchant grade, reform, Laphine, roulette, random options (ItemUi.cs).</summary>
    IItemUiApi ItemUi { get; }
    /// <summary>Guilds (Guilds.cs).</summary>
    IGuildApi Guild { get; }
    /// <summary>Guild castles and the WoE switches (Castles.cs).</summary>
    ICastleApi Castle { get; }
    /// <summary>Homunculi and mercenaries (Companions.cs).</summary>
    IHomunculusApi Homunculus { get; }
    IMercenaryApi Mercenary { get; }
    /// <summary>Parties and friend lists (Social.cs; since 0.45, replacing Party and Friend).</summary>
    ISocialApi Social { get; }
    [Obsolete("Use Social (Game API 0.45); removed in 1.0.")]
    IPartyApi Party => Social;
    [Obsolete("Use Social (Game API 0.45); removed in 1.0.")]
    IFriendApi Friend => Social;
    /// <summary>Cart, vending, buying stores, mail and refining (Market.cs).</summary>
    IMarketApi Market { get; }
    /// <summary>Script variables by name: character, account and server scopes (Variables.cs).</summary>
    IVariablesApi Variables { get; }
    /// <summary>Units and players for script commands: exp, action blocks, progress bars, unit data (Units.cs).</summary>
    IUnitApi Unit { get; }
    /// <summary>Duels, battlegrounds and NPC waiting rooms (PvpBattle.cs).</summary>
    IDuelApi Duel { get; }
    IBattlegroundApi Battleground { get; }
    IWaitingRoomApi WaitingRoom { get; }
}
