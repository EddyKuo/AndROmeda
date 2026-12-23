// Guild creation, members, positions, notice, emblem, guild master, skills and breaking up.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/guild.cpp:605-621 guild_makemember, 689-743 guild_create / guild_created, 925-1071
//    guild_invite / guild_reply_invite, 1105-1154 guild_member_added, 1156-1319 guild_leave /
//    guild_expulsion / guild_member_withdraw, 1462-1571 guild_send_message .. guild_notice_changed,
//    1573-1679 emblem changes, 1728-1784 guild_skillup / guild_skillupack, 2149-2368 guild_broken,
//    guild_gm_change, guild_gm_changed, guild_break, 2640-2648 guild_has_permission, 1321-1360
//    guild_retrieveitembound (with Items/GuildStorage.cs)
//  - src/char/int_guild.cpp:1185-1259 mapif_parse_CreateGuild, 1274-1305 mapif_parse_GuildAddMember,
//    1307-1364 mapif_parse_GuildLeave, 1420-1468 mapif_parse_BreakGuild, 1516-1545
//    mapif_parse_GuildMemberInfoChange (GMI_POSITION), 1662-1702 mapif_parse_GuildPosition /
//    GuildSkillUp, 1784-1815 GuildNotice / GuildEmblem, 1861-1922 GuildMasterChange / GuildEmblemVersion
// Left out: see GuildService.cs.
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Social;

public sealed partial class GuildService
{
    /// <summary>guild_makemember.</summary>
    private static GuildMember MakeMember(Player sd) => new()
    {
        AccountId = sd.AccountId,
        CharId = sd.CharId,
        Hair = sd.Character.Hair,
        HairColor = sd.Character.HairColor,
        Gender = (short)(sd.Character.Sex == "F" ? 0 : 1),
        Class = sd.Character.Class,
        Lv = sd.Character.BaseLevel,
        Exp = 0,
        Online = 1,
        Position = Guild.MaxPosition - 1,
        Name = GuildPackets.Cut(sd.Character.Name, 24),
        LastLogin = (uint)WallClock.Of(sd).UnixSeconds(),
    };

    private static void CopyMember(GuildMember to, GuildMember from)
    {
        to.AccountId = from.AccountId; to.CharId = from.CharId; to.Hair = from.Hair; to.HairColor = from.HairColor;
        to.Gender = from.Gender; to.Class = from.Class; to.Lv = from.Lv; to.Exp = from.Exp; to.Online = from.Online;
        to.Position = from.Position; to.Name = from.Name; to.Sd = from.Sd; to.LastLogin = from.LastLogin;
    }

    /// <summary>guild_has_permission.</summary>
    private static bool HasPermission(Player sd, GuildPermission permission)
    {
        if (sd.GuildState.Guild is not { } g) return false;
        var position = GuildPackets.PositionOf(g, sd);
        return position >= 0 && (g.Positions[position].Mode & (int)permission) != 0;
    }

    // ---- creation -------------------------------------------------------------------------------

    /// <summary>
    /// guild_create (clif_parse_CreateGuild): checks the player, then the char side creates the guild in the
    /// background. Call on the player's map actor. <paramref name="emperiumCheck"/> false is ACMD_FUNC(guild)
    /// (src/map/atcommand.cpp:3994-3997), which sets battle_config.guild_emperium_check to 0 only around this call:
    /// guild_created reads the setting again when the char server answers, so an Emperium the player has is still used up.
    /// </summary>
    public bool Create(Player sd, string name, bool emperiumCheck = true)
    {
        name = GuildPackets.Cut(name, 24);
        if (name.Trim().Length == 0) return false; // trim(tname): empty name
        lock (Sync)
        {
            if (sd.Character.GuildId is > 0)
            {
                sd.Client.Send(GuildPackets.Created(1)); // already in a guild
                return false;
            }
        }
        if (emperiumCheck && Battle.Get("guild_emperium_check", 1) != 0 && InventoryOps.Count(sd, ItemIdEmperium) <= 0)
        {
            sd.Client.Send(GuildPackets.Created(3)); // item required
            return false;
        }
        var master = MakeMember(sd);
        master.Position = 0;
        _ = CreateCharAsync(sd.AccountId, name, master);
        return true;
    }

    /// <summary>mapif_parse_CreateGuild, then guild_created and guild_recv_info on the map side.</summary>
    private async Task CreateCharAsync(int accountId, string name, GuildMember master)
    {
        var id = 0;
        Guild? g = null;
        try
        {
            if (!NameTaken(name) && await Store.FindByNameAsync(name) == 0 && NameAllowed(name))
            {
                g = new Guild { Name = name, Master = master.Name, Service = this };
                CopyMember(g.Members[0], master);
                g.Positions[0].Mode = (int)GuildPermission.Default;
                g.Positions[0].Name = "GuildMaster";
                g.Positions[Guild.MaxPosition - 1].Name = "Newbie";
                for (var i = 1; i < Guild.MaxPosition - 1; i++) g.Positions[i].Name = $"Position {i + 1}";
                g.MaxMember = 16;
                g.AverageLv = master.Lv;
                g.ConnectMember = 1;
                id = await Store.CreateAsync(GuildSnapshot.Of(g));
            }
        }
        catch (Exception e) { OnError(e); id = 0; }
        var sd = OnlineByAccount(accountId);
        if (id == 0 || g is null)
        {
            if (sd is not null) sd.Client.Send(GuildPackets.Created(2)); // same name exists (guild_created with guild_id 0)
            return;
        }
        lock (Sync)
        {
            g.GuildId = id;
            _guilds[id] = g;
        }
        if (sd is null) return; // guild_created: nobody to tell; the guild stays for its next login
        OnActor(sd, map =>
        {
            lock (Sync)
            {
                sd.Character.GuildId = id;
                sd.Client.Send(GuildPackets.Created(0));
            }
            if (Battle.Get("guild_emperium_check", 1) != 0 &&
                sd.Inventory.Where(i => i.NameId == ItemIdEmperium && i.Amount > 0).OrderBy(i => i.Index).FirstOrDefault() is { } emp)
                InventoryOps.Delete(sd, world.Data, emp.Index, 1); // emperium consumption (LOG_TYPE_CONSUME)
            lock (Sync) RecvInfo(g, Capture(g)); // mapif_guild_info right after mapif_guild_created
        });
    }

    private bool NameTaken(string name)
    {
        lock (Sync) return _guilds.Values.Any(x => x.Name == name);
    }

    /// <summary>char_name_option / char_name_letters, which also apply to guild names.</summary>
    private bool NameAllowed(string name)
    {
        var letters = Db.NameLetters;
        return Db.NameOption switch
        {
            1 => name.All(c => letters.Contains(c)),
            2 => !name.Any(c => letters.Contains(c)),
            _ => true,
        };
    }

