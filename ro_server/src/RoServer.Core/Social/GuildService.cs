// Guilds: what rathena splits between the map server (src/map/guild.cpp) and the char server
// (src/char/int_guild.cpp), run in one process. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/guild.cpp:219-232 guild_sd_check, 576-621 guild_getavailablesd .. guild_makemember,
//    624-686 guild_payexp_timer_sub, guild_send_xy_timer_sub, guild_send_dot_remove, 783-922
//    guild_check_member, guild_recv_noinfo, guild_recv_info, 1073-1101 guild_member_joined,
//    1385-1457 guild_send_memberinfoshort, guild_recv_memberinfoshort, 1681-1722 guild_payexp,
//    guild_getexp
//  - src/char/int_guild.cpp:335-541 inter_guild_fromsql, 637-735 inter_guild_CharOnline/CharOffline,
//    871-929 guild_calcinfo, 1261-1270 mapif_parse_GuildInfo, 1366-1418
//    mapif_parse_GuildChangeMemberInfoShort, 1516-1619 mapif_parse_GuildMemberInfoChange (GMI_EXP)
//  - src/map/intif.cpp:1728-1790 intif_parse_GuildBasicInfoChanged / GuildMemberInfoChanged
//
// One process, one copy. rathena's map copy of a guild lags its char copy: the map only sees a
// change when the char server sends it, and guild_recv_info compares what it had ("before") with
// what arrives. Here each char-side step captures Before(g) where rathena's map copy would still
// hold the old values, then calls the map-side handler. Guild.MapKnown stands for "the map server
// has this guild in guild_db", which drives the guild_new branch of guild_recv_info.
//
// Threads (PRD §3.1 #2, ro-server-plan §5.3): guild state lives here, not on a map, and every read
// or write of it holds Sync. Code under the lock never waits on a map actor: packets go straight to
// the clients (IClient.Send is thread-safe) and anything that touches a map (area packets, items)
// is posted to that player's map actor. Database writes leave the lock as snapshots and run one at
// a time in the background (FlushAsync waits for them).
//
// Left out: battleground guilds (bg_id; guild_leave / guild_expulsion refuse during a battleground since local batch
// 29), channels (ally_tmpl), guild_block_skill (non-Renewal only), inter_guild save timers (each change is written at
// once instead). Guild auras are in Skills/GuildActiveSkills.cs, guild_npc_request_info in Api/GuildApiService.cs. The guildlock map flag and BOUND_GUILD items are handled as rathena does (guild_break since local batch 28,
// the other requests and guild_member_withdraw since batch 29). Since local batch 30: guild_trade_bound_cancel
// (Items/TradeState.BoundTrading), instance_block_invite / _leave / _expulsion / _leaderchange, the savepoint warp off the
// guild's instance map, @noask, a clan member can't be invited (or create a guild by packet), @changegm
// (ChangeGmCommand) and the WoE refusal of a master change.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Social;

public sealed partial class GuildService(GameWorld world)
{
    /// <summary>Guards every guild of this world and its players' Player.GuildState (one lock per world, Wave 0 P0-7).</summary>
    internal readonly object Sync = new();

    /// <summary>GUILD_SEND_XY_INTERVAL (guild.cpp:42) and GUILD_PAYEXP_INTERVAL (guild.cpp:43), milliseconds.</summary>
    public const int SendXyInterval = 5000;
    public const int PayExpInterval = 10000;
    public const int ItemIdEmperium = 714; // itemdb.hpp ITEMID_EMPERIUM

    private readonly Dictionary<int, Guild> _guilds = new();          // int_guild.cpp guild_db (and guild.cpp guild_db: MapKnown)
    private readonly Dictionary<int, (int GuildId, int AccountId, long Exp)> _expCache = new(); // guild_expcache_db by char id
    private Task _writes = Task.CompletedTask;

    /// <summary>Where guilds are saved; the host sets its PostgreSQL store, tests keep the in-memory one.</summary>
    public IGuildStore Store { get; set; } = new MemoryGuildStore();

