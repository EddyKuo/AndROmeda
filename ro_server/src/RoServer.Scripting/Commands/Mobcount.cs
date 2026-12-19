// Ported from rathena src/map/script.cpp:14369-14405 (buildin_mobcount_sub, BUILDIN_FUNC(mobcount)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>mobcount("&lt;map name&gt;","&lt;event label&gt;")</summary>
public sealed class Mobcount : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["mobcount"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = st.GetLatin1(2);
        var ev = st.GetLatin1(3);
        if (ev != "all") Donpcevent.CheckEvent(st, ev);
        if (mapname == "this")
        {
            if (!st.Vm.Rid2Sd(st, "buildin_mobcount") || h.Api!.Player.Get(NpcCommand.Ctx(st), st.Rid) is not { Ok: true, Value: { } p })
            {
                st.PushInt(-1);
                return true;
            }
            mapname = p.Position.Map;
        }
        // counted on the map's queue; the script waits for it instead of blocking this actor (PRD §5.12)
        return NpcCommand.Wait(st, h, h.Api!.Monster.CountByEventAsync(NpcCommand.Ctx(st), mapname, ev), r =>
        {
            st.PushInt(r.Ok ? r.Value : -1);
            return true;
        });
    }
}
