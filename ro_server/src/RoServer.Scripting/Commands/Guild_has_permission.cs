// Ported from rathena src/map/script.cpp:11000-11030 (BUILDIN_FUNC(guild_has_permission)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>guild_has_permission(&lt;permission&gt;{,&lt;char id&gt;}): GUILD_PERM_INVITE / EXPEL / STORAGE of the player's position.</summary>
public sealed class Guild_has_permission : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["guild_has_permission"];

    private const int GuildPermAll = 0x0001 | 0x0010 | 0x0100; // GUILD_PERM_ALL

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_guild_has_permission", out var cid)) return false;
        var permission = st.GetNum(2);
        if (permission == 0)
        {
            h.Log("buildin_guild_has_permission: No permission given.");
            return false;
        }
        if ((permission & GuildPermAll) == 0)
        {
            h.Log($"buildin_guild_has_permission: Invalid permission '{permission}'.");
            return false;
        }
        var r = h.Api!.Guild.HasPermission(new CallContext(Caller.Npc(st.Oid), cid), permission);
        st.PushInt(r is { Ok: true, Value: true } ? 1 : 0);
        return true;
    }
}