    /// <summary>Errors of background writes (the host logs them).</summary>
    public Action<Exception> OnError { get; set; } = e => Console.Error.WriteLine($"guild: {e.Message}");

    private GuildDb Db => world.Data.Guilds;
    private BattleConfig Battle => world.Data.Battle;

    // ---- lookups --------------------------------------------------------------------------------

    /// <summary>guild_search: a guild the map side knows.</summary>
    public Guild? Find(int guildId)
    {
        lock (Sync) return MapSearch(guildId);
    }

    private Guild? MapSearch(int guildId) => _guilds.TryGetValue(guildId, out var g) && g.MapKnown ? g : null;

    /// <summary>guild_searchname.</summary>
    public Guild? FindByName(string name)
    {
        lock (Sync) return _guilds.Values.FirstOrDefault(g => g.MapKnown && g.Name == name);
    }

    /// <summary>Runs a read of guild state under the lock (API and script commands).</summary>
    public T Read<T>(Func<T> read)
    {
        lock (Sync) return read();
    }

    /// <summary>Waits until every write queued so far reached the store.</summary>
    public Task FlushAsync()
    {
        lock (Sync) return _writes;
    }

    /// <summary>inter_guild_tosql: a snapshot now, the write later (in order).</summary>
    private void Persist(Guild g)
    {
        var snap = GuildSnapshot.Of(g);
        var store = Store;
        _writes = _writes.ContinueWith(async _ =>
        {
            try { await store.SaveAsync(snap); }
            catch (Exception e) { OnError(e); }
        }, TaskScheduler.Default).Unwrap();
    }

    private void Background(Func<Task> write)
    {
        _writes = _writes.ContinueWith(async _ =>
        {
            try { await write(); }
            catch (Exception e) { OnError(e); }
        }, TaskScheduler.Default).Unwrap();
    }

    internal static void OnActor(Player p, Action<MapInstance> job)
    {
        var map = p.Map ?? p.PendingMap;
        map?.Actor.Post(() => { if ((p.Map ?? p.PendingMap) == map) job(map); });
    }

    /// <summary>
    /// OnActor, but at once when the caller already is on the player's map actor: an area packet then goes out in
    /// rathena's order, before what the same request sends next (live batch 32: guild_member_added's
    /// clif_guild_emblem_area comes before clif_guild_inviteack and the guild info, guild.cpp:1135-1145).
    /// </summary>
    internal static void OnActorNow(Player p, Action<MapInstance> job)
    {
        var map = p.Map ?? p.PendingMap;
        if (map is not null && map.Actor.IsCurrent) job(map);
        else OnActor(p, job);
    }

    /// <summary>clif_name_area: the player's name packet to everyone around (the guild and position names changed).</summary>
    internal void NameArea(Player sd) => OnActorNow(sd, map =>
    {
        if (!sd.OnMap) return;
        // PartyService.NamePacket adds the party name to GuildPackets.Name (clif_name fills both).
        map.SendArea(sd.X, sd.Y, world.Social.Parties.NamePacket(sd));
    });

    /// <summary>clif_guild_emblem_area.</summary>
    internal void EmblemArea(Player sd) => OnActorNow(sd, map =>
    {
        if (!sd.OnMap) return;
        IPacket packet;
        lock (Sync) packet = GuildPackets.EmblemArea(sd);
        map.SendArea(sd.X, sd.Y, packet);
    });

    /// <summary>clif_guild_position_selected (AREA).</summary>
    internal void PositionSelectedArea(Player sd) => OnActorNow(sd, map =>
    {
        if (!sd.OnMap) return;
        IPacket packet;
        lock (Sync) packet = GuildPackets.PositionSelected(sd);
        map.SendArea(sd.X, sd.Y, packet);
    });

    /// <summary>clif_displaymessage.</summary>
    internal static void DisplayMessage(Player sd, string text) =>
        sd.Client.Send(new ZcNotifyPlayerchat { Message = GuildPackets.B(text) });

    private Player? OnlineByAccount(int accountId) => world.OnlineByAccount(accountId);

    // ---- char side: load, calcinfo --------------------------------------------------------------

