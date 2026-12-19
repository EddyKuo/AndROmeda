// Ported from rathena src/map/script.cpp:26499-26520 (BUILDIN_FUNC(is_guild_leader)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>is_guild_leader({&lt;guild id&gt;}): true when the attached player is member[0] of that guild (default: their own).</summary>
public sealed class Is_guild_leader : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["is_guild_leader"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.Rid2Sd(st, "buildin_is_guild_leader"))
        {
            st.PushInt(0);
            return false;
        }
        if (NpcCommand.Host(st) is not { } h) return true;
        var ctx = NpcCommand.Ctx(st);
        var guildId = st.HasData(2) ? st.GetNum(2) : h.Api!.Guild.IdOf(ctx, st.Rid) is { Ok: true } r ? r.Value : 0;
        st.PushInt(h.Api!.Guild.Get(ctx, guildId) is { Ok: true, Value: { } g } && g.MasterCharId == st.Rid ? 1 : 0);
        return true;
    }
}
