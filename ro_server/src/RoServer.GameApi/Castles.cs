// Guild castles and the War of Emperium switches (§5.4 Social, M4): castle_db and the guild_castle data
// the castle scripts read and write. Values and the interface only; RoServer.Core implements them
// (Core/Social/GuildService.Castles.cs, Core/Api/CastleApiService.cs).
namespace RoServer.GameApi;

/// <summary>A castle (rathena guild_castle: castle_db.yml plus its guild_castle row).</summary>
public sealed record CastleSummary(int CastleId, string Map, string Name, string Event, int WoeType, int GuildId, int Economy,
    int Defense, bool Kafra);

public interface ICastleApi
{
    /// <summary>castle_db.mapname2gc. NotFound when the map has no castle.</summary>
    ApiResult<CastleSummary> Get(CallContext ctx, string map);
    /// <summary>getcastlename: "" when the map has no castle (rathena pushes an empty string).</summary>
    ApiResult<string> Name(CallContext ctx, string map);
    /// <summary>getcastledata. NotFound when the map has no castle; InvalidArgument for an index outside CD_GUILD_ID..CD_MAX-1.</summary>
    ApiResult<int> GetData(CallContext ctx, string map, int index);
    /// <summary>setcastledata (guild_castledatasave; saved like inter_guildcastle_tosql). NotFound / InvalidArgument as GetData.</summary>
    ApiResult SetData(CallContext ctx, string map, int index, int value);
    /// <summary>
    /// agitstart / agitstart2 / agitstart3 (edition 1..3): sets the flag and runs OnAgitStart(2|3) of every NPC.
    /// Value = false when that edition was already running.
    /// </summary>
    ApiResult<bool> AgitStart(CallContext ctx, int edition);
    /// <summary>agitend / agitend2 / agitend3: Value = false when that edition was not running.</summary>
    ApiResult<bool> AgitEnd(CallContext ctx, int edition);
    /// <summary>agitcheck / agitcheck2 / agitcheck3.</summary>
    ApiResult<bool> AgitActive(CallContext ctx, int edition);
    /// <summary>flagemblem: the NPC shows the guild's emblem (0 removes it). NotFound for an unknown NPC.</summary>
    ApiResult FlagEmblem(CallContext ctx, int npcId, int guildId);
    /// <summary>
    /// guardian (mob_spawn_guardian): a guardian on a castle map, at an index 0..7 or (index null) a temporary one.
    /// Value = its unit id, 0 when refused (no castle, bad index, index taken, no free cell, unknown monster).
    /// NotFound for an unknown map.
    /// </summary>
    ApiResult<int> SpawnGuardian(CallContext ctx, string map, int x, int y, string name, int mobId, string eventLabel, int? index);
    /// <summary>guardianinfo: type 0 visible, 1 max HP, 2 HP; -1 when there is no such guardian.</summary>
    ApiResult<int> GuardianInfo(CallContext ctx, string map, int index, int type);
    /// <summary>
    /// maprespawnguildid: flag 1 sends the guild's members on the map to their save point, 2 everyone else, 4 kills the
    /// map's monsters that are not guardians or the Emperium. NotFound for an unknown map.
    /// </summary>
    ApiResult RespawnGuild(CallContext ctx, string map, int guildId, int flag);
}