    /// <summary>guild_recv_info "before": the map copy's values that decide what gets resent.</summary>
    internal readonly record struct Before(short GuildLv, short MaxMember, int SkillPoint, int Members);

    internal static Before Capture(Guild g) => new(g.GuildLv, g.MaxMember, g.SkillPoint, g.MemberCount);

    /// <summary>inter_guild_fromsql: the guild from memory or the store (null when it does not exist).</summary>
    private async Task<Guild?> LoadAsync(int guildId)
    {
        lock (Sync) if (_guilds.TryGetValue(guildId, out var known)) return known;
        var load = await Store.LoadAsync(guildId);
        if (load is null) return null;
        lock (Sync)
        {
            if (_guilds.TryGetValue(guildId, out var known)) return known; // loaded meanwhile
            var g = FromLoad(load);
            g.Service = this;
            _guilds[guildId] = g;
            return g;
        }
    }

    private Guild FromLoad(GuildLoad load)
    {
        var s = load.Guild;
        var g = new Guild
        {
            GuildId = s.GuildId, Name = s.Name, Master = s.Master, GuildLv = s.GuildLv, ConnectMember = s.ConnectMember,
            MaxMember = s.MaxMember, AverageLv = s.AverageLv, Exp = s.Exp, NextExp = s.NextExp, SkillPoint = s.SkillPoint,
            Mes1 = s.Mes1, Mes2 = s.Mes2, EmblemLen = s.EmblemLen, EmblemId = s.EmblemId, EmblemData = s.EmblemData,
            LastLeaderChange = s.LastLeaderChange,
        };
        if (g.MaxMember > Guild.MaxGuild) g.MaxMember = Guild.MaxGuild;
        // Members in the order the query returns them (ORDER BY position): the master (position 0) comes first.
        var chars = load.Chars.ToDictionary(c => c.CharId);
        var i = 0;
        foreach (var m in s.Members.OrderBy(m => m.Position).ThenBy(m => m.CharId))
        {
            if (i >= g.MaxMember || !chars.TryGetValue(m.CharId, out var c)) continue;
            var gm = g.Members[i++];
            gm.AccountId = m.AccountId; gm.CharId = m.CharId; gm.Exp = m.Exp; gm.Position = m.Position;
            gm.Name = c.Name; gm.Hair = c.Hair; gm.HairColor = c.HairColor; gm.Gender = c.Gender; gm.Class = c.Class;
            gm.Lv = c.Lv; gm.LastLogin = c.LastLogin;
            gm.Online = (short)(world.OnlineByChar(m.CharId) is not null ? 1 : 0); // char.online
        }
        for (var p = 0; p < Guild.MaxPosition && p < s.Positions.Count; p++)
        {
            g.Positions[p].Name = s.Positions[p].Name;
            g.Positions[p].Mode = s.Positions[p].Mode;
            g.Positions[p].ExpMode = s.Positions[p].ExpMode;
        }
        for (var a = 0; a < Guild.MaxAlliance && a < s.Alliances.Count; a++)
        {
            g.Alliances[a].GuildId = s.Alliances[a].GuildId;
            g.Alliances[a].Opposition = s.Alliances[a].Opposition;
            g.Alliances[a].Name = s.Alliances[a].Name;
        }
        for (var e = 0; e < Guild.MaxExpulsion && e < s.Expulsions.Count; e++)
        {
            g.Expulsions[e].AccountId = s.Expulsions[e].AccountId;
            g.Expulsions[e].CharId = s.Expulsions[e].CharId;
            g.Expulsions[e].Name = s.Expulsions[e].Name;
            g.Expulsions[e].Mes = s.Expulsions[e].Mes;
        }
        for (var k = 0; k < GuildDb.MaxGuildSkill && k < s.SkillLv.Count; k++) g.SkillLv[k] = s.SkillLv[k];
        // inter_guild_fromsql: the master name comes from the master's character row.
        if (g.Members[0].AccountId > 0 && g.Members[0].Position == 0) g.Master = g.Members[0].Name;
        return g;
    }

