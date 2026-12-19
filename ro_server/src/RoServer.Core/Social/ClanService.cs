// Clans. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/clan.cpp:20-235 clan_load_clandata, clan_search, clan_getavailablesd, clan_getMemberIndex,
//    clan_getNextFreeMemberIndex, clan_member_joined, clan_member_left, clan_member_join, clan_member_leave,
//    clan_recv_message, clan_send_message, clan_get_alliance_count
//  - src/map/clif.cpp:20610-20737 clif_clan_message, clif_parse_clan_chat, clif_clan_basicinfo,
//    clif_clan_onlinecount, clif_clan_leave
//  - src/char/int_clan.cpp (the clans come from the clan / clan_alliance tables, db/migrations/0008)
// One map server holds every clan, so intif_clan_member_joined / _left / intif_clan_message have nothing to
// forward. Members of a clan sit on different map actors: the member list is guarded by a lock and packets go
// straight to the clients (as PartyService does). instance_block_invite / instance_block_leave (clan.cpp:169-171,
// 191-193) read clan::instance_id as the clan's live IM_CLAN instance (since live batch 43). Left out: log_chat,
// clif_process_message's mute and spam checks.
using System.Text;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Social;

/// <summary>struct clan_alliance (mmo.hpp): opposition 0 = ally, 1 = antagonist.</summary>
public sealed record ClanAlliance(int ClanId, int Opposition, string Name);

/// <summary>struct clan (mmo.hpp); Members are the online members (clan->members).</summary>
public sealed class Clan
{
    public int Id { get; init; }
    public string Name { get; init; } = "";
    public string Master { get; init; } = "";
    public string Map { get; init; } = "";
    public int MaxMember { get; init; }
    public IReadOnlyList<ClanAlliance> Alliances { get; init; } = [];
    internal List<Player> Members { get; } = [];
    public int ConnectMember { get; internal set; }

    /// <summary>clan_get_alliance_count.</summary>
    public int AllianceCount(int flag) => Alliances.Count(a => a.ClanId > 0 && a.Opposition == flag);
}

public sealed class ClanService(RoServer.Core.World.GameWorld? world = null)
{
    private readonly object _lock = new();

    /// <summary>
    /// clan::instance_id: the clan's live IM_CLAN instance, 0 for none (and without a world, in unit tests). Never call
    /// this while holding _lock (lock order: instances, then clans).
    /// </summary>
    private int InstanceOf(int clanId) => world is null || clanId <= 0 ? 0
        : world.Instances.Live.FirstOrDefault(r => r.Mode == RoServer.GameApi.InstanceMode.Clan && r.OwnerId == clanId && !r.Destroyed)?.InstanceId ?? 0;

    /// <summary>battle_config.instance_block_invite / _leave (both 1 by default, battle.cpp:8844-8847).</summary>
    private bool Blocks(string option) => (world?.Data.Battle.Get(option, 1) ?? 1) != 0;
    private readonly Dictionary<int, Clan> _clans = [];

    /// <summary>clan_load_clandata: the clans the char server sent (members start empty).</summary>
    public void Load(IEnumerable<Clan> clans)
    {
        lock (_lock)
        {
            _clans.Clear();
            foreach (var c in clans) _clans[c.Id] = c;
        }
    }

    public Clan? Search(int id)
    {
        lock (_lock) return _clans.GetValueOrDefault(id);
    }

