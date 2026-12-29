// Ported from rathena src/map/script.cpp:11188-11212 (BUILDIN_FUNC(guildgetexp)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>guildgetexp &lt;amount&gt;; (Union Of Tribe).</summary>
public sealed class Guildgetexp : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["guildgetexp"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_guildgetexp")) return false;
        if (CommandApi.Api(st) is not { } api) return true;
        var r = api.Guild.GiveExp(CommandApi.Context(st, st.Rid), st.GetNum64(2));
        if (r.Ok) return true;
        st.Vm.Host.Log(r.Code == ResultCode.InvalidArgument
            ? "buildin_guildgetexp: Called with exp <= 0."
            : $"buildin_guildgetexp: Called for player {st.Rid} without a guild.");
        return false;
    }
}