    /// <summary>
    /// guild_calcinfo: level ups from exp, max_member from GD_EXTENSION, average level and online count.
    /// When level, max_member or skill points changed it sends the guild to the map side (mapif_guild_info)
    /// and returns true.
    /// </summary>
    internal bool CalcInfo(Guild g, Before mapBefore)
    {
        var before = Capture(g);
        if (g.GuildLv <= 0) g.GuildLv = 1;
        g.NextExp = Db.NextExp(g.GuildLv);
        while (g.Exp >= g.NextExp && g.NextExp > 0 && g.GuildLv < GuildDb.MaxGuildLevel)
        {
            g.Exp -= g.NextExp;
            g.GuildLv++;
            g.SkillPoint++;
            g.NextExp = Db.NextExp(g.GuildLv);
        }
        g.MaxMember = (short)Math.Min(16 + g.SkillLevel(GuildDb.SkillBase + 4) * 6, Guild.MaxGuild); // GD_EXTENSION
        int sum = 0, c = 0;
        short online = 0;
        for (var i = 0; i < g.MaxMember; i++)
        {
            var m = g.Members[i];
            if (m.AccountId <= 0) continue;
            if (m.Lv >= 0) { sum += m.Lv; c++; }
            if (m.Online != 0) online++;
        }
        g.AverageLv = (short)(c > 0 ? sum / c : 0);
        g.ConnectMember = online;
        if (g.MaxMember != before.MaxMember || g.GuildLv != before.GuildLv || g.SkillPoint != before.SkillPoint)
        {
            RecvInfo(g, mapBefore);
            return true;
        }
        return false;
    }

    // ---- map side: guild_recv_info --------------------------------------------------------------

    /// <summary>guild_sd_check: the member's player if online with this guild id; a mismatch is removed from the guild.</summary>
    private Player? SdCheck(Guild g, int accountId, int charId)
    {
        var sd = OnlineByAccount(accountId);
        if (sd is null || sd.CharId != charId) return null;
        if (sd.Character.GuildId != g.GuildId)
        {
            // intif_guild_leave: the char server handles it after this message.
            var id = g.GuildId;
            Background(() => { lock (Sync) CharLeave(id, accountId, charId, 0, "** Guild Mismatch **"); return Task.CompletedTask; });
            return null;
        }
        return sd;
    }

    /// <summary>guild_check_member: online players who claim the guild but are not in it lose it.</summary>
    private void CheckMember(Guild g)
    {
        foreach (var sd in world.Online)
        {
            if (sd.Character.GuildId != g.GuildId) continue;
            if (g.IndexOf(sd.AccountId, sd.CharId) < 0)
            {
                sd.GuildState.Guild = null;
                sd.Character.GuildId = null;
                sd.GuildState.EmblemId = 0;
            }
        }
    }

    /// <summary>guild_recv_noinfo.</summary>
    private void RecvNoInfo(int guildId)
    {
        foreach (var sd in world.Online)
            if (sd.Character.GuildId == guildId) sd.Character.GuildId = null;
    }

    /// <summary>guild_recv_info: the map side takes the guild and tells its online members what changed.</summary>
    internal void RecvInfo(Guild g, Before before)
    {
        var isNew = false;
        if (!g.MapKnown)
        {
            g.MapKnown = true;
            isNew = true;
            before = Capture(g);
            CheckMember(g);
            if (world.OnlineByName(g.Master) is { } master)
            {
                master.GuildState.MasterFlag = true;
                master.Client.Send(GuildPackets.MasterOrMember(master));
            }
        }
        var m = 0;
        for (var i = 0; i < g.MaxMember; i++)
        {
            var gm = g.Members[i];
            if (gm.AccountId > 0)
            {
                gm.Sd = SdCheck(g, gm.AccountId, gm.CharId);
                m++;
            }
            else gm.Sd = null;
        }
        var bm = before.Members;
        for (var i = 0; i < g.MaxMember; i++)
        {
            if (g.Members[i].Sd is not { } sd) continue;
            if (sd.GuildState.Guild != g)
            {
                sd.GuildState.Guild = g;
                NameArea(sd);
            }
            if (before.GuildLv != g.GuildLv || bm != m || before.MaxMember != g.MaxMember)
            {
                Send(sd, GuildPackets.BasicInfo(sd));
                Send(sd, GuildPackets.Emblem(g));
            }
            if (bm != m) Send(sd, GuildPackets.MemberList(sd));
            if (before.SkillPoint != g.SkillPoint) Send(sd, GuildPackets.SkillInfo(sd, Db));
            if (isNew)
            {
                Send(sd, GuildPackets.BasicInfo(sd)); // PACKETVER >= 20200902: the client needs it for alt+a
                Send(sd, GuildPackets.BelongInfo(sd));
                Send(sd, GuildPackets.Notice(sd));
                sd.GuildState.EmblemId = g.EmblemId;
            }
            ReqInfo(sd, g); // if (g->instance_id > 0) instance_reqinfo(sd, g->instance_id) (guild.cpp:904-905)
        }
    }

