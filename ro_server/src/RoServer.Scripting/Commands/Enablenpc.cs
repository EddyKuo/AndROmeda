// Ported from rathena src/map/script.cpp:12339-12391 (BUILDIN_FUNC(enablenpc) and its BUILDIN_DEF2 names,
// script.cpp:28109-28116) (commit 1c33058), GPL-3.0. npc_enable_target is Game API Npc.SetView
// (MapInstance.Npcs.cs SetNpcView). The char id argument of the cloak commands is a character id.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>enablenpc / disablenpc / hideonnpc / hideoffnpc / cloakonnpc / cloakoffnpc {"&lt;NPC name&gt;"{,&lt;char id&gt;}}; cloakonnpcself / cloakoffnpcself {"&lt;NPC name&gt;"}</summary>
public sealed class Enablenpc : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } =
        ["enablenpc", "disablenpc", "hideoffnpc", "hideonnpc", "cloakoffnpc", "cloakonnpc", "cloakoffnpcself", "cloakonnpcself"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var command = st.FuncName;
        var flag = command switch
        {
            "enablenpc" => NpcView.Enable,
            "disablenpc" => NpcView.Disable,
            "hideoffnpc" => NpcView.HideOff,
            "hideonnpc" => NpcView.HideOn,
            "cloakoffnpc" or "cloakoffnpcself" => NpcView.CloakOff,
            _ => NpcView.CloakOn,
        };
        int npcId;
        string? name = null;
        if (st.HasData(2))
        {
            name = st.GetLatin1(2);
            npcId = NpcCommand.NpcByName(st, h, name);
        }
        else npcId = st.Oid;
        var visible = flag is NpcView.Enable or NpcView.HideOff or NpcView.CloakOff; // NPCVIEW_VISIBLE
        if (npcId == 0)
        {
            h.Log(name is not null
                ? $"buildin_{command}: Attempted to {(visible ? "show" : "hide")} a non-existing NPC '{name}' (flag={(int)flag})."
                : $"buildin_{command}: Attempted to {(visible ? "show" : "hide")} a non-existing NPC (flag={(int)flag}).");
            return false;
        }
        var charId = 0;
        if (st.HasData(3)) charId = st.GetNum(3);
        else if (command is "cloakoffnpcself" or "cloakonnpcself")
        {
            if (!st.Vm.Rid2Sd(st, "buildin_" + command)) return true;
            charId = st.Rid;
        }
        return h.Api!.Npc.SetView(NpcCommand.Ctx(st), npcId, flag, charId).Ok;
    }
}
