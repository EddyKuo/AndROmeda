// Ported from rathena src/map/script.cpp:23286-23344 (BUILDIN_FUNC(npcskill)) (commit 1c33058), GPL-3.0.
// The NPC's status (status_calc_npc) and the cast are the server's (Units/ScriptUnits.cs NpcSkill).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>npcskill &lt;skill id&gt;|"&lt;skill name&gt;",&lt;skill lvl&gt;,&lt;stat point&gt;,&lt;NPC level&gt;;</summary>
public sealed class Npcskill : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["npcskill"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.Rid2Sd(st, "buildin_npcskill")) return true;
        var isName = st.IsString(2);
        var skill = isName ? st.GetLatin1(2) : st.GetNum(2).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var level = st.GetNum(3);
        var statPoint = st.GetNum(4);
        var npcLevel = st.GetNum(5);
        var r = h.Api!.Unit.NpcSkill(NpcCommand.Ctx(st), skill, level, statPoint, npcLevel);
        switch (r.Code)
        {
            case ResultCode.Ok:
                return true;
            case ResultCode.NotFound:
                h.Log(isName ? $"buildin_npcskill: Invalid skill name {skill}." : $"buildin_npcskill: Invalid skill ID {skill}.");
                return false;
            case ResultCode.InvalidArgument:
                h.Log($"npcskill: stat point or level exceeded the maximum ({statPoint}, {npcLevel}).");
                return false;
            default:
                return false; // nd == nullptr
        }
    }
}
