// Ported from rathena src/map/script.cpp:22166-22219 (BUILDIN_FUNC(instance_check_clan)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Commands;

/// <summary>instance_check_clan(&lt;clan id&gt;{,&lt;amount&gt;{,&lt;min&gt;{,&lt;max&gt;}}})</summary>
public sealed class Instance_check_clan : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_check_clan"];

    public bool Run(ScriptState st) => InstanceCheck.Run(st, "clan", InstanceMode.Clan);
}
