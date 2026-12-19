// Guild alliances and oppositions. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/guild.cpp:1839-2112 guild_check_alliance, guild_reqalliance, guild_reply_reqalliance,
//    guild_delalliance, guild_opposition, guild_allianceack; 2630-2638 guild_isallied
//  - src/char/int_guild.cpp:1704-1782 mapif_parse_GuildDeleteAlliance, mapif_parse_GuildAlliance
// Flags as in mmo.hpp: bit 0 = enemy (GUILD_ALLIANCE_TYPE_MASK), 8 = remove (GUILD_ALLIANCE_REMOVE),
// 0x10/0x20 = failure for the first/second guild. Left out: the WoE checks (is_agit_start is false),
// guild_alliance_onlygm needs state.gmaster_flag of the target (kept). @noask is checked by the packet handlers
// (GuildRequests.cs, clif.cpp:14617-14621 and 14676-14680) since local batch 30.
using RoServer.Core.Units;

namespace RoServer.Core.Social;

public sealed partial class GuildService
{
    private const int AllianceTypeMask = 0x01;
    private const int AllianceRemove = 0x08;

    /// <summary>guild_check_alliance: flag 0 allied, 1 enemy.</summary>
    public bool CheckAlliance(int guildId1, int guildId2, int flag)
    {
        lock (Sync)
            return MapSearch(guildId1) is { } g && g.Alliances.Any(a => a.GuildId == guildId2 && a.Opposition == flag);
    }

    /// <summary>guild_isallied.</summary>
    public bool IsAllied(int guildId1, int guildId2)
    {
        lock (Sync)
        {
            if (MapSearch(guildId1) is not { } g) return false;
            var a = g.Alliances.FirstOrDefault(x => x.GuildId == guildId2);
            return a is not null && a.Opposition == 0;
        }
    }

    private int MaxAlliance => Battle.Get("max_guild_alliance", 3);

    /// <summary>guild_reqalliance (CZ_REQ_ALLY_GUILD, guild masters only).</summary>
    public void RequestAlliance(Player sd, Player? tsd)
    {
        lock (Sync)
        {
            if (tsd is null || tsd.Character.GuildId is not > 0) return;
            if (Battle.Get("guild_alliance_onlygm", 0) != 0 && !tsd.GuildState.MasterFlag)
            {
                sd.Client.Send(GuildPackets.AllianceAck(5));
                return;
            }
            if (sd.GuildState.Guild is not { } g || tsd.GuildState.Guild is not { } tg) return;
            if (sd.Character.GuildId == tsd.Character.GuildId) return;
            if (g.AllianceCount(0) >= MaxAlliance) { sd.Client.Send(GuildPackets.AllianceAck(4)); return; }
            if (tg.AllianceCount(0) >= MaxAlliance) { sd.Client.Send(GuildPackets.AllianceAck(3)); return; }
            if (tsd.GuildState.AllianceGuild > 0) { sd.Client.Send(GuildPackets.AllianceAck(1)); return; }
            if (g.Alliances.Any(a => a.GuildId == tsd.Character.GuildId && a.Opposition == 0))
            {
                sd.Client.Send(GuildPackets.AllianceAck(0));
                return;
            }
            tsd.GuildState.AllianceGuild = sd.Character.GuildId ?? 0;
            tsd.GuildState.AllianceAccount = sd.AccountId;
            tsd.Client.Send(GuildPackets.ReqAlliance(sd.AccountId, g.Name));
        }
    }

    /// <summary>guild_reply_reqalliance (CZ_ALLY_GUILD): flag 1 agrees.</summary>
    public void ReplyAlliance(Player sd, int accountId, int flag)
    {
        lock (Sync)
        {
            var tsd = OnlineByAccount(accountId);
            if (tsd is null)
            {
                sd.Client.Send(GuildPackets.AllianceAck(3));
                return;
            }
            if (sd.GuildState.AllianceGuild != tsd.Character.GuildId) return;
            if (flag == 1)
            {
                var g = sd.GuildState.Guild;
                var tg = tsd.GuildState.Guild;
                if (g is null || g.AllianceCount(0) >= MaxAlliance)
                {
                    sd.Client.Send(GuildPackets.AllianceAck(4));
                    tsd.Client.Send(GuildPackets.AllianceAck(3));
                    return;
                }
                if (tg is null || tg.AllianceCount(0) >= MaxAlliance)
                {
                    sd.Client.Send(GuildPackets.AllianceAck(3));
                    tsd.Client.Send(GuildPackets.AllianceAck(4));
                    return;
                }
                var sg = sd.Character.GuildId ?? 0;
                var tgId = tsd.Character.GuildId ?? 0;
                foreach (var a in g.Alliances.ToList())
                    if (a.GuildId == tgId && a.Opposition == 1) CharAlliance(sg, tgId, sd.AccountId, tsd.AccountId, 9);
                foreach (var a in tg.Alliances.ToList())
                    if (a.GuildId == sg && a.Opposition == 1) CharAlliance(tgId, sg, tsd.AccountId, sd.AccountId, 9);
                CharAlliance(sg, tgId, sd.AccountId, tsd.AccountId, 0);
                return;
            }
            sd.GuildState.AllianceGuild = sd.GuildState.AllianceAccount = 0;
            tsd.Client.Send(GuildPackets.AllianceAck(3));
        }
    }

