// Ported from rathena src/map/script.cpp:15226-15276 (BUILDIN_FUNC(playBGM), BUILDIN_FUNC(playBGMall))
// (commit 1c33058), GPL-3.0.
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>playBGM "&lt;BGM filename&gt;";</summary>
public sealed class PlayBGM : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["playBGM"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (st.Vm.Rid2Sd(st, "buildin_playBGM")) h.Api!.Unit.PlayBgm(NpcCommand.Ctx(st), st.GetLatin1(2));
        return true;
    }
}

/// <summary>playBGMall "&lt;BGM filename&gt;"{,"&lt;map name&gt;"{,&lt;x0&gt;,&lt;y0&gt;,&lt;x1&gt;,&lt;y1&gt;}};</summary>
public sealed class PlayBGMall : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["playBGMall"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        var ctx = NpcCommand.Ctx(st);
        if (st.HasData(7)) // specified part of map
            h.Api!.Unit.PlayBgmAll(ctx, name, st.GetLatin1(3), st.GetNum(4), st.GetNum(5), st.GetNum(6), st.GetNum(7));
        else if (st.HasData(3)) // entire map
            h.Api!.Unit.PlayBgmAll(ctx, name, st.GetLatin1(3), 0, 0, -1, -1);
        else // entire server
            h.Api!.Unit.PlayBgmAll(ctx, name, null, 0, 0, -1, -1);
        return true;
    }
}
