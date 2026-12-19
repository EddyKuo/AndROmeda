// Ported from rathena src/map/script.cpp:14593-14631 (BUILDIN_FUNC(guardian)) (commit 1c33058), GPL-3.0.
// Spawning: Game API Castle.SpawnGuardian (Core/Social/GuildService.Guardians.cs, mob_spawn_guardian).
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>guardian("&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;,"&lt;name to show&gt;",&lt;mob id&gt;{,"&lt;event label&gt;"}{,&lt;guardian index&gt;}) -&gt; &lt;id&gt;</summary>
public sealed class Guardian : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["guardian"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        var str = st.GetLatin1(5);
        var cls = st.GetNum(6);
        var evt = "";
        int? guardian = null;
        if (st.HasData(8))
        {
            // "<event label>",<guardian index>
            evt = st.GetLatin1(7);
            guardian = st.GetNum(8);
        }
        else if (st.HasData(7))
        {
            if (st.IsString(7)) evt = st.GetLatin1(7); // "<event label>"
            else guardian = st.GetNum(7); // <guardian index>
        }
        Donpcevent.CheckEvent(st, evt);
        var r = h.Api!.Castle.SpawnGuardian(NpcCommand.Ctx(st), mapname, x, y, str, cls, evt, guardian);
        if (!r.Ok) h.Log($"mob_spawn_guardian: Map [{mapname}] not found.");
        st.PushInt(r.Ok ? r.Value : 0);
        return true;
    }
}
