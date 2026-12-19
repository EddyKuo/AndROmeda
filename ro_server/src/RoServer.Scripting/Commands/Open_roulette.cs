// Ported from rathena src/map/script.cpp:26450-26469 (BUILDIN_FUNC(open_roulette)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>open_roulette({&lt;char id&gt;})</summary>
public sealed class Open_roulette : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["open_roulette"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) return false;
        // battle_config.feature_roulette is checked before the player (Unavailable from the API)
        if (!st.Vm.CharId2Sd(st, 2, "buildin_open_roulette", out var rid)) return false;
        var r = api.ItemUi.OpenRoulette(CommandApi.Context(st, rid));
        if (r.Code == ResultCode.Unavailable)
        {
            st.Vm.Host.Log("buildin_open_roulette: Roulette system is disabled.");
            return false;
        }
        return r.Ok;
    }
}
