// Ported from rathena src/map/script.cpp:22994-23005 (BUILDIN_FUNC(freeloop)) (commit 1c33058), GPL-3.0.
// st.FreeLoop turns off ScriptVm.Run's infinite loop checks (gotocount / cmdcount).
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>freeloop({&lt;toggle&gt;}): sets the flag when given; returns it.</summary>
public sealed class Freeloop : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["freeloop"];

    public bool Run(ScriptState st)
    {
        if (st.HasData(2)) st.FreeLoop = st.GetNum(2) != 0;
        st.PushInt(st.FreeLoop ? 1 : 0);
        return true;
    }
}