    private static void Send(Player sd, IPacket? packet)
    {
        if (packet is not null) sd.Client.Send(packet);
    }

    // ---- login and logout -----------------------------------------------------------------------

    /// <summary>
    /// pc_authok -> guild_member_joined. When the map side does not know the guild yet it asks the char side
    /// (guild_request_info -> mapif_parse_GuildInfo), which loads it (inter_guild_CharOnline marks the member
    /// online) and sends it back (guild_recv_info). Call after the player is online in the world.
    /// </summary>
    public async Task MemberJoinedAsync(Player sd)
    {
        if (sd.Character.GuildId is not { } guildId || guildId <= 0) return;
        lock (Sync)
        {
            if (MapSearch(guildId) is { } known)
            {
                Joined(sd, known);
                return;
            }
        }
        Guild? g;
        try { g = await LoadAsync(guildId); }
        catch (Exception e) { OnError(e); g = null; }
        lock (Sync)
        {
            if (g is null)
            {
                RecvNoInfo(guildId); // mapif_guild_noinfo
                return;
            }
            if (g.MapKnown)
            {
                Joined(sd, g); // another member's request got there first
                return;
            }
            var i = g.IndexOf(sd.AccountId, sd.CharId);
            if (i >= 0) g.Members[i].Online = 1; // inter_guild_CharOnline
            var before = Capture(g);
            if (!CalcInfo(g, before)) RecvInfo(g, before);
        }
    }

    /// <summary>guild_member_joined with the guild known to the map side.</summary>
    private void Joined(Player sd, Guild g)
    {
        if (sd.Character.Name == g.Master) sd.GuildState.MasterFlag = true;
        var i = g.IndexOf(sd.AccountId, sd.CharId);
        if (i == -1) sd.Character.GuildId = null;
        else
        {
            g.Members[i].Sd = sd;
            sd.GuildState.Guild = g;
            NameArea(sd);
        }
    }

    /// <summary>
    /// guild_send_memberinfoshort: clif_parse_LoadEndAck sends online=true before clif_spawn (connectNew on the
    /// first load after login), unit_free sends online=false at logout.
    /// </summary>
    public void MemberInfoShort(Player sd, bool online, bool connectNew)
    {
        lock (Sync)
        {
            if (sd.Character.GuildId is not > 0) return;
            if (sd.GuildState.Guild is not { } g) return;
            if (!online)
            {
                var i = g.IndexOf(sd.AccountId, sd.CharId);
                if (i >= 0) g.Members[i].Sd = null;
                CharMemberInfoShort(g, sd.AccountId, sd.CharId, false, sd.Character.BaseLevel, sd.Character.Class);
                return;
            }
            if (connectNew)
            {
                Send(sd, GuildPackets.BasicInfo(sd));
                Send(sd, GuildPackets.BelongInfo(sd));
                sd.GuildState.EmblemId = g.EmblemId;
            }
            CharMemberInfoShort(g, sd.AccountId, sd.CharId, true, sd.Character.BaseLevel, sd.Character.Class);
        }
    }

    /// <summary>mapif_parse_GuildChangeMemberInfoShort (char side) followed by guild_recv_memberinfoshort.</summary>
    private void CharMemberInfoShort(Guild g, int accountId, int charId, bool online, int lv, int cls)
    {
        RecvMemberInfoShort(g, accountId, charId, online ? 1 : 0, lv, cls);
        Persist(g);
    }