    /// <summary>guild_delalliance (CZ_REQ_DELETE_RELATED_GUILD).</summary>
    public void DeleteAlliance(Player sd, int guildId, int flag)
    {
        lock (Sync) CharAlliance(sd.Character.GuildId ?? 0, guildId, sd.AccountId, 0, flag | AllianceRemove);
    }

    /// <summary>guild_opposition (CZ_REQ_HOSTILE_GUILD).</summary>
    public void Opposition(Player sd, Player? tsd)
    {
        lock (Sync)
        {
            if (sd.GuildState.Guild is not { } g || tsd is null) return;
            if (sd.Character.GuildId == tsd.Character.GuildId) return;
            if (g.AllianceCount(1) >= MaxAlliance)
            {
                sd.Client.Send(GuildPackets.OppositionAck(1));
                return;
            }
            var sg = sd.Character.GuildId ?? 0;
            var tgId = tsd.Character.GuildId ?? 0;
            foreach (var a in g.Alliances.ToList())
            {
                if (a.GuildId != tgId) continue;
                if (a.Opposition == 1)
                {
                    sd.Client.Send(GuildPackets.OppositionAck(2)); // already hostile
                    return;
                }
                CharAlliance(sg, tgId, sd.AccountId, tsd.AccountId, AllianceRemove); // alliance becomes opposition
            }
            CharAlliance(sg, tgId, sd.AccountId, tsd.AccountId, 1);
        }
    }

    /// <summary>mapif_parse_GuildAlliance (char side), then guild_allianceack (map side).</summary>
    private void CharAlliance(int guildId1, int guildId2, int accountId1, int accountId2, int flag)
    {
        _guilds.TryGetValue(guildId1, out var g0);
        _guilds.TryGetValue(guildId2, out var g1);
        if (g0 is not null && g1 is null && (flag & AllianceRemove) != 0)
        {
            // mapif_parse_GuildDeleteAlliance: the other guild is gone.
            var a = g0.Alliances.FirstOrDefault(x => x.GuildId == guildId2);
            if (a is null) return;
            var name = a.Name;
            a.GuildId = 0;
            Persist(g0);
            AllianceAck(guildId1, guildId2, accountId1, accountId2, flag, g0.Name, name, charDone: true);
            return;
        }
        if (g0 is null || g1 is null) return;
        var g = new[] { g0, g1 };
        var n = 2 - (flag & AllianceTypeMask);
        // The char side changes its copy; the map side (guild_allianceack) changes "its" copy the same way.
        // With one copy the map side's change is the one that runs.
        AllianceAck(guildId1, guildId2, accountId1, accountId2, flag, g0.Name, g1.Name, charDone: false);
        for (var i = 0; i < n; i++) Persist(g[i]);
    }

    /// <summary>guild_allianceack.</summary>
    private void AllianceAck(int guildId1, int guildId2, int accountId1, int accountId2, int flag, string name1, string name2, bool charDone)
    {
        var ids = new[] { guildId1, guildId2 };
        var names = new[] { name1, name2 };
        var sd = new[] { OnlineByAccount(accountId1), OnlineByAccount(accountId2) };
        var g = new[] { MapSearch(guildId1), MapSearch(guildId2) };
        var n = 2 - (flag & 1);
        if (sd[0] is { } s0 && (flag & 0x0f) == 0)
            s0.GuildState.AllianceGuild = s0.GuildState.AllianceAccount = 0;
        if ((flag & 0x70) != 0)
        {
            for (var i = 0; i < n; i++)
                sd[i]?.Client.Send(GuildPackets.AllianceAck((flag >> 4) == i + 1 ? 3 : 4));
            return;
        }
        if ((flag & AllianceRemove) == 0)
        {
            for (var i = 0; i < n; i++)
            {
                if (g[i] is not { } gi) continue;
                var slot = gi.Alliances.FirstOrDefault(a => a.GuildId == 0);
                if (slot is null) continue;
                slot.GuildId = ids[1 - i];
                slot.Name = GuildPackets.Cut(names[1 - i], 24);
                slot.Opposition = flag & 1;
            }
        }
        else
        {
            for (var i = 0; i < n; i++)
            {
                if (g[i] is { } gi && !charDone)
                {
                    var a = gi.Alliances.FirstOrDefault(x => x.GuildId == ids[1 - i] && x.Opposition == (flag & 1));
                    if (a is not null) a.GuildId = 0;
                }
                sd[i]?.Client.Send(GuildPackets.DelAlliance(ids[1 - i], flag & 1));
            }
        }
        if ((flag & 0x0f) == 0) sd[1]?.Client.Send(GuildPackets.AllianceAck(2));
        else if ((flag & 0x0f) == 1) sd[0]?.Client.Send(GuildPackets.OppositionAck(0));
        for (var i = 0; i < n; i++)
        {
            if (g[i] is not { } gi) continue;
            for (var j = 0; j < gi.MaxMember; j++)
                if (gi.Members[j].Sd is { } m) Send(m, GuildPackets.AllianceInfo(m));
        }
    }
}
