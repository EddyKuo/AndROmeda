// Ported from rathena src/map/script.cpp:12634-12640 (BUILDIN_FUNC(debugmes)) (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>debugmes "&lt;message&gt;";: ShowDebug in the server log.</summary>
public sealed class Debugmes : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["debugmes"];

    public bool Run(ScriptState st)
    {
        var str = st.GetLatin1(2);
        st.Vm.Host.Log($"[Debug]: script debug : {st.Rid} {st.Oid} : {str}");
        return true;
    }
}
