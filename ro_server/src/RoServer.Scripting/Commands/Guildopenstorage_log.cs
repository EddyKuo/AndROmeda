// Ported from rathena src/map/script.cpp:10983-10998 (BUILDIN_FUNC(guildopenstorage_log)) (commit 1c33058), GPL-3.0.
// storage_guild_log_read goes through Game API Guild.StorageLog (Core/Items/GuildStorage.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>guildopenstorage_log({&lt;char id&gt;}): sends the guild storage log; e_guild_storage_log.</summary>
public sealed class Guildopenstorage_log : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["guildopenstorage_log"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 2, "buildin_guildopenstorage_log", out var cid)) return false;
        var r = h.Api!.Guild.StorageLog(new CallContext(Caller.Npc(st.Oid), cid));
        st.PushInt(r.Ok ? r.Value : 3); // GUILDSTORAGE_LOG_FAILED
        return true;
    }
}
