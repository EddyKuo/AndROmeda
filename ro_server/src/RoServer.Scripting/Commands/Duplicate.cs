// Ported from rathena src/map/script.cpp:25685-25789 (BUILDIN_FUNC(duplicate)) and src/map/npc.cpp:5847-5885
// (npc_duplicate_npc: the copy's OnInit runs when it has one) (commit 1c33058), GPL-3.0.
// The copy itself is made by Game API Unit.DuplicateNpc (Core/Units/ScriptUnits.Items.cs DuplicateNpc); a script copy is
// registered here with its source's script, as npc_parse_duplicate exports the source's labels for the new exname.
// The copy's OnInit goes through npc_event_do (NpcRuntime.DoEvent: after the current job on the NPC event actor).
// duplicate_dynamic: src/map/script.cpp:25790-25821 BUILDIN_FUNC(duplicate_dynamic); the copy only its owner sees is made by
// Game API Unit.DuplicateNpcForPlayer (Core/World/GameWorld.DynamicNpcs.cs, npc_duplicate_npc_for_player).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>duplicate "&lt;NPC name&gt;","&lt;map&gt;",&lt;x&gt;,&lt;y&gt;{,"&lt;Duplicate NPC name&gt;"{,&lt;sprite&gt;{,&lt;dir&gt;{,&lt;xs&gt;{,&lt;xy&gt;}}}}};</summary>
public sealed class Duplicate : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["duplicate"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var oldName = st.GetLatin1(2);
        if (h.FindNpc(oldName) == 0)
        {
            h.Log($"buildin_duplicate: No such NPC '{oldName}'.");
            st.PushStr(""u8.ToArray());
            return false;
        }
        var mapName = st.GetLatin1(3);
        if (!NpcCommand.MapExists(st, h, mapName))
        {
            h.Log($"buildin_duplicate: map '{mapName}' in not found!");
            st.PushStr(""u8.ToArray());
            return false;
        }
        var x = (short)st.GetNum(4);
        var y = (short)st.GetNum(5);
        string? name = null;
        if (st.HasData(6))
        {
            name = st.GetLatin1(6);
            if (name.Length > 50) // NPC_NAME_LENGTH
            {
                h.Log($"buildin_duplicate: new NPC name \"{name}\" is too long!");
                st.PushStr(""u8.ToArray());
                return false;
            }
        }
        int? cls = st.HasData(7) ? st.GetNum(7) : null;
        int? dir = st.HasData(8) ? (byte)st.GetNum(8) : null; // uint8 dir
        int? xs = st.HasData(9) ? (short)st.GetNum(9) : null;
        int? ys = st.HasData(10) ? (short)st.GetNum(10) : null;
        var r = h.Api!.Unit.DuplicateNpc(NpcCommand.Ctx(st), new NpcDuplicateSpec(oldName, mapName, x, y, name, cls, dir, xs, ys));
        if (r.Code == ResultCode.InvalidArgument)
        {
            // which coordinate is out of bounds: x first, as rathena checks it first
            var info = h.Api.World.GetMap(NpcCommand.Ctx(st), mapName);
            var (w, ht) = info.Ok ? (info.Value!.Width, info.Value.Height) : (0, 0);
            h.Log(x < 0 || x >= w
                ? $"buildin_duplicate: x coordinate {x} is out of bounds for map {mapName}[0-{w}]!"
                : $"buildin_duplicate: y coordinate {y} is out of bounds for map {mapName}[0-{ht}]!");
        }
        if (!r.Ok)
        {
            st.PushStr(""u8.ToArray());
            return false;
        }
        var copy = r.Value!;
        // an item's duplicate_dynamic (run_script with no NPC) registers the copy with the same NPC runtime
        if ((h as NpcRuntime ?? (h as ItemScriptHost)?.Npcs) is { } rt && rt.Npc(copy.SourceNpcId) is { } src)
        {
            // npc_parse_duplicate: nd->u.scr.script = dnd->u.scr.script, its labels exported for the new exname
            rt.Register(new NpcScriptEntry(copy.NpcId, copy.ExName, src.Name, src.Code));
            rt.DoEvent($"{copy.ExName}::OnInit"); // run OnInit Events (npc_event_do when ev_db has it)
        }
        st.PushStr(System.Text.Encoding.Latin1.GetBytes(copy.ExName));
        return true;
    }
}

/// <summary>duplicate_dynamic("&lt;NPC name&gt;"{,&lt;character ID&gt;});</summary>
public sealed class DuplicateDynamic : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["duplicate_dynamic"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var oldName = st.GetLatin1(2);
        if (h.FindNpc(oldName) == 0)
        {
            h.Log($"buildin_duplicate_dynamic: No such NPC '{oldName}'.");
            st.PushStr(""u8.ToArray());
            return false;
        }
        if (!st.Vm.CharId2Sd(st, 3, "buildin_duplicate_dynamic", out var cid)) // script_charid2sd(3, sd)
        {
            st.PushStr(""u8.ToArray());
            return false;
        }
        var r = h.Api!.Unit.DuplicateNpcForPlayer(CommandApi.Context(st, cid), oldName);
        if (!r.Ok)
        {
            st.PushStr(""u8.ToArray()); // npc_duplicate_npc_for_player returned nullptr: SCRIPT_CMD_SUCCESS
            return true;
        }
        var copy = r.Value!;
        // an item's duplicate_dynamic (run_script with no NPC) registers the copy with the same NPC runtime
        if ((h as NpcRuntime ?? (h as ItemScriptHost)?.Npcs) is { } rt && rt.Npc(copy.SourceNpcId) is { } src)
        {
            // npc_parse_duplicate: the source's script and labels for the new exname, then npc_duplicate_npc's OnInit
            rt.Register(new NpcScriptEntry(copy.NpcId, copy.ExName, src.Name, src.Code));
            rt.DoEvent($"{copy.ExName}::OnInit");
        }
        st.PushStr(System.Text.Encoding.Latin1.GetBytes(copy.ExName));
        return true;
    }
}