    public Clan? SearchName(string name)
    {
        lock (_lock) return _clans.Values.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The clan a player is attached to (sd->clan), null for none.</summary>
    public Clan? Of(Player sd)
    {
        lock (_lock) return _clans.Values.FirstOrDefault(c => c.Members.Contains(sd));
    }

    public int OnlineCount(int clanId)
    {
        lock (_lock) return _clans.TryGetValue(clanId, out var c) ? c.ConnectMember : 0;
    }

    private static void Send(Player p, IPacket packet) => p.Client.Send(packet);

    /// <summary>clan_member_joined: on login (pc_reg_received) and after clan_member_join.</summary>
    public void MemberJoined(Player sd)
    {
        Clan? clan;
        lock (_lock)
        {
            clan = _clans.Values.FirstOrDefault(c => c.Members.Contains(sd));
            if (clan is null)
            {
                if (sd.Character.ClanId is not > 0 || !_clans.TryGetValue(sd.Character.ClanId.Value, out clan)) return;
                if (clan.Members.Count >= clan.MaxMember) return; // no free member index
                clan.Members.Add(sd);
                clan.ConnectMember++;
            }
        }
        Send(sd, BasicInfo(clan));
        SendOnlineCount(clan);
    }

    /// <summary>clan_member_left: on logout.</summary>
    public void MemberLeft(Player sd)
    {
        Clan? clan;
        lock (_lock)
        {
            clan = _clans.Values.FirstOrDefault(c => c.Members.Contains(sd));
            if (clan is null) return;
            clan.Members.Remove(sd);
            clan.ConnectMember--;
        }
        SendOnlineCount(clan);
    }

    /// <summary>
    /// clan_member_join: false for an unknown clan, a player already in one, or a clan with an instance while
    /// instance_block_invite is on (clan.cpp:169-171).
    /// </summary>
    public bool Join(Player sd, int clanId)
    {
        if (Search(clanId) is not { } clan) return false;
        if (sd.Character.ClanId is > 0) return false;
        if (InstanceOf(clan.Id) > 0 && Blocks("instance_block_invite")) return false;
        sd.Character.ClanId = clan.Id;
        MemberJoined(sd);
        return true;
    }

    /// <summary>
    /// clan_member_leave: false when the player is in no clan, or the clan has an instance while instance_block_leave is on
    /// (clan.cpp:191-193).
    /// </summary>
    public bool Leave(Player sd)
    {
        if (sd.Character.ClanId is not > 0) return false;
        if (Of(sd) is not { } clan) return false;
        if (InstanceOf(clan.Id) > 0 && Blocks("instance_block_leave")) return false;
        MemberLeft(sd);
        sd.Character.ClanId = 0;
        Send(sd, new ZcAckClanLeave());
        return true;
    }

    /// <summary>
    /// clif_parse_clan_chat + clan_send_message: text is "name : message" as the client sends it; the whole text goes to
    /// every online member with an empty member name (the name is in the text already).
    /// </summary>
    public bool Message(Player sd, byte[] text)
    {
        var len = Array.IndexOf(text, (byte)0);
        if (len < 0) len = text.Length;
        if (len == 0) return false;
        // clif_process_message: the text must start with the sender's own name and " : "
        var prefix = Encoding.Latin1.GetBytes(sd.Character.Name + " : ");
        if (len < prefix.Length || !text.AsSpan(0, prefix.Length).SequenceEqual(prefix)) return false;
        PlayerIdle.Touch(sd, PlayerIdle.Chat); // clif_process_message (clif.cpp:10567-10568)
        Player[] members;
        lock (_lock)
        {
            var clan = _clans.Values.FirstOrDefault(c => c.Members.Contains(sd));
            if (clan is null) return false;
            members = clan.Members.ToArray();
        }
        var message = new byte[len + 1];
        text.AsSpan(0, len).CopyTo(message);
        var packet = new ZcNotifyClanChat { MemberName = [], Message = message };
        foreach (var m in members) Send(m, packet);
        return true;
    }

    /// <summary>clif_clan_basicinfo: map as "&lt;map&gt;.gat" (mapindex_getmapname_ext), allies first, then antagonists.</summary>
    public static ZcClaninfo BasicInfo(Clan clan)
    {
        var p = new ZcClaninfo
        {
            ClanId = (uint)clan.Id,
            ClanName = Encoding.Latin1.GetBytes(clan.Name),
            MasterName = Encoding.Latin1.GetBytes(clan.Master),
            Map = Encoding.Latin1.GetBytes(clan.Map + ".gat"),
            AllyCount = (byte)clan.AllianceCount(0),
            AntagonistCount = (byte)clan.AllianceCount(1),
        };
        for (var flag = 0; flag < 2; flag++)
            foreach (var a in clan.Alliances)
                if (a.ClanId > 0 && a.Opposition == flag)
                    p.Names.Add(new ClanRelationName { Name = Encoding.Latin1.GetBytes(a.Name) });
        return p;
    }

    /// <summary>clif_clan_onlinecount: to every online member.</summary>
    private void SendOnlineCount(Clan clan)
    {
        Player[] members;
        short connect;
        lock (_lock)
        {
            members = clan.Members.ToArray();
            connect = (short)clan.ConnectMember;
        }
        var packet = new ZcNotifyClanConnectinfo { NumConnect = connect, NumTotal = (short)clan.MaxMember };
        foreach (var m in members) Send(m, packet);
    }
}
