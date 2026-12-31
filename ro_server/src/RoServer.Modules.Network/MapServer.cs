// Map server connection: entering (clif_parse_WantToConnection, pc_authok,
// clif_parse_LoadEndAck), walking, talking, whispering, leaving
// (upstream/rathena/src/map/clif.cpp). Each request that changes map state is
// posted to that map's actor; the connection itself only reads and sends.
using System.Buffers.Binary;
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core;
using RoServer.Core.Api;
using RoServer.Core.Data;
using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Quests;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

public sealed partial class MapServer(ServerConfig config, GameWorld world, AuthRegistry auth, ICharStore chars, IPlayerStore players,
    IGmCommandDispatcher gm, GameApiFacade api) : IPacketInjector
{
    internal sealed class Session
    {
        public Player? Player;
        public MapTicket? Ticket;
        public bool ConnectNew = true;
        public bool Restarting;
        /// <summary>
        /// True from CZ_NOTIFY_ACTORINIT until its map job has placed the player (map.Add). rathena runs
        /// clif_parse_LoadEndAck in one go, so the next packet always finds the player on the map; here the job runs
        /// on the map queue while this connection keeps reading, and a packet the client sends right after the first
        /// entry packet (ZC_INVENTORY_*, ZC_MAPPROPERTY_R2...) would otherwise be dropped by the OnMap check. Packets
        /// let through while this is set are posted to the same queue, so they run after the job, in order.
        /// </summary>
        public volatile bool LoadEndPending;
        public readonly HashSet<ushort> Unhandled = [];
        /// <summary>One packet at a time: the connection's own and an injected one (MapServer.Inject.cs).</summary>
        public readonly SemaphoreSlim Gate = new(1, 1);
    }

    private readonly SocialPackets _social = new(world); // parties, friends, chat rooms (M4)

    /// <summary>The characters that are leaving and the background saves (FlushAsync).</summary>
    private readonly RunningTasks _running = new();
    private long _lostLogouts;

    public async Task HandleAsync(PacketConnection conn)
    {
        var s = new Session();
        _connections[conn.Id] = (conn, s); // MCP inject_packet (MapServer.Inject.cs)
        try
        {
            await conn.RunAsync(bytes => OnPacketInOrder(conn, s, bytes));
        }
        finally
        {
            _connections.TryRemove(conn.Id, out _);
            if (!KeepAutotrader(s)) await _running.Add(LeaveAsync(s)); // @autotrade: the character stays (MapServer.Autotrade.cs)
        }
    }

    private async Task OnPacket(PacketConnection conn, Session s, byte[] bytes)
    {
        var id = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        if (s.Player is null)
        {
            if (id == CzEnter2.PacketId) await OnEnter(conn, s, CzEnter2.Decode(bytes));
            else conn.Close();
            return;
        }
        await Router.DispatchAsync(new MapPacketContext(conn, s, s.Player, id, bytes));
    }

    /// <summary>CZ_NOTIFY_ACTORINIT: clif_parse_LoadEndAck on the player's map queue.</summary>
    private void LoadEnd(MapPacketContext c)
    {
        var (s, p) = (c.Session, c.Player);
        var connectNew = s.ConnectNew;
        s.ConnectNew = false;
        s.LoadEndPending = true;
        if (!Post(p, map =>
        {
            if (p.OnMap) { s.LoadEndPending = false; return; }
            if (p.Rewarp) // clif_parse_LoadEndAck (clif.cpp:10761-10765): clif_changemap to where the player is now headed
            {
                p.Rewarp = false;
                s.ConnectNew = connectNew; // returns before sd->state.connect_new is cleared (clif.cpp:11181): the next LoadEnd is still the first
                s.LoadEndPending = false;
                p.Send(new ZcNpcackMapmove { MapName = System.Text.Encoding.ASCII.GetBytes(map.ClientName + ".gat"), X = (ushort)p.X, Y = (ushort)p.Y });
                return;
            }
            var changeMap = p.ChangeMap || connectNew; // sd->state.changemap, cleared at the end of clif_parse_LoadEndAck (clif.cpp:11182)
            p.ChangeMap = false;
            var fleeBefore = p.Status.Flee; // b_status before EnterSequence.LoadEnd recalculates on the new map
            if (changeMap) p.FleeMap = map.Name; // the FLEE penalty of this map from now on (StatusCalcPort.MapFleePenalty)
            EnterSequence.LoadEnd(p, world.Data, connectNew, changeMap, spawn: () =>
            {
                world.Guilds.LoadEnd(p, connectNew); // guild_send_memberinfoshort before clif_spawn (Social/GuildService.cs)
                Core.Battle.WarpInvincibility.Set(map, p); // pc_setinvincibletimer before clif_spawn (clif.cpp:10802)
                map.Add(p, spawned: true); // map_addblock, clif_spawn, clif_getareachar (clif.cpp:10807-10847)
            });
            s.LoadEndPending = false; // after OnMap is true (read in the opposite order in MapPacketRouter.DispatchAsync)
            world.Social.LoadEnd(map, p, connectNew); // party_send_movemap, clif_party_hp, friends' login toggle
            Combat.LoadEndDeath(map, p); // clif_parse_LoadEndAck: a dead player is shown dead again
            Core.Battle.Pvp.LoadEnd(map, p); // clif_parse_LoadEndAck: users_pvp, the PvP ranking timer (Core/Battle/Pvp.cs)
            world.Battlegrounds.LoadEnd(map, p); // clif_parse_LoadEndAck: clif_bg_hp (Core/Battle/Battlegrounds.cs)
            PetPort.LoadEnd(map, p, world.Data, connectNew, changeMap, world.NewUnitId); // the pet follows (Core/Units/PetPort.cs)
            Core.Items.Cart.OnLoadEnd(p, world.Data); // clif_parse_LoadEndAck: the cart list once, its count and icon
            if (connectNew) Core.Status.ScData.ApplyLoaded(map, p); // chrif_load_scdata: the saved status changes (Core/Status/ScData.cs)
            if (connectNew) Core.Skills.TaekwonSkills.KnowledgeOnLogin(map, p); // SG_KNOWLEDGE on a felt map (clif.cpp:10930-10935)
            Core.Skills.SummonerSkills.PassiveStatuses(map, p); // the first status_calc_pc ran before the player was on the map
            if (connectNew) Core.Status.BonusScripts.ApplyLoaded(map, p, world.Data); // chrif_bsdata_received (Core/Status/BonusScripts.cs)
            // npc_script_event(sd, NPCE_LOGIN) closes the connect_new part (clif.cpp:10974-10976), before the changemap part:
            // an OnPCLoginEvent's ZC_CLOSE_DIALOG comes before ZC_PARTY_CONFIG (live batches 27, 32, 44; order46)
            if (connectNew) api.Bus.Publish(new PlayerLogin(p.CharId, p.AccountId, p.Character.Name));
            else api.LoadEnd(p.CharId); // abort currently running script (clif.cpp:11002-11011)
            if (changeMap) EnterSequence.ChangeMapConfig(p, world.Data, world.CharVariables); // sd->state.changemap: clif_partyinvitationstate .. clif_reputation_list (clif.cpp:11014-11041)
            // bg_flee_penalty / gvg_flee_penalty: status_calc_bl(SCB_FLEE) when the previous or this map has one (clif.cpp:11049-11054)
            // (a login already had the map in its first calculation, so nothing changes then)
            var fleeDue = changeMap && !connectNew && p.Status.Flee != fleeBefore;
            if (fleeDue && StatusCalcPort.FleeRefreshOnMapChange(p, world.Data.Battle))
            {
                EnterSequence.Par(p, Sp.Flee1, p.Status.Flee);
                fleeDue = false;
            }
            if (changeMap) world.Battlegrounds.ChangeMap(map, p); // MAPTYPE_BATTLEFIELD and the score (clif.cpp:11070-11075)
            if (changeMap) Core.Status.StatusDisabled.ClearOnChangeMap(map, p); // status_change_clear_onChangeMap (clif.cpp:11089)
            Core.World.Walls.SendTo(world, p); // map_iwall_get (clif.cpp:11090)
            // status_calc_pc: some conditions depend on the map, so recalculate on a map change (clif.cpp:11091)
            if (changeMap) Core.Status.StatusNotify.Recalc(p, world.Data);
            // EnterSequence.LoadEnd already took the new map's FLEE, so the Recalc above sees no change: send it as
            // status_calc_pc would (live batch 44, bgw: out of a battleground through the entry point, pmap is not one)
            if (fleeDue && p.Status.Flee != fleeBefore) EnterSequence.Par(p, Sp.Flee1, p.Status.Flee);
            HomunculusPort.OwnerEntered(map, p, world.Data, connectNew); // clif_parse_LoadEndAck: homunculus and mercenary (Core/Units)
            MercenaryPort.OwnerEntered(map, p, world.Data);
            ElementalPort.OwnerEntered(map, p); // clif.cpp:10892-10900
            Core.Skills.SkillUsave.LoadEnd(map, p); // state.warping ends, skill_usave_trigger when alive (clif.cpp:10767, 11163)
            Core.World.Weather.Check(map, p); // clif_weather_check (clif.cpp:11147), before the NPC touch
            map.NpcTouchOnLoad(p); // clif_parse_LoadEndAck: CELL_CHKNPC -> npc_touch_area_allnpc, else areanpc.clear()
            // npc_script_event(sd, NPCE_LOGIN) on the first load, NPCE_LOADMAP on every load (pc.cpp, clif.cpp)
            if (connectNew) QuestPort.PcLogin(p, world.Data); // intif_parse_questlog -> quest_pc_login
            QuestInfo.Reinit(p); // clif_parse_LoadEndAck (clif.cpp:11172-11173): pc_show_questinfo_reinit + pc_show_questinfo
            QuestInfo.Show(p);
            EnterSequence.LoadEndDirection(p, world.Data, connectNew); // spawn_direction (clif.cpp:10985, 11157)
            if (Core.Items.MailState.Of(p).Unread > 0) Core.Items.Mail.Icon(p); // clif.cpp:11174-11178: sd->mail.inbox.unread -> clif_Mail_new
            api.Bus.Publish(new PlayerMapLoaded(p.CharId, map.Name, p.X, p.Y));
            if (!connectNew) SaveInBackground(p, map); // §3.2 #8: changing maps also saves
            world.Guilds.LoadEndNotice(p, connectNew); // clif_guild_notice at the end of clif_parse_LoadEndAck
            Core.Skills.GuildActiveSkills.RefreshAuras(map, p); // Guild Aura Init (clif.cpp:11117-11124)
            p.ConnectNew = false; // sd->state.connect_new = 0 (clif.cpp:11181)
        })) s.LoadEndPending = false; // no map to post to
    }

    /// <summary>pc_respawn: HP/SP by pc_setrestartvalue, then to the save point; ZC_RESURRECTION if that fails.</summary>
    private async Task RespawnAsync(Player p)
    {
        if (p.Map is not { } map) return;
        if (!await map.Actor.Ask(() =>
            {
                if (p.Map != map) return false;
                // pc_dead closed the dialog already (pc_close_npc(sd, 2)); one opened since (a script's attachrid onto the
                // dead player) goes too, before the warp, as the save point warp does not go through Movement.Warp
                api.CloseNpc(p.CharId, CancelReason.Warped, closeButton: false);
                return Combat.PrepareRespawn(map, p);
            })) return;
        var c = p.Character;
        if (!await world.WarpAsync(p, c.SaveMap, c.SaveX, c.SaveY, clrtype: VanishType.OutOfSight)) // pc_respawn(sd, CLR_OUTSIGHT) (clif.cpp:11842)
            Post(p, m => Combat.Resurrection(m, p));
    }

    /// <summary>Posts job to the player's map queue; false when the player has no map.</summary>
    private static bool Post(Player p, Action<MapInstance> job)
    {
        var map = p.Map ?? p.PendingMap;
        if (map is null) return false;
        map.Actor.Post(() => { if ((p.Map ?? p.PendingMap) == map) job(map); });
        return true;
    }

    private async Task OnEnter(PacketConnection conn, Session s, CzEnter2 req)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var steps = new List<(string, long)>(8);
        void Step(string name) => steps.Add((name, clock.ElapsedMilliseconds));
        var ticket = auth.TakeMap((int)req.Aid, (int)req.Gid, req.AuthCode, req.Sex);
        if (ticket is null)
        {
            conn.Send(new ScNotifyBan { ErrorCode = 0 }); // clif_authfail_fd(fd, 0)
            conn.Close();
            return;
        }
        if (world.OnlineByAccount(ticket.AccountId) is { } old)
        {
            old.Send(new ScNotifyBan { ErrorCode = 2 }); // someone else logged in with this account
            old.Client.Disconnect();
            for (var i = 0; i < 50 && world.OnlineByAccount(ticket.AccountId) is not null; i++) await Task.Delay(20);
        }
        Step("old");
        var ch = await chars.GetAsync(ticket.CharId);
        Step("char");
        if (ch is null) { conn.Close(); return; }
        // chmapif_parse_reqauth, auth ok: char_set_char_online writes last_login again (char_mapif.cpp:1077, char.cpp:121-124)
        await chars.SetLastLoginAsync(ch.CharId);
        var map = world.Map(ch.LastMap);
        if (map is null || !map.Cells.Walkable(ch.LastX, ch.LastY))
        {
            // Unknown map or blocked cell: go to the save point, then the configured start (pc_setpos fallback).
            map = world.Map(ch.SaveMap) ?? world.Map(config.StartMap)!;
            (ch.LastMap, ch.LastX, ch.LastY) = map.Name == world.Map(ch.SaveMap)?.Name
                ? (ch.SaveMap, ch.SaveX, ch.SaveY)
                : (config.StartMap, (short)config.StartX, (short)config.StartY);
        }
        if (map.InstanceId == 0 && world.MapFlags.On(map.Name, Core.World.MapFlags.NoSave)
            && !string.Equals(ch.LastMap, "sec_pri", StringComparison.OrdinalIgnoreCase)) // MAP_JAIL keeps its prisoners
        {
            // pc_lastpoint_special (pc.cpp:1977-2008, from pc_authok pc.cpp:2218): a last point on a MF_NOSAVE map (the
            // flag may have come after the logout, or the row was written by hand) goes to the map's return point, or
            // with "SavePoint" to the character's save point.
            if (world.MapFlags.NoSavePoints.TryGetValue(Core.World.GameWorld.MapName(map.Name).ToLowerInvariant(), out var back)
                && world.Map(back.Map) is { } backMap && backMap.Cells.Walkable(back.X, back.Y))
                (map, ch.LastMap, ch.LastX, ch.LastY) = (backMap, back.Map, (short)back.X, (short)back.Y);
            else
            {
                map = world.Map(ch.SaveMap) ?? world.Map(config.StartMap)!;
                (ch.LastMap, ch.LastX, ch.LastY) = map.Name == world.Map(ch.SaveMap)?.Name
                    ? (ch.SaveMap, ch.SaveX, ch.SaveY)
                    : (config.StartMap, (short)config.StartX, (short)config.StartY);
            }
        }
        var p = new Player(new ConnectionClient(conn), ticket.AccountId, ticket.GroupId, ch) { PendingMap = map };
        if (map.InstanceId > 0 && !world.Instances.MayReconnect(p, map))
        {
            // pc_setpos_lastpoint (instance_allow_reconnect): not the instance's owner any more, or it is gone: save point
            map = world.Map(ch.SaveMap) ?? world.Map(config.StartMap)!;
            (ch.LastMap, ch.LastX, ch.LastY) = map.Name == world.Map(ch.SaveMap)?.Name
                ? (ch.SaveMap, ch.SaveX, ch.SaveY)
                : (config.StartMap, (short)config.StartX, (short)config.StartY);
            p = new Player(new ConnectionClient(conn), ticket.AccountId, ticket.GroupId, ch) { PendingMap = map };
        }
        await players.LoadAsync(p);
        Step("load");
        var (cartType, cartItems) = await world.Market.LoadCartAsync(ch.CharId); // cart type and container 1 (Persistence/MarketStore.cs)
        Step("cart");
        Core.Items.Cart.Load(p, world.Data, cartType, cartItems);
        if (!world.TryAddOnline(p))
        {
            conn.Send(new ScNotifyBan { ErrorCode = 8 }); // already online
            conn.Close();
            return;
        }
        s.Player = p;
        s.Ticket = ticket;
        if (map.InstanceId > 0) world.Instances.AddUsers(map.InstanceId, p.CharId); // pc_setpos on login: instance_addusers
        await world.Social.LoginAsync(p); // pc_authok: friend list, party_member_joined
        Step("social");
        PreventLogout.Touch(p, PreventLogout.Trigger.Login, world.Data.Battle, world.Clock.NowMs); // pc_setnewpc (pc.cpp:1453-1454)
        EnterSequence.Authok(p, world.Clock.NowMs, world.Data);
        Step("authok");
        if (clock.ElapsedMilliseconds >= SlowEnterMs) // where a slow CZ_ENTER2 -> ZC_ACCEPT_ENTER spent its time (G6, 2026-12-12)
            Console.Error.WriteLine($"map: slow enter {ch.Name}: {string.Join(", ", steps.Select(s => $"{s.Item1} {s.Item2}"))} ms");
        await world.Guilds.MemberJoinedAsync(p); // pc_authok: guild_member_joined
        // The char server's answers before CZ_NOTIFY_ACTORINIT (pc_reg_received, pc.cpp:2354-2514): the inventory
        // (status_calc_pc SCO_FIRST), the mail inbox (intif_Mail_requestinbox), the achievements
        // (intif_parse_achievements -> clif_achievement_update + list_all, intif.cpp:2219-2220) and the status
        // changes (pc_scdata_received -> clif_weight_limit). The player is on no map yet: nothing else touches it.
        EnterSequence.InventoryReceived(p, world.Data);
        Core.Items.Mail.LoadInbox(world, p, refresh: false, await world.Market.InboxAsync(p.CharId));
        // The achievement check runs achievement condition scripts and belongs on the map queue; posted now, it runs
        // (and reaches the client) before the CZ_NOTIFY_ACTORINIT job, which is posted only when that packet arrives.
        void Loaded()
        {
            world.Achievements.OnLoaded(p);
            if ((p.Map ?? p.PendingMap) is { } rm && rm.Actor.IsCurrent) Core.Items.Rentals.Check(p, rm); // pc_scdata_received: pc_inventory_rentals (pc.cpp:14792)
            EnterSequence.WeightLimit(p, world.Data);
        }
        if (!Post(p, _ => Loaded())) Loaded();
        Console.WriteLine($"map: {ch.Name} ({ch.CharId}) entering {ch.LastMap} {ch.LastX},{ch.LastY}");
    }

    // clif_parse_GlobalMessage / clif_process_message: the text must start with "<name> : ".
    private async Task OnChat(Player p, string text)
    {
        text = text.TrimEnd('\0');
        var prefix = p.Character.Name + " : ";
        if (!text.StartsWith(prefix, StringComparison.Ordinal)) return;
        var message = text[prefix.Length..];
        // @ / # commands (is_atcommand type 1): Gm/GmChatDispatcher.cs; false is normal chat
        if (await gm.TryHandleChatAsync(p, message)) return;
        if ((ScriptUnits.BlockOf(p) & ScriptUnits.PcBlockChat) != 0) return; // no "chatting" while muted (PCBLOCK_CHAT)
        var bytes = Encoding.Latin1.GetBytes(text);
        Post(p, map =>
        {
            if (map.Data is { } data && StatusChange.HasState(data, p, "NoChat")) return; // sc.cant.chat (clif.cpp:10558-10559)
            if (Manner.Blocks(p, Manner.NoChat)) return; // SC_NOCHAT's NoChatCond with MANNER_NOCHAT (status.cpp:5698-5713)
            PlayerIdle.Touch(p, PlayerIdle.Chat, map.Data?.Battle); // clif_process_message (clif.cpp:10567-10568)
            Core.Social.ChatRooms.GlobalMessage(map, p, new ZcNotifyChat { Gid = (uint)p.Id, Message = bytes }); // CHAT_WOS or AREA_CHAT_WOC
            p.Send(new ZcNotifyPlayerchat { Message = bytes });
        });
    }

    /// <summary>clif_parse_UseSkillToId / ToPos: PCBLOCK_SKILL answers MSI_BUSY; a progress bar (WIP_DISABLE_SKILLITEM) ignores the request.</summary>
    private static bool SkillAllowed(Player p)
    {
        if ((ScriptUnits.BlockOf(p) & ScriptUnits.PcBlockSkill) != 0) { p.Send(new ZcMsg { MsgId = NpcClick.MsiBusy }); return false; }
        return !ScriptUnits.HasProgress(p);
    }

    /// <summary>
    /// CZ_REQ_GIVE_MANNER_POINT (clif_parse_GMReqNoChat, clif.cpp:15034-15060): the client's right-click mute. Type 0 gives
    /// the points back (negative minutes), type 2 (self mute) is ignored, an unknown account id does nothing; the rest is
    /// "@mute &lt;value&gt; &lt;name&gt;" run as if the player typed it (is_atcommand type 1), so groups.yml, MF_NOCOMMAND and
    /// SC_NOCHAT's MANNER_NOCOMMAND apply and the answers are the command's.
    /// </summary>
    private async Task OnGiveMannerPoint(Player p, CzReqGiveMannerPoint r)
    {
        int value = r.Point; // RFIFOW
        if (r.Type == 0) value = -value;
        if (r.Type == 2) return; // a crafted packet, or a client self-muting (the GM check is commented out in rAthena)
        if (world.OnlineByAccount((int)r.Aid) is not { } dst) return; // map_id2sd
        await gm.TryHandleChatAsync(p, $"@mute {value} {dst.Character.Name}"); // atcommand_symbol (conf/battle/gm.conf:18; ro_server only knows @)
    }

    // clif_parse_WisMessage / clif_wis_message / clif_wis_end (result 0 sent, 1 not online).
    private void OnWhisper(Player p, CzWhisper w)
    {
        // clif_process_message: is_atcommand swallows the line under MANNER_NOCOMMAND, sc.cant.chat drops it (clif.cpp:10555-10559)
        if (Manner.Blocks(p, Manner.NoCommand | Manner.NoChat)) return;
        PlayerIdle.Touch(p, PlayerIdle.Chat, world.Data.Battle); // clif_process_message (clif.cpp:10567-10568)
        var name = Encoding.Latin1.GetString(w.Receiver).TrimEnd('\0');
        var target = world.OnlineByName(name);
        if (target is null || target == p)
        {
            p.Send(new ZcAckWhisper { Result = 1, Cid = 0 });
            return;
        }
        target.Send(new ZcWhisper
        {
            SenderGid = (uint)p.AccountId,
            Sender = Encoding.Latin1.GetBytes(p.Character.Name),
            IsAdmin = (byte)(world.Data.Groups.Level(p.GroupId) == 99 ? 1 : 0), // clif_wis_message: pc_get_group_level(ssd) == 99 (clif.cpp:7011-7018)
            Message = w.Message,
        });
        p.Send(new ZcAckWhisper { Result = 0, Cid = (uint)target.CharId });
    }

    private const int LogoutSaveAttempts = 5;
    private const int SlowEnterMs = 2000;

    private async Task LeaveAsync(Session s)
    {
        if (s.Player is not { } p) return;
        p.LeavingServer = true; // from here a jail only moves the saved position (Core/Status/Jail.cs)
        api.Dialogs.Cancel(p.CharId, CancelReason.Disconnected);
        // map_quit: clan_member_left (map.cpp:2259-2260) before instance_delusers (2313-2314), so the clan's online count
        // goes out before the instance status (live batch 43); the PlayerLogout handler's call then finds nothing to do
        world.Clans.MemberLeft(p);
        world.Instances.PlayerQuit(p); // map_quit: instance_delusers
        var map = p.Map ?? p.PendingMap;
        IPlayerSnapshot? snap = null;
        if (map is not null)
        {
            // The snapshot is taken on the map queue, right after the removal (review M16): a slow queue is
            // waited for, never bypassed; the player stays online (no second login) until the save is done.
            var ask = map.Actor.Ask(() =>
            {
                var onMap = p.Map == map;
                // map_quit: bg_team_leave(sd, true, true) (map.cpp:2253-2254) comes first; with the queue system it moves the
                // player to the entry point (CLR_TELEPORT), which is the position saved (live batch 41). Also for a player
                // still loading a map (bl.prev == nullptr there: pc_setpos tags a rewarp), so the save has the entry
                // point and the deserter status (code review round 5, R5-2)
                var quitTo = world.Battlegrounds.LeaveOnQuit(map, p);
                if (onMap) Core.Status.StatusChange.EndOnQuit(map, p); // map_quit: NoSave statuses end before the removal (map.cpp:2269-2292)
                if (onMap && p.Map == map) map.Remove(p, VanishType.Retired);
                MacroDetector.Disconnect(map, p); // map_quit: pc_macro_detector_disconnect before chrif_save (map.cpp:2328)
                if (s.ConnectNew is false) api.Bus.Publish(new PlayerLogout(p.CharId, p.AccountId, p.Character.Name)); // NPCE_LOGOUT
                p.PendingMap = quitTo; // sd->m: the entry point LeaveOnQuit moved the player to, else no map any more
                var saved = players.Capture(p, quitTo ?? map); // the map's clock for the time left of cooldowns and statuses
                // unit_free_pc after chrif_save: status_change_clear(bl, 1), heard by the area the player left (unit.cpp:4039),
                // or the area of the entry point for a battleground member (sd->m, x, y there; code review round 5, R5-5)
                if (onMap)
                    try { Core.Status.StatusChange.ClearOnQuit(map, p); }
                    catch (Exception ex) { Console.Error.WriteLine($"map: {p.Character.Name}: status clear on quit failed: {ex.Message}"); }
                p.PendingMap = null;
                return saved;
            });
            try { snap = await ask.WaitAsync(TimeSpan.FromSeconds(5)); }
            catch (TimeoutException)
            {
                Console.Error.WriteLine($"map: {p.Character.Name}: remove is slow, still waiting for {map.Name}");
                try { snap = await ask; }
                catch (Exception ex) { Console.Error.WriteLine($"map: {p.Character.Name}: remove failed: {ex.Message}"); }
            }
            catch (Exception ex) { Console.Error.WriteLine($"map: {p.Character.Name}: remove failed: {ex.Message}"); }
        }
        snap ??= players.Capture(p); // on no map queue any more: nothing else touches the player
        // a cross-map trade was deciding when the player left (Core/Items/Trade.Remote.cs): the logout save waits for the
        // outcome, then the player's side is settled (taken back when aborted) and the snapshot taken again
        if (Core.Items.Trade.Unsettled(p) is { } trade)
        {
            var committed = false;
            try { committed = await trade; }
            catch (Exception ex) { Console.Error.WriteLine($"map: {p.Character.Name}: trade outcome failed: {ex.Message}"); }
            if (Core.Items.Trade.SettleAway(p, world.Data, committed)) snap = players.Capture(p);
        }
        world.DynamicNpcsLogout(p); // unit_free: the character's dynamic NPCs are unloaded (unit.cpp:3994-4010)
        world.Guilds.Logout(p); // unit_free: guild_send_memberinfoshort(sd, 0)
        world.Social.Logout(p); // party_send_logout, the friends' offline toggle
        ScriptUnits.Forget(p); // a waiting progressbar ends as cancelled
        try
        {
            // review M16: retry a failed logout save before the player is dropped (the data would fall back
            // to the last autosave).
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await players.SaveAsync(snap);
                    break;
                }
                catch (Exception ex) when (attempt < LogoutSaveAttempts)
                {
                    Console.Error.WriteLine($"save: {p.Character.Name}: logout save failed (attempt {attempt}), retrying: {ex.Message}");
                    await Task.Delay(TimeSpan.FromMilliseconds(500 << attempt));
                }
                catch (Exception ex)
                {
                    Interlocked.Increment(ref _lostLogouts);
                    Console.Error.WriteLine($"save: {p.Character.Name}: LOGOUT SAVE LOST after {attempt} attempts: {ex.Message}");
                    break;
                }
            }
        }
        finally
        {
            world.RemoveOnline(p);
            players.Unload(p.CharId); // script variables: the last save is done
            Core.Status.BonusScripts.Free(p); // unit_free (unit.cpp:4035-4036), after the save
            Core.Status.AutoBonus.Free(p); // unit_free: pc_delautobonus without restore (unit.cpp:3936-3938)
            Core.Skills.SpiritCharms.Free(p); // unit_free: pc_delspiritcharm (unit.cpp:3985)
        }
        if (s.Restarting && s.Ticket is { } t) auth.Reissue(t);
        Console.WriteLine($"map: {p.Character.Name} left");
    }

    /// <summary>Takes a snapshot on the player's map queue (call there) and writes it without blocking the queue.
    /// <paramref name="then"/> runs after the snapshot is applied, on the queue that owns the player (GameWorld.SaveThen).</summary>
    internal void SaveInBackground(Player p, MapInstance map, Action? then = null)
    {
        // a cross-map trade not settled yet (Core/Items/Trade.Remote.cs): save once it is, on the queue that owns the player
        if (Core.Items.Trade.Unsettled(p) is { } trade)
        {
            trade.ContinueWith(_ =>
            {
                if ((p.Map ?? p.PendingMap) is { } owner) owner.Actor.Post(() => { if ((p.Map ?? p.PendingMap) == owner) SaveInBackground(p, owner, then); });
            }, TaskScheduler.Default);
            return;
        }
        var snap = players.Capture(p);
        _running.Add(Task.Run(async () =>
        {
            try
            {
                await players.SaveAsync(snap);
                (p.Map ?? p.PendingMap ?? map).Actor.Post(() =>
                {
                    snap.Apply();
                    then?.Invoke();
                });
            }
            catch (Exception ex) { Console.Error.WriteLine($"save: {p.Character.Name}: {ex.Message}"); }
        }));
    }

    /// <summary>
    /// clif_ping_timer (rathena clif.cpp:22513-22517), started by do_init_clif when PACKETVER_MAIN_NUM >= 20190403
    /// (clif.cpp:25885-25891): every ping_timer_inverval seconds (conf/battle/client.conf, the key is spelled so;
    /// 0 or less: no timer) each player's connection is checked by PingIdle.
    /// </summary>
    public async Task PingTimerAsync(CancellationToken stop)
    {
        var interval = world.Data.Battle.Get("ping_timer_inverval", 30);
        if (interval <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(interval));
        try
        {
            while (await timer.WaitForNextTickAsync(stop)) PingIdle(world.Clock.NowMs);
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// map_foreachpc(clif_ping_timer_sub, gettick()) (clif.cpp:22495-22511): ZC_PING_LIVE (clif_ping, clif.cpp:22477-22493)
    /// to each player whose connection is open and PingDue. Returns how many were sent.
    /// </summary>
    internal int PingIdle(long tick)
    {
        var pingTime = world.Data.Battle.Get("ping_time", 20);
        var sent = 0;
        foreach (var (conn, s) in _connections.Values)
        {
            if (s.Player is null || conn.IsClosed) continue; // a map_session_data with session_isActive(fd)
            if (!PingDue(conn.LastWriteUnixSeconds, pingTime, tick)) continue;
            conn.Send(new ZcPingLive());
            sent++;
        }
        return sent;
    }

    /// <summary>
    /// clif.cpp:22506 as written: session[fd]->wdata_tick + battle_config.ping_time &lt; tick. wdata_tick is time(nullptr)
    /// in seconds (socket.cpp:438, 952) while tick is gettick() in milliseconds and ping_time (20) is added as is, so
    /// the test does not measure idleness: it holds once gettick() passes the Unix time in seconds (about 1.77e9 ms,
    /// some 20.5 days of the tick's clock), and from then on for every connection. Ported unchanged; this server's tick
    /// counts from its own start (Core/Time.cs SystemClock), rathena's from the host's boot (timer.cpp:147-166).
    /// </summary>
    internal static bool PingDue(long wdataTickSeconds, int pingTime, long tickMs) => wdataTickSeconds + pingTime < tickMs;

    /// <summary>Saves every player on a map every interval (PRD §3.2 #8; rathena map_athena.conf autosave_time).</summary>
    public async Task AutosaveAsync(TimeSpan interval, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stop))
                await SaveAllAsync();
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// Saves every player in game; the number saved. waitForTrades (the stop, R7-3): a player in a cross-map trade that
    /// is still deciding is saved once the trade settled (its outcome, then the settlement posted to the player's map
    /// queue), instead of being skipped for the next autosave that will not come. A player who is leaving is on no map any
    /// more and is skipped: LeaveAsync saves it (FlushAsync waits for that).
    /// </summary>
    public async Task<int> SaveAllAsync(bool waitForTrades = false)
    {
        const int TradeWaits = 3;
        var saved = 0;
        foreach (var p in world.Online.ToList())
        {
            for (var wait = 0; ; wait++)
            {
                // review M16: players between maps are saved too (on the queue that owns them, PendingMap), so the
                // save on shutdown does not skip someone who was warping.
                if ((p.Map ?? p.PendingMap) is not { } map) break;
                try
                {
                    // a cross-map trade not settled yet is skipped (Core/Items/Trade.Remote.cs): the trade's own write saves it
                    var (snap, trade) = await map.Actor.Ask(() => (p.Map ?? p.PendingMap) != map ? (null, null)
                        : Core.Items.Trade.Unsettled(p) is { } unsettled ? (null, unsettled) : (players.Capture(p), (Task<bool>?)null));
                    if (snap is not null)
                    {
                        await players.SaveAsync(snap);
                        (p.Map ?? p.PendingMap ?? map).Actor.Post(snap.Apply);
                        saved++;
                        break;
                    }
                    if (!waitForTrades || trade is null || wait >= TradeWaits) break;
                    await trade.WaitAsync(TimeSpan.FromSeconds(10)); // then the settlement is queued before the next Ask
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"autosave: {p.Character.Name}: {ex.Message}");
                    break;
                }
            }
        }
        return saved;
    }

    /// <summary>
    /// Waits for the characters that are leaving (LeaveAsync with the logout save: a connection the listener gave up on,
    /// or an offline vendor, which has none) and for the background saves. Returns the logout saves lost since the start.
    /// </summary>
    public async Task<long> FlushAsync()
    {
        await _running.DrainAsync();
        return Interlocked.Read(ref _lostLogouts);
    }
}
