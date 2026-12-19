// Ported from rathena src/map/script.cpp:10970-10981 (BUILDIN_FUNC(guildopenstorage)) (commit 1c33058), GPL-3.0.
// storage_guild_storageopen goes through Game API Guild.OpenStorage (Core/Items/GuildStorage.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>guildopenstorage(): opens the guild storage; e_guild_storage_flags (0 opened .. 5 no permission).</summary>
public sealed class Guildopenstorage : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["guildopenstorage"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.Rid2Sd(st, "buildin_guildopenstorage")) return true; // script_rid2sd failing returns SCRIPT_CMD_SUCCESS
        var r = h.Api!.Guild.OpenStorage(NpcCommand.Ctx(st));
        st.PushInt(r.Ok ? r.Value : 3); // no character: GSTORAGE_NO_GUILD
        return true;
    }
}
