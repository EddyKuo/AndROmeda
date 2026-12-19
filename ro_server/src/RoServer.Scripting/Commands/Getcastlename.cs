// Ported from rathena src/map/script.cpp:14020-14027 (BUILDIN_FUNC(getcastlename)) (commit 1c33058), GPL-3.0.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>getcastlename("&lt;castle map&gt;"): the castle's name, "" when the map has no castle.</summary>
public sealed class Getcastlename : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getcastlename"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var r = h.Api!.Castle.Name(NpcCommand.Ctx(st), Getcastledata.MapName(st.GetLatin1(2)));
        st.PushStr(Encoding.Latin1.GetBytes(r.Ok ? r.Value ?? "" : "")); // script_pushstrcopy
        return true;
    }
}
