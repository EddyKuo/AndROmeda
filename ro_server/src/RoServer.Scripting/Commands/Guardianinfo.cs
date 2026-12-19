// Ported from rathena src/map/script.cpp:14676-14715 (BUILDIN_FUNC(guardianinfo)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>guardianinfo("&lt;map name&gt;", &lt;index&gt;, &lt;type&gt;): type 0 visible, 1 max HP, 2 HP; -1 for none.</summary>
public sealed class Guardianinfo : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["guardianinfo"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mapname = Getcastledata.MapName(st.GetLatin1(2));
        var r = h.Api!.Castle.GuardianInfo(NpcCommand.Ctx(st), mapname, st.GetNum(3), st.GetNum(4));
        st.PushInt(r.Ok ? r.Value : -1);
        return true;
    }
}