    /// <summary>guild_recv_memberinfoshort.</summary>
    private void RecvMemberInfoShort(Guild g, int accountId, int charId, int online, int lv, int cls)
    {
        int alv = 0, c = 0, om = 0, idx = -1, oldOnline = -1;
        for (var i = 0; i < g.MaxMember; i++)
        {
            var m = g.Members[i];
            if (m.AccountId == 0) continue;
            if (m.AccountId == accountId && m.CharId == charId)
            {
                oldOnline = m.Online;
                m.Online = (short)online;
                m.Lv = (short)lv;
                m.Class = (short)cls;
                idx = i;
            }
            alv += m.Lv;
            c++;
            if (m.Online != 0) om++;
        }
        if (idx == -1 || c == 0)
        {
            if (OnlineByAccount(accountId) is { } sd0 && sd0.CharId == charId)
            {
                sd0.Character.GuildId = null;
                sd0.GuildState.EmblemId = 0;
            }
            return;
        }
        g.AverageLv = (short)(alv / c);
        g.ConnectMember = (short)om;
        // A player who logs out is gone from the map by the time rathena's answer arrives.
        g.Members[idx].Sd = online != 0 ? SdCheck(g, accountId, charId) : null;
        if (oldOnline != online) GuildPackets.MemberLoginNotice(g, idx, online);
        if (g.Members[idx].Sd is not { } me) return;
        for (var i = 0; i < g.MaxMember; i++)
        {
            if (g.Members[i].Sd is not { } other || i == idx || (other.Map ?? other.PendingMap) != (me.Map ?? me.PendingMap)) continue;
            other.Client.Send(GuildPackets.Xy(me));  // clif_guild_xy_single(me, other)
            me.Client.Send(GuildPackets.Xy(other));
        }
    }

    /// <summary>
    /// clif_parse_LoadEndAck: guild_send_memberinfoshort before clif_spawn; the notice at the end when
    /// guild_notice_changemap is 2 or on the first load (guild_notice_changemap 1 shows it earlier, after VIP).
    /// Call on the player's map actor, before the player is shown.
    /// </summary>
    public void LoadEnd(Player sd, bool connectNew)
    {
        if (sd.Character.GuildId is > 0) MemberInfoShort(sd, true, connectNew);
    }

    /// <summary>The guild notice at the end of clif_parse_LoadEndAck.</summary>
    public void LoadEndNotice(Player sd, bool connectNew)
    {
        lock (Sync)
        {
            if (sd.GuildState.Guild is null) return;
            var mode = Battle.Get("guild_notice_changemap", 2);
            if (mode == 2 || connectNew) GuildPackets.SendNotice(sd);
        }
    }

    /// <summary>unit_free: guild_send_memberinfoshort(sd, 0) when the player leaves the server.</summary>
    public void Logout(Player sd)
    {
        MemberInfoShort(sd, false, false);
        lock (Sync)
        {
            sd.GuildState.InviteGuild = sd.GuildState.InviteAccount = 0;
            sd.GuildState.AllianceGuild = sd.GuildState.AllianceAccount = 0;
        }
    }

    /// <summary>guild_send_dot_remove (unit_remove_map, pc_setpos).</summary>
    public void DotRemove(Player sd)
    {
        lock (Sync)
        {
            if (sd.Character.GuildId is > 0)
                GuildPackets.Send(sd, GuildPackets.XyRemove(sd), GuildPackets.Target.GuildSameMapWos);
            sd.GuildState.LastX = sd.GuildState.LastY = -1;
        }
    }

    // ---- timers ---------------------------------------------------------------------------------

