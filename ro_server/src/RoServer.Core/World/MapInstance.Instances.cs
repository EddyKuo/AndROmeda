// What a map knows about its instance (rathena map_data instance_id / instance_src_map, src/map/map.hpp:849-850,
// and map_mapid2mapname, src/map/map.cpp:3101-3126, commit 1c33058, GPL-3.0).
namespace RoServer.Core.World;

public sealed partial class MapInstance
{
    /// <summary>mapdata->instance_id: 0 for a map of the map cache.</summary>
    public int InstanceId { get; internal init; }

    /// <summary>mapdata->instance_src_map: the map this one was copied from; null for a map of the map cache.</summary>
    public string? InstanceSource { get; internal init; }

    /// <summary>map_mapid2mapname: what the client loads (the source map of an instance map).</summary>
    public string ClientName => InstanceSource ?? Name;
}