    // ---- invite and join ------------------------------------------------------------------------

    /// <summary>
    /// guild_invite (CZ_REQ_JOIN_GUILD / CZ_REQ_JOIN_GUILD2; src/map/guild.cpp:925-986): the guild's instance with
    /// instance_block_invite on, guildlock (msg 228), @noask (msg 395), a target in a clan, the invite permission, then
    /// the pending requests, the target's session, guild and GvG map, a free slot. The instance, @noask, clan and GvG
    /// checks and the full pending-request check since local batch 30.
    /// </summary>
    public bool Invite(Player sd, Player? tsd)
    {
        if (tsd is null) return false;
        var instanceId = GuildInstanceOf(GuildIdOf(sd)); // g->instance_id, before the guild lock
        lock (Sync)
        {
            if (sd.GuildState.Guild is not { } g) return false;
            if (instanceId > 0 && Battle.Get("instance_block_invite", 1) != 0) return false; // guild.cpp:937-939
            if (GuildLocked(sd)) return false; // guild.cpp:941-945
            if (tsd.NoAsk) // @noask [LuzZza]
            {
                NoAsk.Sub(world.Data.Messages, sd, tsd, NoAsk.Guild); // Autorejected guild invite from %s.
                return false;
            }
            if (tsd.Character.ClanId is > 0) return false; // Players in a clan can not join a guild (TODO: message?)
            if (!HasPermission(sd, GuildPermission.Invite)) return false;
            // Checking if there no other invitation pending (invite_request_check, default yes, skips it)
            if (Battle.Get("invite_request_check", 1) == 0
                && (SocialState.Of(tsd).PartyInvite > 0 || Items.TradeState.Of(tsd).Trading || FamilyState.Of(tsd).AdoptInvite != 0))
            {
                sd.Client.Send(GuildPackets.InviteAck(0));
                return false;
            }
            if (world.OnlineByAccount(tsd.AccountId) != tsd)
            {
                sd.Client.Send(GuildPackets.InviteAck(1)); // already disconnected
                return false;
            }
            // Can't invite people inside castles. [Skotlex]
            if (tsd.Character.GuildId is > 0 || tsd.GuildState.InviteGuild > 0
                || (tsd.Map is { } there && RoServer.Core.Battle.WoeBattle.FlagGvg2(world, there.Name)))
            {
                sd.Client.Send(GuildPackets.InviteAck(0));
                return false;
            }
            var i = Array.FindIndex(g.Members, 0, g.MaxMember, m => m.AccountId == 0);
            if (i < 0)
            {
                sd.Client.Send(GuildPackets.InviteAck(3));
                return false;
            }
            tsd.GuildState.InviteGuild = sd.Character.GuildId ?? 0;
            tsd.GuildState.InviteAccount = sd.AccountId;
            tsd.Client.Send(GuildPackets.Invite(g));
            return true;
        }
    }

    /// <summary>
    /// guild_reply_invite (CZ_JOIN_GUILD; guild.cpp:990-1071): answer 0 rejects, 1 accepts. An acceptance while the
    /// guild has an instance and instance_block_invite is on only drops the invite (guild.cpp:1039-1043, since local
    /// batch 30).
    /// </summary>
    public bool ReplyInvite(Player sd, int guildId, int flag)
    {
        var instanceId = flag != 0 ? GuildInstanceOf(guildId) : 0; // g->instance_id, before the guild lock
        lock (Sync)
        {
            var st = sd.GuildState;
            if (st.InviteGuild != guildId) return false;
            var tsd = OnlineByAccount(st.InviteAccount);
            if (sd.Character.GuildId is > 0) flag = 0;
            if (flag == 0)
            {
                st.InviteGuild = st.InviteAccount = 0;
                if (tsd is not null) tsd.Client.Send(GuildPackets.InviteAck(1));
                return true;
            }
            if (MapSearch(guildId) is not { } g)
            {
                st.InviteGuild = st.InviteAccount = 0;
                return false;
            }
            if (instanceId > 0 && Battle.Get("instance_block_invite", 1) != 0)
            {
                st.InviteGuild = st.InviteAccount = 0;
                return false;
            }
            if (Array.FindIndex(g.Members, 0, g.MaxMember, m => m.AccountId == 0) < 0)
            {
                st.InviteGuild = st.InviteAccount = 0;
                if (tsd is not null) tsd.Client.Send(GuildPackets.InviteAck(3));
                return true;
            }
            CharAddMember(g, MakeMember(sd));
            return true;
        }
    }

    /// <summary>mapif_parse_GuildAddMember (char side).</summary>
    private void CharAddMember(Guild g, GuildMember m)
    {
        var before = Capture(g);
        var slot = Array.FindIndex(g.Members, 0, g.MaxMember, x => x.AccountId == 0);
        if (slot < 0)
        {
            MemberAdded(g, m.AccountId, m.CharId, 1);
            return;
        }
        // mapif_guild_memberadded reaches the map before the guild info that carries the new member.
        var dataError = MemberAdded(g, m.AccountId, m.CharId, 0);
        CopyMember(g.Members[slot], m);
        if (!CalcInfo(g, before)) RecvInfo(g, before);
        Persist(g);
        if (dataError) CharLeave(g.GuildId, m.AccountId, m.CharId, 0, "** Data Error **");
    }

    /// <summary>guild_member_added (map side). Returns true when the player is gone and must be removed again.</summary>
    private bool MemberAdded(Guild g, int accountId, int charId, int flag)
    {
        var sd = OnlineByAccount(accountId);
        if (sd is null || sd.GuildState.InviteGuild == 0) return flag == 0;
        var sd2 = OnlineByAccount(sd.GuildState.InviteAccount);
        sd.GuildState.InviteGuild = sd.GuildState.InviteAccount = 0;
        if (flag == 1)
        {
            if (sd2 is not null) sd2.Client.Send(GuildPackets.InviteAck(3));
            return false;
        }
        sd.Character.GuildId = g.GuildId;
        sd.GuildState.EmblemId = g.EmblemId;
        sd.GuildState.Guild = g;
        GuildPackets.SendBelongInfo(sd); // nothing yet: the member is not in the map copy (guild_getposition -1)
        GuildPackets.SendNotice(sd);
        EmblemArea(sd);
        if (sd2 is not null) sd2.Client.Send(GuildPackets.InviteAck(2));
        NameArea(sd);
        ReqInfo(sd, g, added: true); // if (g->instance_id > 0) instance_reqinfo(sd, g->instance_id) (guild.cpp:1147-1148)
        return false;
    }