    /// <summary>guild_send_xy_timer: every SendXyInterval, members who moved tell the members on their map.</summary>
    public void SendXyTimer()
    {
        lock (Sync)
        {
            foreach (var g in _guilds.Values)
            {
                if (!g.MapKnown || g.ConnectMember <= 0) continue;
                for (var i = 0; i < g.MaxMember; i++)
                {
                    if (g.Members[i].Sd is not { } sd || !sd.OnMap) continue;
                    if (sd.GuildState.LastX == sd.X && sd.GuildState.LastY == sd.Y) continue;
                    GuildPackets.Send(sd, GuildPackets.Xy(sd), GuildPackets.Target.GuildSameMapWos);
                    sd.GuildState.LastX = sd.X;
                    sd.GuildState.LastY = sd.Y;
                }
            }
        }
    }

    /// <summary>
    /// guild_payexp: the taxed part of base exp for the player's guild (exp_mode of their position), kept in
    /// the exp cache until PayExpTimer. Returns how much was taken. Called by pc_gainexp (Experience.Gain).
    /// </summary>
    public static long PayExp(Player sd, long exp)
    {
        if (exp == 0) return 0;
        if (sd.GuildState.Guild?.Service is not { } service) return 0; // checked again under the lock
        lock (service.Sync)
        {
            if (sd.Character.GuildId is not > 0 || sd.GuildState.Guild is not { } g) return 0;
            var ps = GuildPackets.PositionOf(g, sd);
            if (ps < 0) return 0;
            var per = g.Positions[ps].ExpMode;
            if (per < 1) return 0;
            if (per < 100) exp = exp * per / 100;
            g.Service?.AddExpCache(sd, g.GuildId, exp);
            return exp;
        }
    }

    /// <summary>guild_getexp: exp given to the guild in the player's name (script guildgetexp). Returns exp.</summary>
    public long GetExp(Player sd, long exp)
    {
        lock (Sync)
        {
            if (sd.Character.GuildId is not > 0 || sd.GuildState.Guild is null) return 0;
            AddExpCache(sd, sd.Character.GuildId.Value, exp);
            return exp;
        }
    }

    private void AddExpCache(Player sd, int guildId, long exp)
    {
        // create_expcache keys by char id and remembers the guild of the first entry.
        var c = _expCache.TryGetValue(sd.CharId, out var e) ? e : (guildId, sd.AccountId, 0L);
        c.Item3 = Math.Min(c.Item3 + exp, Guild.MaxGuildExp); // util::safe_addition_cap
        _expCache[sd.CharId] = c;
    }

    /// <summary>guild_payexp_timer: moves the cached exp to the members (GMI_EXP), which raises the guild's exp.</summary>
    public void PayExpTimer()
    {
        lock (Sync)
        {
            var cache = _expCache.ToList();
            _expCache.Clear();
            foreach (var (charId, c) in cache)
            {
                if (MapSearch(c.GuildId) is not { } g) continue;
                var i = g.IndexOf(c.AccountId, charId);
                if (i < 0) continue;
                var m = g.Members[i];
                var oldExp = m.Exp;
                m.Exp = Math.Min(m.Exp + c.Exp, Guild.MaxGuildExp);
                // mapif_parse_GuildMemberInfoChange GMI_EXP (char side)
                if (m.Exp > oldExp)
                {
                    var gained = m.Exp - oldExp;
                    var rate = Db.ExpRate;
                    if (rate != 100) gained = gained * rate / 100;
                    var before = Capture(g);
                    g.Exp = Math.Min(g.Exp + gained, Guild.MaxGuildExp);
                    CalcInfo(g, before);
                }
                Persist(g);
            }
        }
    }

    /// <summary>Runs the xy and exp timers until stopped (the host's guild loop).</summary>
    public async Task RunTimersAsync(CancellationToken stop)
    {
        var xy = Task.Run(async () =>
        {
            using var t = new PeriodicTimer(TimeSpan.FromMilliseconds(SendXyInterval));
            while (await t.WaitForNextTickAsync(stop)) SendXyTimer();
        }, CancellationToken.None);
        var exp = Task.Run(async () =>
        {
            using var t = new PeriodicTimer(TimeSpan.FromMilliseconds(PayExpInterval));
            while (await t.WaitForNextTickAsync(stop)) PayExpTimer();
        }, CancellationToken.None);
        try { await Task.WhenAll(xy, exp); }
        catch (OperationCanceledException) { }
    }
}
