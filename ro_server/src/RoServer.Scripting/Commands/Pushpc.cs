// Ported from rathena src/map/script.cpp:22604-22641 (BUILDIN_FUNC(pushpc)) and 20631-20651 (BUILDIN_FUNC(setcell))
// (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>pushpc &lt;direction&gt;,&lt;cells&gt;;</summary>
public sealed class Pushpc : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["pushpc"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.Rid2Sd(st, "buildin_pushpc")) return true;
        var dir = st.GetNum(2);
        var cells = st.GetNum(3);
        if (dir is < 0 or >= 8) h.Log($"buildin_pushpc: Invalid direction {dir} specified.");
        h.Api!.Unit.Push(NpcCommand.Ctx(st), (byte)dir, cells); // uint8 dir
        return true;
    }
}

/// <summary>setcell "&lt;map name&gt;",&lt;x1&gt;,&lt;y1&gt;,&lt;x2&gt;,&lt;y2&gt;,&lt;type&gt;,&lt;flag&gt;;</summary>
public sealed class Setcell : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setcell"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var r = h.Api!.Unit.SetCell(NpcCommand.Ctx(st), st.GetLatin1(2), (short)st.GetNum(3), (short)st.GetNum(4),
            (short)st.GetNum(5), (short)st.GetNum(6), st.GetNum(7), st.GetNum(8) != 0);
        if (r.Code == GameApi.ResultCode.InvalidArgument) h.Log($"map_setcell: invalid cell type '{st.GetNum(7)}'");
        return true;
    }
}