    /// <summary>
    /// instance_reqinfo(sd, g->instance_id) of guild_member_added and guild_recv_info (guild.cpp:904-905, 1147-1148):
    /// clif_instance_status to the whole guild, once for every member it is asked for (live batch 42), in the same pass
    /// as the guild packets around it (live batch 43: before, it was posted to the member's map actor and came after
    /// ZC_GUILD_INFO). The caller holds Sync, so the instance is read without the instance manager's gate
    /// (InstanceManager.OwnedLive, ReqInfoTo) and the audience is the map copy's member sds, as clif_send's GUILD target
    /// (clif.cpp:638-668). added: from guild_member_added, where that list does not have the new member yet.
    /// </summary>
    private void ReqInfo(Player sd, Guild g, bool added = false)
    {
        if (world.Instances.OwnedLive(RoServer.GameApi.InstanceMode.Guild, g.GuildId) is var id and > 0)
            world.Instances.ReqInfoTo(sd, id, [.. g.Members.Select(m => m.Sd).OfType<Player>().Where(m => !added || m != sd)]);
    }

    // ---- leave and expel ------------------------------------------------------------------------

    /// <summary>
    /// guild_leave (CZ_REQ_LEAVE_GUILD; src/map/guild.cpp:1156-1184): not while the guild has an instance and
    /// instance_block_leave is on, not on a guildlock map (msg 228), not in a battleground (msg 670), only the player's
    /// own membership, not on a GvG map (map_flag_gvg2); then guild_trade_bound_cancel. The guildlock, battleground and
    /// GvG checks since local batch 29, the instance check and the trade cancel since batch 30. Call on the player's map
    /// actor.
    /// </summary>
    public bool Leave(Player sd, int guildId, int accountId, int charId, string mes)
    {
        var instanceId = GuildInstanceOf(GuildIdOf(sd)); // g->instance_id, before the guild lock
        lock (Sync)
        {
            if (sd.GuildState.Guild is null) return false;
            if (instanceId > 0 && Battle.Get("instance_block_leave", 1) != 0) return false; // guild.cpp:1163-1165
            if (GuildLocked(sd)) return false; // guild.cpp:1167-1170
            if (RoServer.Core.Battle.Battlegrounds.BgIdOf(sd) != 0)
            {
                DisplayMessage(sd, world.Data.Msg(670)); // You can't leave battleground guilds.
                return false;
            }
            if (sd.AccountId != accountId || sd.CharId != charId || sd.Character.GuildId != guildId
                || (sd.Map is { } here && RoServer.Core.Battle.WoeBattle.FlagGvg2(world, here.Name))) return false; // map_flag_gvg2(sd.m)
            TradeBoundCancel(sd, inline: true); // guild.cpp:1181
        }
        WithdrawWithItems(guildId, accountId, charId, 0, mes);
        return true;
    }

    /// <summary>
    /// guild_expulsion (CZ_REQ_BAN_GUILD; src/map/guild.cpp:1189-1238): with the expel permission, not while the guild has
    /// an instance and instance_block_expulsion is on, not on a guildlock map nor in a battleground (both msg 228), not
    /// while the target is online on a GvG map, never the guild master; then guild_trade_bound_cancel for an online
    /// target. The guildlock, battleground and GvG checks since local batch 29, the instance check and the trade cancel
    /// since batch 30.
    /// </summary>
    public bool Expel(Player sd, int guildId, int accountId, int charId, string mes)
    {
        var instanceId = GuildInstanceOf(GuildIdOf(sd)); // g->instance_id, before the guild lock
        lock (Sync)
        {
            if (sd.GuildState.Guild is not { } g) return false;
            if (sd.Character.GuildId != guildId) return false;
            if (!HasPermission(sd, GuildPermission.Expel)) return false;
            if (instanceId > 0 && Battle.Get("instance_block_expulsion", 1) != 0) return false; // guild.cpp:1204-1206
            // TODO: for leave this is different messages (guild.cpp:1208-1212)
            if (RoServer.Core.Battle.Battlegrounds.BgIdOf(sd) != 0 || world.MapFlags.On(sd.Map?.Name, MapFlags.GuildLock))
            {
                DisplayMessage(sd, world.Data.Msg(228)); // Guild modification is disabled on this map.
                return false;
            }
            var tsd = OnlineByAccount(accountId); // map_id2sd(account_id)
            // Can't leave inside guild castles.
            if (tsd is not null && tsd.CharId == charId && tsd.Map is { } there && RoServer.Core.Battle.WoeBattle.FlagGvg2(world, there.Name))
                return false;
            var i = g.IndexOf(accountId, charId);
            if (i < 0) return false;
            if (g.Members[i].Name == g.Master) return false; // can't expel the guild leader
            // guild.cpp:1233-1235 (whoever map_id2sd found). Inline also when the expelled player is on the caller's map actor,
            // so ZC_CANCEL_EXCHANGE_ITEM goes out before ZC_ACK_BAN_GUILD as in rathena (live batch 32).
            if (tsd is not null) TradeBoundCancel(tsd, inline: tsd == sd || tsd.Map?.Actor.IsCurrent == true);
        }
        WithdrawWithItems(guildId, accountId, charId, 1, mes);
        return true;
    }

    /// <summary>
    /// intif_guild_leave -> mapif_parse_GuildLeave -> guild_member_withdraw for CZ_REQ_LEAVE_GUILD / CZ_REQ_BAN_GUILD.
    /// guild_member_withdraw runs guild_retrieveitembound before clif_guild_leave / clif_guild_expulsion
    /// (guild.cpp:1262-1276), so an online member gets ZC_DELETE_ITEM_FROM_BODY (reason 4) and ZC_CLOSE_STORE before the
    /// leave packets. The retrieval takes the guild storage lock, which comes before the guild lock, and writes the
    /// storage; so it runs here outside the guild lock, on the member's map actor (at once when the caller is on it,
    /// otherwise the whole withdrawal is posted there), and the withdrawal follows under the guild lock. The guild and
    /// the membership are checked again first; when the member left the map or went offline meanwhile, CharLeave's own
    /// retrieval path runs instead. Since local batch 33 (live batch 32 found the leave packets first).
    /// </summary>
    private void WithdrawWithItems(int guildId, int accountId, int charId, int flag, string mes)
    {
        var tsd = world.OnlineByChar(charId);
        var map = tsd?.Map ?? tsd?.PendingMap;
        if (tsd is null || map is null)
        {
            lock (Sync) CharLeave(guildId, accountId, charId, flag, mes); // offline: the char server's job
            return;
        }
        if (map.Actor.IsCurrent)
        {
            Start();
            return;
        }
        try { map.Actor.Post(Start); }
        catch (InvalidOperationException) { Closed(); }

        void Start() => Items.Trade.WhenSettled(map, tsd, Run, Closed); // the items belong to nobody else's trade by then
        void Closed() // the map's queue closed: withdraw now, the retrieval goes its old way
        {
            lock (Sync) CharLeave(guildId, accountId, charId, flag, mes);
        }

        void Run()
        {
            var here = (tsd.Map ?? tsd.PendingMap) == map && world.OnlineByChar(charId) == tsd;
            bool member;
            lock (Sync)
                member = _guilds.TryGetValue(guildId, out var g) && g.IndexOf(accountId, charId) is var i and >= 0
                    && (flag == 0 || g.Members[i].Name != g.Master); // guild_expulsion: never the master
            var retrieved = here && member;
            if (retrieved) Items.GuildStorage.RetrieveBound(tsd, world, guildId);
            lock (Sync) CharLeave(guildId, accountId, charId, flag, mes, retrieved);
        }
    }

