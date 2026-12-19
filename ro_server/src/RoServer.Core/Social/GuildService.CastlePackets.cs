// The guild window's castle part (PACKETVER 20190731+): the castles the guild owns, their investment and the paid
// teleport into a castle.
// Ported from rathena src/map/clif.cpp:3360-3390 clif_guild_castle_list, 3395-3410 clif_guild_castleinfo,
// 3415-3424 clif_guild_castle_teleport_res, 3429-3451 clif_parse_guild_castle_info_request,
// 3456-3504 clif_parse_guild_castle_teleport_request (commit 1c33058), GPL-3.0.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Social;

public sealed partial class GuildService
{
    /// <summary>e_siege_teleport_result (clif.hpp:748-752).</summary>
    public const int SiegeTpSuccess = 0, SiegeTpNotEnoughZeny = 1, SiegeTpInvalidMode = 2;

    /// <summary>clif_guild_castle_list: ZC_GUILD_AGIT_INFO with the client ids of the castles the guild holds. Call under the lock.</summary>
    private void SendCastleList(Player sd)
    {
        if (sd.Character.GuildId is not > 0 || MapSearch(sd.Character.GuildId.Value) is null) return;
        var gid = sd.Character.GuildId.Value;
        var ids = Castles.Values.OrderBy(c => c.Info.Id).Where(c => c.GuildId == gid && c.Info.ClientId != 0)
            .Select(c => new GuildByte { Value = (byte)(sbyte)c.Info.ClientId }).ToList();
        if (!Castles.Values.Any(c => c.GuildId == gid)) return; // guild_checkcastles(g) <= 0
        Send(sd, new ZcGuildAgitInfo { CastleList = ids });
    }

    /// <summary>clif_parse_guild_castle_info_request (CZ_REQ_AGIT_INVESTMENT): economy and defense of an owned castle.</summary>
    public void CastleInfoRequest(Player sd, int clientId)
    {
        lock (Sync)
        {
            if (sd.Character.GuildId is not > 0 || MapSearch(sd.Character.GuildId.Value) is not { } g) return;
            if (world.Data.Castles.ByClientId(clientId) is not { } info || !Castles.TryGetValue(info.Id, out var gc)) return;
            if (gc.GuildId != g.GuildId) return;
            if (info.ClientId == 0) return; // clif_guild_castleinfo
            Send(sd, new ZcReqAckAgitInvestment { CastleId = (sbyte)info.ClientId, Economy = gc.Economy, Defense = gc.Defense });
        }
    }

    /// <summary>
    /// clif_parse_guild_castle_teleport_request (CZ_REQ_MOVE_GUILD_AGIT): an owner pays WarpCost (WarpCostSiege while the
    /// castle's WoE runs) to go to the castle's warp point. Not from castles or maps without teleport / warp. Call on the
    /// player's map queue.
    /// </summary>
    public void CastleTeleportRequest(Player sd, int clientId)
    {
        CastleInfo info;
        int zeny;
        lock (Sync)
        {
            if (sd.Character.GuildId is not > 0 || MapSearch(sd.Character.GuildId.Value) is not { } g) return;
            if (world.Data.Castles.ByClientId(clientId) is not { } found || !Castles.TryGetValue(found.Id, out var gc)) return;
            info = found;
            if (!info.WarpEnabled) return;
            if (gc.GuildId != g.GuildId) return;
            zeny = info.WarpCost;
            if (_agit[(int)info.Type]) zeny = info.WarpCostSiege; // agit_flag / agit2_flag / agit3_flag of its edition
        }
        if (sd.Map is not { } here) return;
        var f = world.MapFlags;
        if (f.On(here.Name, MapFlags.GvgCastle) || f.On(here.Name, MapFlags.NoTeleport) || f.On(here.Name, MapFlags.NoWarp)) return;
        if (zeny != 0)
        {
            if (sd.Character.Zeny < zeny) // pc_payzeny fails
            {
                sd.Send(new ZcReqAckMoveGuildAgit { Result = SiegeTpNotEnoughZeny });
                return;
            }
            Status.Experience.PayZeny(sd, zeny);
        }
        _ = world.WarpAsync(sd, info.Map, info.WarpX, info.WarpY, here.Random); // pc_setpos CLR_OUTSIGHT
    }
}
