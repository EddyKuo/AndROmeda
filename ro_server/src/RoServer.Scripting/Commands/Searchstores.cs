// Ported from rathena src/map/script.cpp:22686-22741 (BUILDIN_FUNC(searchstores)) (commit 1c33058), GPL-3.0.
// searchstore_open is Game API Market.OpenSearchStore (Core/Items/SearchStore.cs).
// "all" searches every map (rathena stores map id 0), "this" or no map the player's own map.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>searchstores &lt;uses&gt;,&lt;effect&gt;{,"&lt;map name&gt;"};</summary>
public sealed class Searchstores : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["searchstores"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_searchstores")) return false;
        if (CommandApi.Api(st) is not { } api) return false;
        var uses = st.GetNum(2);
        if (uses is < 1 or > byte.MaxValue)
        {
            st.Vm.Host.Log($"buildin_searchstores: The amount of uses must be a number between 1 and {byte.MaxValue}.");
            return false;
        }
        var effect = st.GetNum(3);
        if (effect is < 0 or > 1) // SEARCHSTORE_EFFECT_NORMAL .. SEARCHSTORE_EFFECT_MAX
        {
            st.Vm.Host.Log($"buildin_searchstores: Invalid effect id {effect}, specified.");
            return false;
        }
        var ctx = CommandApi.Context(st, st.Rid);
        string? map;
        var mapname = st.GetOptLatin1(4, "this");
        if (string.Equals(mapname, "all", StringComparison.OrdinalIgnoreCase)) map = null;
        else if (string.Equals(mapname, "this", StringComparison.OrdinalIgnoreCase)) map = api.Player.Get(ctx, st.Rid) is { Ok: true, Value: { } p } ? p.Position.Map : null;
        else map = mapname;
        var r = api.Market.OpenSearchStore(ctx, uses, effect, map);
        if (r.Code == ResultCode.InvalidArgument)
        {
            st.Vm.Host.Log($"buildin_searchstores: Invalid map name {mapname}.");
            return false;
        }
        return true; // Unavailable: the window was already open (searchstore_open returns quietly)
    }
}