    /// <summary>mapif_parse_GuildLeave (char side): flag 1 is an expulsion.</summary>
    private void CharLeave(int guildId, int accountId, int charId, int flag, string mes, bool retrieved = false)
    {
        if (!_guilds.TryGetValue(guildId, out var g))
        {
            Background(() => Store.ClearCharGuildAsync(charId)); // unknown guild: just update the player
            return;
        }
        var i = g.IndexOf(accountId, charId);
        if (i < 0) return;
        var name = g.Members[i].Name;
        if (flag != 0)
        {
            var j = Array.FindIndex(g.Expulsions, e => e.AccountId == 0);
            if (j < 0)
            {
                for (j = 0; j < Guild.MaxExpulsion - 1; j++)
                {
                    var next = g.Expulsions[j + 1];
                    g.Expulsions[j].AccountId = next.AccountId; g.Expulsions[j].CharId = next.CharId;
                    g.Expulsions[j].Name = next.Name; g.Expulsions[j].Mes = next.Mes;
                }
                j = Guild.MaxExpulsion - 1;
            }
            g.Expulsions[j].AccountId = accountId;
            g.Expulsions[j].CharId = charId;
            g.Expulsions[j].Name = name;
            g.Expulsions[j].Mes = GuildPackets.Cut(mes, 40);
        }
        MemberWithdraw(g, accountId, charId, flag, mes, retrieved);
        CopyMember(g.Members[i], new GuildMember()); // memset (both copies)
        if (g.MemberCount == 0)
        {
            CharBreak(g);
            return;
        }
        var before = Capture(g); // the map copy already lost the member in guild_member_withdraw
        if (!CalcInfo(g, before)) RecvInfo(g, before);
        Persist(g);
    }

    /// <summary>guild_member_withdraw (map side), before the member is wiped. retrieved: WithdrawWithItems already ran guild_retrieveitembound.</summary>
    private void MemberWithdraw(Guild g, int accountId, int charId, int flag, string mes, bool retrieved)
    {
        var i = g.IndexOf(accountId, charId);
        if (i < 0) return;
        if (!retrieved) RetrieveItemBound(g, charId); // Guild bound item check (BOUND_ITEMS)
        var sd = world.OnlineByChar(charId);
        if (g.AnyOnline() is not { } online) return; // nobody online to inform
        if (flag == 0) GuildPackets.Leave(online, charId, mes);
        else GuildPackets.Expulsion(online, charId, mes);
        var removed = g.Members[i].Clone();
        CopyMember(g.Members[i], new GuildMember());
        Send(online, GuildPackets.MemberList(online));
        CopyMember(g.Members[i], removed); // the char side wipes it next
        if (sd is not null && sd.Character.GuildId == g.GuildId)
        {
            if (Items.GuildStorage.IsOpen(sd)) Items.GuildStorage.Close(sd, world); // Close the guild storage.
            GuildPackets.Send(sd, GuildPackets.XyRemove(sd), GuildPackets.Target.GuildSameMapWos); // guild_send_dot_remove
            sd.Character.GuildId = null;
            sd.GuildState.Guild = null;
            sd.GuildState.EmblemId = 0;
            sd.GuildState.MasterFlag = false;
            if (sd.Map is { InstanceId: > 0 }) OnActor(sd, map => WithdrawOnInstanceMap(sd, map, g.GuildId));
            else AfterWithdraw(sd);
        }
    }

    /// <summary>clif_name_area, clif_guild_emblem_area and the aura ends of guild_member_withdraw (guild.cpp:1301-1310).</summary>
    private void AfterWithdraw(Player sd)
    {
        NameArea(sd);
        EmblemArea(sd);
        Skills.GuildActiveSkills.EndOnLeave(sd); // guild.cpp:1302-1306
    }

    /// <summary>
    /// guild_member_withdraw (guild.cpp:1292-1310): "User was on the instance map of the guild" -> pc_setpos_savepoint,
    /// then clif_name_area and clif_guild_emblem_area. On the player's map actor, where the guild's instance is looked
    /// up outside the guild lock (lock order: instances, then guilds); the guild's instance still names it as owner then.
    /// Since local batch 30. After the warp the name and the emblem follow it (live batch 42: rathena sends
    /// ZC_NPCACK_MAPMOVE before ZC_CHANGE_GUILD). The player is off the map by then, so clif_send's AREA sends them to
    /// the player (clif.cpp:516-519) and to those around the save point on the new map, which pc_setpos already set
    /// (clif.cpp:523-524; posted to that map's actor here).
    /// </summary>
    private void WithdrawOnInstanceMap(Player sd, MapInstance map, int guildId)
    {
        if (sd.Map != map || map.InstanceId <= 0
            || world.Instances.Get(map.InstanceId) is not { Mode: RoServer.GameApi.InstanceMode.Guild } run || run.OwnerId != guildId)
        {
            AfterWithdraw(sd);
            return;
        }
        _ = world.WarpAsync(sd, sd.Character.SaveMap, sd.Character.SaveX, sd.Character.SaveY); // queued on this actor
        map.Actor.Post(() =>
        {
            var name = world.Social.Parties.NamePacket(sd);
            sd.Client.Send(name); // clif_name_area: bl->prev == nullptr -> SELF
            IPacket emblem;
            lock (Sync) emblem = GuildPackets.EmblemArea(sd);
            sd.Client.Send(emblem); // clif_guild_emblem_area, the same way
            // and the AREA around the new position, which pc_setpos already set (clif.cpp:523-524)
            if (sd.PendingMap is { } dest && dest != map)
            {
                var (x, y) = (sd.X, sd.Y);
                dest.Actor.Post(() =>
                {
                    dest.SendArea(x, y, name);
                    dest.SendArea(x, y, emblem);
                });
            }
            Skills.GuildActiveSkills.EndOnLeave(sd);
        });
    }

