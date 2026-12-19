// Instance group (§5.4 Instance, M5): memorial dungeons as rathena's instance.cpp runs them.
// Values and the interface only; RoServer.Core implements them (Core/Instances, Core/Api/InstanceApiService.cs).
using System.Text.Json.Serialization;

namespace RoServer.GameApi;

/// <summary>e_instance_mode (rathena src/map/instance.hpp:33-40): who owns an instance.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<InstanceMode>))]
public enum InstanceMode { None = 0, Char = 1, Party = 2, Guild = 3, Clan = 4 }

/// <summary>e_instance_enter (instance.hpp:42-47): the result of instance_enter.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<InstanceEnterResult>))]
public enum InstanceEnterResult { Ok = 0, NoMember = 1, NoInstance = 2, Other = 3 }

/// <summary>One entry of instance_db (s_instance_db). Limits are in seconds, 0 meaning infinite.</summary>
public sealed record InstanceDbInfo(int Id, string Name, long TimeLimit, long IdleTimeout, bool Destroyable,
    string EnterMap, int EnterX, int EnterY, IReadOnlyList<string> AdditionalMaps);

/// <summary>A map of a live instance: its own name (what scripts warp to) and the map it was copied from (what the client loads).</summary>
public sealed record InstanceMapName(string Map, string SourceMap);

/// <summary>
/// A live instance (s_instance_data). Busy is false while it waits in the creation queue (INSTANCE_IDLE).
/// KeepLimit and IdleLimit are Unix times in seconds as the client gets them, 0 for none.
/// </summary>
public sealed record InstanceLiveInfo(int InstanceId, string Name, int DbId, InstanceMode Mode, int OwnerId, bool Busy,
    long KeepLimit, long IdleLimit, IReadOnlyList<InstanceMapName> Maps, int Players);

/// <summary>Memorial dungeons (rathena instance_* script commands).</summary>
public interface IInstanceApi
{
    /// <summary>
    /// instance_create: creates the instance <paramref name="name"/> for the owner (0: the subject's character, party,
    /// guild or clan id) and copies its maps. Value = the new
    /// instance id. On failure the value is rathena's return code: InvalidArgument -1 (unknown instance name or mode),
    /// NotFound -2 (owner not found), Unavailable -3 (the owner has an instance already) or -4 (no free instance id).
    /// </summary>
    ApiResult<int> Create(CallContext ctx, string name, InstanceMode mode, int ownerId);
    /// <summary>instance_destroy: runs OnInstanceDestroy, sends everyone inside to their save point, removes the maps. NotFound when not live.</summary>
    ApiResult Destroy(CallContext ctx, int instanceId);
    /// <summary>
    /// instance_enter for the subject (rathena: instanceId ≤ 0 runs the party checks and ends in NoMember or NoInstance;
    /// the script command passes the subject's party instance). X or Y below 0 take the entry point of instance_db. Value = e_instance_enter (Ok also when the warp itself fails later: pc_setpos is not awaited).
    /// </summary>
    ApiResult<InstanceEnterResult> Enter(CallContext ctx, string name, int x, int y, int instanceId);
    /// <summary>script_instancegetid with IM_NONE: the instance the NPC belongs to, 0 for none (npcId 0 = the calling NPC).</summary>
    ApiResult<int> OfNpc(CallContext ctx, int npcId);
    /// <summary>script_instancegetid with a mode: the instance of the subject's character, party, guild or clan; 0 for none.</summary>
    ApiResult<int> OfSubject(CallContext ctx, InstanceMode mode);
    /// <summary>instance_mapname: the instance's copy of <paramref name="map"/> (the map itself when the instance has no copy). NotFound otherwise.</summary>
    ApiResult<string> MapName(CallContext ctx, string map, int instanceId);
    /// <summary>instance_npcname: "dup_&lt;instance id&gt;_&lt;NPC id&gt;". NotFound for an unknown NPC or instance id ≤ 0.</summary>
    ApiResult<string> NpcName(CallContext ctx, string npcName, int instanceId);
    /// <summary>instance_warpall: warps the members inside the instance to its copy of map. Value = players warped.</summary>
    ApiResult<int> WarpAll(CallContext ctx, string map, int x, int y, int instanceId, bool skipDead);
    /// <summary>instance_check_party: online members (no autotrade) count ≥ amount and all within min..max base level.</summary>
    ApiResult<bool> CheckParty(CallContext ctx, int partyId, int amount, int minLevel, int maxLevel);
    /// <summary>instance_check_guild (same rule for guild members); NotFound for an unknown guild.</summary>
    ApiResult<bool> CheckGuild(CallContext ctx, int guildId, int amount, int minLevel, int maxLevel);
    /// <summary>instance_check_clan; NotFound for an unknown clan.</summary>
    ApiResult<bool> CheckClan(CallContext ctx, int clanId, int amount, int minLevel, int maxLevel);
    /// <summary>instance_info: the instance_db entry. NotFound for an unknown name.</summary>
    ApiResult<InstanceDbInfo> Info(CallContext ctx, string name);
    /// <summary>instance_live_info: a live instance. NotFound when there is none with this id.</summary>
    ApiResult<InstanceLiveInfo> LiveInfo(CallContext ctx, int instanceId);
    /// <summary>
    /// instance_list: ids of live instances with a copy of map (any map when null), optionally only of one mode, in
    /// map order. NotFound for an unknown map.
    /// </summary>
    ApiResult<IReadOnlyList<int>> List(CallContext ctx, string? map, InstanceMode? mode);
}
