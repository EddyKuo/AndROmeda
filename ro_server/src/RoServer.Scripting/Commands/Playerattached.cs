// Ported from rathena src/map/script.cpp:11946-11953 (BUILDIN_FUNC(playerattached)) (commit 1c33058), GPL-3.0.
// rathena's st->rid is the account id; here it is the character id, so the account id is looked up.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>playerattached()</summary>
public sealed class Playerattached : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["playerattached"];

    public bool Run(ScriptState st)
    {
        if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid))
        {
            st.PushInt(0);
            return true;
        }
        st.PushInt(st.Vm.Host is NpcRuntime rt ? rt.AccountOf(st.Rid) : st.Rid);
        return true;
    }
}