    /// <summary>
    /// guild_trade_bound_cancel (guild.cpp:775-780, BOUND_ITEMS): trade_tradecancel when the player has put a
    /// BOUND_GUILD item in the trade (Items/TradeState.BoundTrading). Inline when the caller already runs on the player's
    /// map actor; otherwise posted there, ahead of guild_retrieveitembound's job. Since local batch 30.
    /// </summary>
    private static void TradeBoundCancel(Player sd, bool inline)
    {
        if ((Items.TradeState.Of(sd).BoundTrading & (1 << BoundGuild)) == 0) return;
        if (inline && sd.Map is { } here) Items.Trade.Cancel(here, sd);
        else OnActor(sd, map => Items.Trade.Cancel(map, sd));
    }

    /// <summary>sd->status.guild_id read under the guild lock (0 for none).</summary>
    private int GuildIdOf(Player sd)
    {
        lock (Sync) return sd.Character.GuildId ?? 0;
    }

    /// <summary>
    /// guild_retrieveitembound (src/map/guild.cpp:1321-1360), called from guild_member_withdraw before the member is
    /// wiped. Online: the member's guild-bound items go into the guild storage and leave the inventory, on the member's
    /// map actor (GuildStorage.RetrieveBound). Offline: whoever has the guild storage open is closed, then the char side
    /// takes the rows out of the inventory and the storage keeps them (intif_itembound_guild_retrieve, run in the
    /// background: GuildStorage.RetrieveBoundOffline). Call under the lock. Since local batch 29. Leave and expel run the
    /// online part themselves before the withdrawal (WithdrawWithItems, batch 33); this path is left for the other
    /// withdrawals and for a member who moved or logged out meanwhile, where the items then follow the leave packets.
    /// </summary>
    private void RetrieveItemBound(Guild g, int charId)
    {
        var guildId = g.GuildId;
        if (world.OnlineByChar(charId) is { } sd) // Character is online
        {
            OnActor(sd, map => Items.Trade.WhenSettled(map, sd, () =>
            {
                if ((sd.Map ?? sd.PendingMap) == map) Items.GuildStorage.RetrieveBound(sd, world, guildId);
            }));
            return;
        }
        // Character is offline, ask char server to do the job
        if (_storages.TryGetValue(guildId, out var stor) && stor.Status) CloseStorageUsers(g); // Someone is in guild storage, close them
        Background(() =>
        {
            Items.GuildStorage.RetrieveBoundOffline(world, charId, guildId);
            return Task.CompletedTask;
        });
    }

    /// <summary>guild_retrieveitembound's "Someone is in guild storage, close them": storage_guild_storageclose for each member with it open. Call under the lock.</summary>
    internal void CloseStorageUsers(Guild g)
    {
        for (var i = 0; i < g.MaxMember; i++)
            if (g.Members[i].Sd is { } pl && Items.GuildStorage.IsOpen(pl)) Items.GuildStorage.Close(pl, world);
    }

    // ---- chat -----------------------------------------------------------------------------------

    /// <summary>guild_send_message / guild_recv_message: "name : text" to every online member.</summary>
    public void SendMessage(Player sd, byte[] output)
    {
        lock (Sync)
        {
            if (sd.Character.GuildId is not > 0) return;
            if (MapSearch(sd.Character.GuildId.Value) is not { } g) return;
            GuildPackets.Message(g, output);
        }
    }

    // ---- positions ------------------------------------------------------------------------------

    /// <summary>guild_change_position + mapif_parse_GuildPosition + guild_position_changed.</summary>
    public void ChangePosition(int guildId, int idx, int mode, int expMode, string name)
    {
        lock (Sync)
        {
            expMode = Math.Clamp(expMode, 0, Battle.Get("guild_exp_limit", 50));
            if (!_guilds.TryGetValue(guildId, out var g) || idx < 0 || idx >= Guild.MaxPosition) return;
            var p = g.Positions[idx];
            p.Mode = mode & (int)GuildPermission.All;
            p.ExpMode = expMode;
            p.Name = GuildPackets.Cut(name, 24);
            Persist(g);
            if (!g.MapKnown) return;
            GuildPackets.PositionChanged(g, idx);
            for (var i = 0; i < g.MaxMember; i++)
                if (g.Members[i].Position == idx && g.Members[i].Sd is { } sd) PositionSelectedArea(sd);
        }
    }

    /// <summary>guild_change_memberposition + GMI_POSITION + guild_memberposition_changed.</summary>
    public void ChangeMemberPosition(int guildId, int accountId, int charId, int position)
    {
        lock (Sync)
        {
            if (!_guilds.TryGetValue(guildId, out var g)) return;
            var i = g.IndexOf(accountId, charId);
            if (i < 0) return;
            g.Members[i].Position = (short)position;
            Persist(g);
            if (!g.MapKnown) return;
            GuildPackets.MemberPositionChanged(g, i);
            if (g.Members[i].Sd is { } sd) PositionSelectedArea(sd);
        }
    }

    /// <summary>
    /// clif_parse_GuildChangeMemberPosition (CZ_REQ_CHANGE_MEMBERPOS; clif.cpp:14351-14382). A position-0 entry is a
    /// master change: refused during WoE unless guild_leaderchange_woe (MSI 2963, since local batch 30) and within
    /// guild_leaderchange_delay (MSI 2964), then guild_gm_change and no further entries.
    /// </summary>
    public void RequestMemberPositions(Player sd, IReadOnlyList<(int Aid, int Cid, int Position)> entries)
    {
        int guildId;
        var instanceId = GuildInstanceOf(GuildIdOf(sd)); // for guild_gm_change, before the guild lock
        lock (Sync)
        {
            if (!sd.GuildState.MasterFlag || sd.GuildState.Guild is not { } g) return;
            guildId = g.GuildId;
            foreach (var (aid, cid, position) in entries)
            {
                if (position == 0)
                {
                    if (LeaderChangeRefused(sd, g)) return;
                    GmChangeLocked(guildId, cid, instanceId);
                    return; // the requesting player lost his guild master status
                }
                if (position > 0 && position < Guild.MaxPosition) // rathena does not check the upper bound
                    ChangeMemberPosition(guildId, aid, cid, position);
            }
        }
    }

    // ---- notice and emblem ----------------------------------------------------------------------

    /// <summary>guild_change_notice + mapif_parse_GuildNotice + guild_notice_changed.</summary>
    public void ChangeNotice(Player sd, int guildId, string mes1, string mes2)
    {
        lock (Sync)
        {
            if (guildId != sd.Character.GuildId) return;
            if (!_guilds.TryGetValue(guildId, out var g)) return;
            g.Mes1 = GuildPackets.Cut(mes1, Guild.MaxMes1);
            g.Mes2 = GuildPackets.Cut(mes2, Guild.MaxMes2);
            Persist(g);
            if (!g.MapKnown) return;
            for (var i = 0; i < g.MaxMember; i++)
                if (g.Members[i].Sd is { } m) GuildPackets.SendNotice(m);
        }
    }

