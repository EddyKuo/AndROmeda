// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: BUILDIN_FUNC(openmail) and BUILDIN_FUNC(openauction)
// (PACKETVER 20260219 is past 2015-05-13, so openmail is the error branch), setfalcon 10687-10701, setriding
// 10727-10740, setmadogear 10785-10808, setdragon 22824-22852, getequiprefinecost 26037-26095, classchange 15163-15195,
// nude 15715-15734, delequip 9885-9911, setwall, checkwall and delwall (map_iwall_*: Core/World/Walls.cs).
// The rules are in Core (Units/ScriptUnits.Player.cs); these run in item scripts too, so they use the host's Game API.
// Left out: setdragon logs its unknown color warning before the call (rathena logs it only when it mounts a dragon).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>openmail({&lt;char id&gt;}): the old mail window is not in clients from 2015-05-13 on; always an error.</summary>
public sealed class Openmail : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["openmail"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_openmail", out _)) return false;
        st.Vm.Host.Log("buildin_openmail: This command is not supported for PACKETVER 2015-05-13 or newer.");
        return false;
    }
}

/// <summary>openauction({&lt;char id&gt;}): with feature.auction off, "Auction System is disabled." in red.</summary>
public sealed class Openauction : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["openauction"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_openauction", out var cid) || CommandApi.Api(st) is not { } api) return false;
        api.Unit.OpenAuction(CommandApi.Context(st, cid));
        return true;
    }
}

/// <summary>
/// setfalcon({&lt;flag&gt;{,&lt;char id&gt;}}); setriding({&lt;flag&gt;{,&lt;char id&gt;}});
/// setmadogear({&lt;flag&gt;{,&lt;type&gt;{,&lt;char id&gt;}}}); setdragon({&lt;color&gt;{,&lt;char id&gt;}}) pushes 1 or 0.
/// </summary>
public sealed class Setfalcon : IScriptCommand
{
    private const int MadoRobot = 0, MadoUnused = 1, MadoMax = 3; // e_mado_type (pc.hpp:1203-1208)

    public IReadOnlyList<string> Names { get; } = ["setfalcon", "setriding", "setmadogear", "setdragon"];

    public bool Run(ScriptState st)
    {
        var name = st.FuncName;
        var loc = name == "setmadogear" ? 4 : 3;
        if (!st.Vm.CharId2Sd(st, loc, $"buildin_{name}", out var cid) || CommandApi.Api(st) is not { } api) return false;
        var ctx = CommandApi.Context(st, cid);
        switch (name)
        {
            case "setdragon":
            {
                var color = st.GetOptNum(2);
                if (color is not (>= 0 and <= 5))
                    st.Vm.Host.Log($"script_setdragon: Unknown Color {color} used; changing to green (1)");
                var r = api.Unit.SetMount(ctx, Mount.Dragon, true, color);
                st.PushInt(r is { Ok: true, Value: true } ? 1 : 0);
                return true;
            }
            case "setmadogear":
            {
                var on = !st.HasData(2) || st.GetNum(2) != 0;
                var type = MadoRobot;
                if (st.HasData(3))
                {
                    type = st.GetNum(3) & 0xFFFF; // uint16
                    if (type == MadoUnused || type >= MadoMax)
                    {
                        st.Vm.Host.Log($"buildin_setmadogear: Invalid mado gear type {type}, defaulting to robot...");
                        type = MadoRobot;
                    }
                }
                api.Unit.SetMount(ctx, Mount.Madogear, on, type);
                return true;
            }
            default:
            {
                var on = !st.HasData(2) || st.GetNum(2) != 0;
                api.Unit.SetMount(ctx, name == "setfalcon" ? Mount.Falcon : Mount.Riding, on, 0);
                return true;
            }
        }
    }
}

