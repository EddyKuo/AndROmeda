// Ported from rathena src/map/script.cpp:15596-15632 (BUILDIN_FUNC(specialeffect)) (commit 1c33058), GPL-3.0.
// clif_specialeffect is Game API Npc.Effect (ZC_NOTIFY_EFFECT2). Left out: send targets other than ALL_CLIENT,
// ALL_SAMEMAP, AREA and SELF go to AREA; the effect id is only checked to be above EF_NONE (no EF_MAX table).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>specialeffect &lt;effect number&gt;{,&lt;send_target&gt;{,"&lt;NPC Name&gt;"}};</summary>
public sealed class Specialeffect : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["specialeffect"];

    /// <summary>EF_NONE (src/map/clif.hpp e_effect).</summary>
    internal const int EfNone = -1;

    /// <summary>send_target (src/map/clif.hpp:80-112): ALL_CLIENT 0, ALL_SAMEMAP 1, AREA 2, SELF 24 (after DUEL 22, DUEL_WOS 23); others go to AREA.</summary>
    internal static NpcTalkTarget Target(int t) => t switch { 0 => NpcTalkTarget.All, 1 => NpcTalkTarget.Map, 24 => NpcTalkTarget.Self, _ => NpcTalkTarget.Area };

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var unit = st.Oid;
        var type = st.GetNum(2);
        var target = st.GetOptNum(3, 2);
        if (unit == 0) return true;
        if (type <= EfNone)
        {
            h.Log($"buildin_specialeffect: unsupported effect id {type}");
            return false;
        }
        if (st.HasData(4))
        {
            var name = st.GetLatin1(4);
            unit = NpcCommand.NpcByName(st, h, name);
            if (unit == 0)
            {
                h.Log($"buildin_specialeffect: Unknown NPC \"{name}\"");
                return false;
            }
        }
        if (Target(target) == NpcTalkTarget.Self && !st.Vm.Rid2Sd(st, "buildin_specialeffect")) return false;
        h.Api!.Npc.Effect(NpcCommand.Ctx(st), unit, type, Target(target));
        return true;
    }
}