    /// <summary>guild_check_emblem_change_condition.</summary>
    private bool EmblemChangeAllowed(Player sd)
    {
        if (Battle.Get("require_glory_guild", 0) != 0 && sd.GuildState.Guild is { } g && g.SkillLevel(GuildDbIds.GloryGuild) > 0)
        {
            // clif_skill_fail(sd, GD_GLORYGUILD): ZC_ACK_TOUSESKILL is not sent here yet.
            return false;
        }
        return true;
    }

    /// <summary>guild_change_emblem + mapif_parse_GuildEmblem + guild_emblem_changed.</summary>
    public void ChangeEmblem(Player sd, byte[] data)
    {
        lock (Sync)
        {
            if (!EmblemChangeAllowed(sd)) return;
            if (sd.Character.GuildId is not { } id || !_guilds.TryGetValue(id, out var g)) return;
            var len = Math.Min(data.Length, Guild.EmblemMax);
            g.EmblemData = data[..len];
            g.EmblemLen = len;
            g.EmblemId++;
            Persist(g);
            EmblemChanged(g);
        }
    }

    /// <summary>guild_change_emblem_version + mapif_parse_GuildEmblemVersion (CZ_REQ_ADD_NEW_EMBLEM).</summary>
    public void ChangeEmblemVersion(Player sd, int version)
    {
        lock (Sync)
        {
            if (!EmblemChangeAllowed(sd)) return;
            if (sd.Character.GuildId is not { } id || !_guilds.TryGetValue(id, out var g)) return;
            g.EmblemLen = 0;
            g.EmblemId = version;
            Persist(g);
            EmblemChanged(g);
        }
    }

    /// <summary>guild_emblem_changed (map side): the members, then the flag NPCs (guardians come with WoE).</summary>
    private void EmblemChanged(Guild g)
    {
        if (!g.MapKnown) return;
        for (var i = 0; i < g.MaxMember; i++)
        {
            if (g.Members[i].Sd is not { } sd) continue;
            sd.GuildState.EmblemId = g.EmblemId;
            GuildPackets.SendBelongInfo(sd);
            Send(sd, GuildPackets.Emblem(g));
            EmblemArea(sd);
        }
        FlagsEmblemChanged(g);
    }

    // ---- guild master ---------------------------------------------------------------------------

    /// <summary>
    /// guild_gm_change (guild.cpp:2193-2223): makes charId the guild master (the member window, @changegm). Not while the
    /// guild has an instance and instance_block_leaderchange is on (since local batch 30). Never call this holding Sync.
    /// </summary>
    public bool GmChange(int guildId, int charId)
    {
        var instanceId = GuildInstanceOf(guildId);
        lock (Sync) return GmChangeLocked(guildId, charId, instanceId);
    }

    private bool GmChangeLocked(int guildId, int charId, int instanceId)
    {
        if (MapSearch(guildId) is not { } g) return false;
        if (instanceId > 0 && Battle.Get("instance_block_leaderchange", 1) != 0) return false; // guild.cpp:2200-2202
        var i = Array.FindIndex(g.Members, m => m.CharId == charId);
        if (i < 0) return false; // Not part of the guild
        var name = g.Members[i].Name;
        if (g.Master == name) return false; // Nothing to change.
        CharMasterChange(g, name);
        return true;
    }

    /// <summary>
    /// The two refusals clif_parse_GuildChangeMemberPosition and ACMD_FUNC(changegm) share before guild_gm_change
    /// (clif.cpp:14364-14373, atcommand.cpp:6898-6912, PACKETVER >= 20151001): during WoE without guild_leaderchange_woe,
    /// MSI_IMPOSSIBLE_CHANGE_GUILD_MASTER_IN_SIEGE_TIME; within guild_leaderchange_delay of the last change,
    /// MSI_IMPOSSIBLE_CHANGE_GUILD_MASTER_NOT_TIME (the delay is compared with seconds, as rathena does). Call under Sync.
    /// </summary>
    private bool LeaderChangeRefused(Player sd, Guild g)
    {
        if (Battle.Get("guild_leaderchange_woe", 0) == 0 && (_agit[1] || _agit[2] || _agit[3])) // is_agit_start()
        {
            sd.Client.Send(new ZcMsg { MsgId = 2963 }); // MSI_IMPOSSIBLE_CHANGE_GUILD_MASTER_IN_SIEGE_TIME
            return true;
        }
        var delay = Battle.Get("guild_leaderchange_delay", 1440);
        if (delay != 0 && world.WallClock.UnixSeconds() - g.LastLeaderChange < delay)
        {
            sd.Client.Send(new ZcMsg { MsgId = 2964 }); // MSI_IMPOSSIBLE_CHANGE_GUILD_MASTER_NOT_TIME
            return true;
        }
        return false;
    }

    /// <summary>
    /// ACMD_FUNC(changegm) (src/map/atcommand.cpp:6870-6917) after its argument parse: the subject must be the master by
    /// name (msg 1181), not on a guildlock or GvG castle map (msg 1182); <paramref name="memberName"/> null is a failed
    /// parse (msg 1183); the target must be online with that exact name and in the same guild (msg 1184); then the WoE
    /// and delay refusals (ZC_MSG, value 0) and guild_gm_change, whose answer the command ignores. Returns the map_msg id
    /// of the refusal, 0 for a ZC_MSG refusal, null when guild_gm_change was asked. Call on the subject's map actor.
    /// Since local batch 30.
    /// </summary>
    public int? ChangeGmCommand(Player sd, string? memberName)
    {
        var instanceId = GuildInstanceOf(GuildIdOf(sd));
        lock (Sync)
        {
            if (sd.Character.GuildId is not > 0 || sd.GuildState.Guild is not { } g || g.Master != sd.Character.Name)
                return 1181; // You need to be a Guild Master to use this command.
            if (world.MapFlags.On(sd.Map?.Name, MapFlags.GuildLock) || world.MapFlags.On(sd.Map?.Name, MapFlags.GvgCastle))
                return 1182; // You cannot change guild leaders on this map.
            if (memberName is null) return 1183; // Usage: @changegm <guild_member_name>
            // map_nick2sd(atcmd_player_name, false): the exact name
            if (world.OnlineByName(memberName) is not { } pl || pl.Character.Name != memberName || pl.Character.GuildId != sd.Character.GuildId)
                return 1184; // Target character must be online and be a guild member.
            if (LeaderChangeRefused(sd, g)) return 0;
            GmChangeLocked(g.GuildId, pl.CharId, instanceId);
            return null;
        }
    }