/// <summary>getequiprefinecost(&lt;equip slot&gt;,&lt;type&gt;,&lt;information&gt;{,&lt;char id&gt;})</summary>
public sealed class Getequiprefinecost : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getequiprefinecost"];

    public bool Run(ScriptState st)
    {
        var slot = st.GetNum(2);
        var type = st.GetNum(3);
        var info = st.GetNum(4);
        if (!st.Vm.CharId2Sd(st, 5, "buildin_getequiprefinecost", out var cid) || CommandApi.Api(st) is not { } api)
        {
            st.PushInt(0);
            return false;
        }
        var r = api.Unit.EquipRefineCost(CommandApi.Context(st, cid), slot, type, info);
        if (r.Code == ResultCode.InvalidArgument)
        {
            st.PushInt(-1);
            return false;
        }
        st.PushInt(r.Ok ? r.Value : -1);
        return true;
    }
}

/// <summary>classchange &lt;view id&gt;{,"&lt;NPC name&gt;"{,&lt;flag&gt;}}: flag BC_SELF shows it to the attached player only.</summary>
public sealed class Classchange : IScriptCommand
{
    private const int BcSelf = 3; // broadcast_flags (clif.hpp:244-250)

    public IReadOnlyList<string> Names { get; } = ["classchange"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) return false;
        var classId = st.GetNum(2);
        var ctx = st.Vm.Host.Context(st);
        var npcId = st.Oid;
        if (st.HasData(3) && st.GetStr(3) is { Length: > 0 } name)
        {
            npcId = api.Npc.Find(ctx, CType.Latin1(name)) is { Ok: true } f ? f.Value : 0;
            if (npcId == 0) return false; // nd == nullptr
        }
        else if (npcId == 0) return false;
        var self = st.HasData(4) && st.GetNum(4) == BcSelf;
        return api.Npc.ClassChange(ctx, npcId, classId, self).Ok;
    }
}

/// <summary>nude({&lt;char id&gt;})</summary>
public sealed class Nude : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["nude"];

    public bool Run(ScriptState st)
    {
        if (!st.Vm.CharId2Sd(st, 2, "buildin_nude", out var cid) || CommandApi.Api(st) is not { } api) return false;
        api.Unit.Nude(CommandApi.Context(st, cid));
        return true;
    }
}

/// <summary>delequip &lt;equipment slot&gt;{,&lt;char id&gt;}: 1 when deleted; no item there ends the script.</summary>
public sealed class Delequip : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["delequip"];

    public bool Run(ScriptState st)
    {
        var pos = st.GetNum(2);
        if (!st.Vm.CharId2Sd(st, 3, "buildin_delequip", out var cid) || CommandApi.Api(st) is not { } api)
        {
            st.State = ScriptRunState.End;
            return false;
        }
        var r = api.Unit.DeleteEquip(CommandApi.Context(st, cid), pos);
        if (!r.Ok)
        {
            st.Vm.Fail(st, $"buildin_delequip: No item equipped at pos {pos} (CID={cid}).");
            return false;
        }
        st.PushInt(r.Value ? 1 : 0);
        return true;
    }
}

/// <summary>
/// setwall "&lt;map&gt;",&lt;x&gt;,&lt;y&gt;,&lt;size&gt;,&lt;dir&gt;,&lt;shootable&gt;,"&lt;name&gt;";
/// checkwall("&lt;name&gt;"); delwall "&lt;name&gt;"
/// </summary>
public sealed class Setwall : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setwall", "checkwall", "delwall"];

    public bool Run(ScriptState st)
    {
        if (CommandApi.Api(st) is not { } api) return false;
        var ctx = st.Vm.Host.Context(st);
        switch (st.FuncName)
        {
            case "checkwall":
                st.PushInt(api.Unit.WallExists(ctx, st.GetLatin1(2)) is { Ok: true, Value: true } ? 1 : 0);
                return true;
            case "delwall":
            {
                var name = st.GetLatin1(2);
                if (api.Unit.RemoveWall(ctx, name).Ok) return true;
                st.Vm.Host.Log($"buildin_delwall: wall \"{name}\" does not exist.");
                return false;
            }
            default:
            {
                var map = st.GetLatin1(2);
                int x = st.GetNum(3), y = st.GetNum(4), size = st.GetNum(5), dir = st.GetNum(6);
                var shootable = st.GetNum(7) != 0;
                var name = st.GetLatin1(8);
                api.Unit.SetWall(ctx, map, x, y, size, dir, shootable, name); // an unknown map does nothing
                return true;
            }
        }
    }
}