    /// <summary>mapif_parse_GuildMasterChange (char side) and guild_gm_changed (map side).</summary>
    private void CharMasterChange(Guild g, string name)
    {
        var pos = Array.FindIndex(g.Members, 0, g.MaxMember, m => m.Name == name);
        if (pos < 0) return;
        var gm = g.Members[pos].Clone();
        CopyMember(g.Members[pos], g.Members[0]);
        CopyMember(g.Members[0], gm);
        g.Members[pos].Position = g.Members[0].Position;
        g.Members[0].Position = 0;
        g.LastLeaderChange = world.WallClock.UnixSeconds();
        g.Master = name;
        Persist(g);
        // guild_gm_changed: pos == 0 means the new master was already in front.
        if (pos == 0) return;
        if (g.Members[pos].Sd is { } old)
        {
            DisplayMessage(old, world.Data.Msg(678)); // "You are no longer the Guild Master."
            old.GuildState.MasterFlag = false;
            NameArea(old);
        }
        if (g.Members[0].Sd is { } now)
        {
            DisplayMessage(now, world.Data.Msg(679)); // "You have become the Guild Master!"
            now.GuildState.MasterFlag = true;
            NameArea(now);
        }
        for (var i = 0; i < g.MaxMember; i++)
        {
            if (g.Members[i].Sd is not { } sd) continue;
            Send(sd, GuildPackets.BasicInfo(sd));
            Send(sd, GuildPackets.MemberList(sd));
            GuildPackets.SendBelongInfo(sd);
        }
    }

    // ---- skills ---------------------------------------------------------------------------------

    /// <summary>guild_skillup (pc_skillup for GD_* ids) + mapif_parse_GuildSkillUp + guild_skillupack.</summary>
    public void SkillUp(Player sd, int skillId)
    {
        lock (Sync)
        {
            var idx = skillId - Data.GuildDb.SkillBase;
            if (idx < 0 || idx >= Data.GuildDb.MaxGuildSkill) return;
            if (sd.Character.GuildId is not > 0 || sd.GuildState.Guild is not { } g || sd.Character.Name != g.Master) return;
            var max = Db.SkillMax(skillId);
            if (g.SkillPoint <= 0 || g.SkillLv[idx] >= max) return;
            var before = Capture(g);
            g.SkillLv[idx]++;
            g.SkillPoint--;
            if (!CalcInfo(g, before)) RecvInfo(g, before);
            Persist(g);
            // guild_skillupack
            var lv = g.SkillLv[idx];
            var info = Db.Skill(skillId);
            sd.Client.Send(new ZcSkillinfoUpdate
            {
                SkillId = (ushort)skillId,
                Level = (ushort)lv,
                Sp = (ushort)(info?.SpAt(lv) ?? 0),
                Range2 = (ushort)(info?.RangeAt(lv) ?? 0),
                UpFlag = 1,
            });
            // Guild Aura handling (guild.cpp:1767-1775), on the master's map queue: in place when already there (the
            // CZ_UPGRADE_SKILLLEVEL route), so the aura's status packets come before the members' ZC_GUILD_SKILLINFO
            // (guild.cpp:1778-1781; live batch 46), otherwise posted
            if (skillId is >= Skills.GuildActiveSkills.GD_LEADERSHIP and <= Skills.GuildActiveSkills.GD_HAWKEYES && sd.Map is { } am)
            {
                if (am.Actor.IsCurrent) { if (sd.OnMap) Skills.GuildActiveSkills.RefreshAura(am, sd, skillId, lv); }
                else am.Actor.Post(() => { if (sd.Map == am && sd.OnMap) Skills.GuildActiveSkills.RefreshAura(am, sd, skillId, lv); });
            }
            for (var i = 0; i < g.MaxMember; i++)
                if (g.Members[i].Sd is { } m) Send(m, GuildPackets.SkillInfo(m, Db));
        }
    }

    // ---- @guildlevelup ---------------------------------------------------------------------------

    /// <summary>
    /// ACMD_FUNC(guildlevelup)'s clamp (src/map/atcommand.cpp:3185-3189) and mapif_parse_GuildBasicInfoChange GBI_GUILDLV
    /// (src/char/int_guild.cpp:1487-1496, commit 1c33058, GPL-3.0): a positive change adds as many skill points, a
    /// negative one only lowers the level; then mapif_guild_info (guild_recv_info, no guild_calcinfo, so next_exp
    /// stays). Returns the levels asked of the char server (0 = "Guild level change failed."), null outside a guild.
    /// said runs once the change is decided and before the guild update goes out: ACMD_FUNC(guildlevelup) prints msg 179
    /// right after intif_guild_change_basicinfo, before the char server answers (atcommand.cpp:3191-3193).
    /// </summary>
    public int? ChangeLevel(Player sd, int level, Action? said = null)
    {
        lock (Sync)
        {
            if (sd.Character.GuildId is not > 0 || sd.GuildState.Guild is not { } g) return null;
            const int max = Data.GuildDb.MaxGuildLevel;
            var added = (int)(short)level;
            if (level > 0 && (level > max || added > max - g.GuildLv)) added = max - g.GuildLv;
            else if (level < 0 && (level < -max || added < 1 - g.GuildLv)) added = 1 - g.GuildLv;
            if (added == 0) return 0;
            said?.Invoke();
            var before = Capture(g);
            if (added > 0 && g.GuildLv + added <= max)
            {
                g.GuildLv += (short)added;
                g.SkillPoint += added;
            }
            else if (added < 0 && g.GuildLv + added >= 1) g.GuildLv += (short)added;
            RecvInfo(g, before);
            Persist(g);
            return added;
        }
    }

    // ---- breaking up ----------------------------------------------------------------------------

    /// <summary>
    /// guild_break (CZ_REQ_DISORGANIZE_GUILD, @breakguild; src/map/guild.cpp:2289-2364): only the master, alone, with
    /// the guild's name, not on a guildlock map (msg 228), and not while the guild has an instance when
    /// instance_block_leave is on (otherwise that instance is destroyed). The master's guild-bound items are deleted
    /// (BOUND_ITEMS, pc_bound_chk / pc_delitem reason 1). The aura cells go in CharBreak (GuildActiveSkills.EndOnLeave).
    /// Call on the player's map actor. The guildlock, instance and bound item steps since local batch 28.
    /// </summary>
    public bool Break(Player sd, string name)
    {
        // g->instance_id, looked up before the guild lock (lock order: instances, then guilds)
        var instanceId = GuildInstanceOf(sd.Character.GuildId ?? 0);
        lock (Sync)
        {
            if (sd.GuildState.Guild is not { } g) return false;
            if (g.Name != name) return false;
            if (!sd.GuildState.MasterFlag) return false;
            for (var i = 0; i < g.MaxMember; i++)
            {
                var m = g.Members[i];
                if (m.AccountId > 0 && (m.AccountId != sd.AccountId || m.CharId != sd.CharId))
                {
                    sd.Client.Send(GuildPackets.Broken(2));
                    return false;
                }
            }
            if (GuildLocked(sd)) return false; // guild.cpp:2321-2325
            if (instanceId > 0 && g.GuildId == (sd.Character.GuildId ?? 0))
            {
                if (Battle.Get("instance_block_leave", 1) != 0) return false;
                // instance_destroy(g->instance_id) comes first, in the same call (guild.cpp:2327-2333): its warps and
                // ZC_MEMORIALDUNGEON_NOTIFY go out before the bound items and ZC_ACK_DISORGANIZE_GUILD_RESULT (live batch
                // 42; posting it after breaking left no member to tell). The instance runs on its own actor here.
                var instances = world.Instances;
                instances.Actor.Post(() =>
                {
                    if (!instances.Destroy(instanceId, () => BreakAfterInstance(sd, g))) BreakAfterInstance(sd, g);
                });
                return true;
            }
            BreakRest(sd, g);
            return true;
        }
    }

    /// <summary>The rest of guild_break after instance_destroy: on the master's map actor (wherever the warp took them).</summary>
    private void BreakAfterInstance(Player sd, Guild g)
    {
        var map = sd.Map ?? sd.PendingMap;
        if (map is null) { lock (Sync) BreakRest(null, g); return; }
        map.Actor.Post(() =>
        {
            lock (Sync) BreakRest((sd.Map ?? sd.PendingMap) == map ? sd : null, g);
        });
    }

    /// <summary>guild_break's bound item check and intif_guild_break, under the guild lock; nothing when the guild is gone.</summary>
    private void BreakRest(Player? sd, Guild g)
    {
        if (!_guilds.TryGetValue(g.GuildId, out var now) || !ReferenceEquals(now, g)) return;
        // "Regardless of char server allowing it, we clear the guild master's auras" (guild.cpp:2335-2353):
        // skill_delunitgroup before intif_guild_break, so the cells' ZC_SKILL_DISAPPEAR come before
        // ZC_ACK_DISORGANIZE_GUILD_RESULT (live batch 46)
        if (sd?.Map is { } auraMap)
            foreach (var aura in Skills.SkillUnits.Groups(auraMap).Where(x => x.SrcId == sd.Id && Skills.GuildActiveSkills.IsAura(x)).ToList())
                Skills.SkillUnits.DelGroup(auraMap, aura);
        // Guild bound item check - Removes the bound flag
        if (sd is not null)
            foreach (var it in sd.Inventory.Where(i => i.NameId > 0 && i.Amount > 0 && i.Bound == BoundGuild).OrderBy(i => i.Index).ToList())
                InventoryOps.Delete(sd, world.Data, it.Index, it.Amount, reason: 1); // LOG_TYPE_BOUND_REMOVAL
        CharBreak(g);
    }

    /// <summary>
    /// The MF_GUILDLOCK check of guild_invite, guild_leave, guild_break (guild.cpp:941-945, 1167-1170, 2321-2325) and of
    /// clif_parse_CreateGuild / GuildRequestAlliance / GuildDelAlliance / GuildOpposition (clif.cpp:14263-14266,
    /// 14608-14611, 14650-14653, 14669-14672): on a guildlock map, msg 228 and true. Read on the player's map actor.
    /// </summary>
    internal bool GuildLocked(Player sd)
    {
        if (!world.MapFlags.On(sd.Map?.Name, MapFlags.GuildLock)) return false;
        DisplayMessage(sd, world.Data.Msg(228)); // Guild modification is disabled on this map.
        return true;
    }

    /// <summary>e_bound_type BOUND_GUILD (mmo.hpp).</summary>
    private const int BoundGuild = 2;

    /// <summary>guild::instance_id: the guild's live instance, 0 for none. Never call this while holding Sync.</summary>
    private int GuildInstanceOf(int guildId) => guildId <= 0 ? 0
        : world.Instances.Live.FirstOrDefault(r => r.Mode == RoServer.GameApi.InstanceMode.Guild && r.OwnerId == guildId && !r.Destroyed)?.InstanceId ?? 0;

    /// <summary>mapif_parse_BreakGuild (char side) and guild_broken (map side).</summary>
    private void CharBreak(Guild g)
    {
        var id = g.GuildId;
        Background(() => Store.DeleteAsync(id));
        // guild_broken
        for (var i = 0; i < g.MaxMember; i++)
        {
            if (g.Members[i].Sd is not { } sd) continue;
            Items.GuildStorage.Quit(sd, world, broken: true); // storage_guild_storage_quit(sd, 1)
            sd.Character.GuildId = null;
            sd.GuildState.Guild = null;
            sd.GuildState.MasterFlag = false;
            sd.Client.Send(GuildPackets.Broken(0));
            NameArea(sd);
            Skills.GuildActiveSkills.EndOnLeave(sd); // guild.cpp:2166-2170
        }
        // Members who are offline or on their way in lose it too (UPDATE char SET guild_id = 0).
        foreach (var p in world.Online)
            if (p.Character.GuildId == id) { p.Character.GuildId = null; p.GuildState.Guild = null; }
        foreach (var other in _guilds.Values) if (other.GuildId != id) BrokenSub(other, id);
        CastleGuildBroken(id); // castle_guild_broken_sub
        DeleteStorage(id); // storage_guild_delete
        _guilds.Remove(id);
    }

    /// <summary>guild_broken_sub with the char side's answer (mapif_parse_GuildDeleteAlliance).</summary>
    private void BrokenSub(Guild g, int brokenId)
    {
        var changed = false;
        foreach (var a in g.Alliances)
        {
            if (a.GuildId != brokenId) continue;
            for (var j = 0; j < g.MaxMember; j++)
                if (g.Members[j].Sd is { } m) m.Client.Send(GuildPackets.DelAlliance(brokenId, a.Opposition));
            a.GuildId = 0;
            changed = true;
        }
        if (!changed) return;
        Persist(g);
        for (var j = 0; j < g.MaxMember; j++)
            if (g.Members[j].Sd is { } m) Send(m, GuildPackets.AllianceInfo(m));
    }
}

/// <summary>GD_* skill ids used outside the skill tree (mmo.hpp e_guild_skill).</summary>
internal static class GuildDbIds
{
    public const int Extension = Data.GuildDb.SkillBase + 4;
    public const int GloryGuild = Data.GuildDb.SkillBase + 5;
}
