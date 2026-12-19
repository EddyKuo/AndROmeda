// Ported from rathena src/map/script.cpp BUILDIN_FUNC(setnpcdisplay), BUILDIN_FUNC(npcspeed), BUILDIN_FUNC(npcwalkto),
// BUILDIN_FUNC(npcstop), BUILDIN_FUNC(unitwalk) (unitwalk and unitwalkto), 19015-19027 (BUILDIN_FUNC(unitexists)) and
// 16053-16093 (BUILDIN_FUNC(getmercinfo)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>setnpcdisplay("&lt;npc name&gt;", "&lt;display name&gt;", &lt;new sprite id&gt;, &lt;new size&gt;) and the shorter forms.</summary>
public sealed class Setnpcdisplay : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["setnpcdisplay"];

    private const int JtFakeNpc = -1; // JT_FAKENPC

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var name = st.GetLatin1(2);
        string? newName = null;
        int classId = JtFakeNpc, size = -1;
        if (st.HasData(4)) classId = st.GetNum(4);
        if (st.HasData(5)) size = st.GetNum(5);
        if (st.IsString(3)) newName = st.GetLatin1(3);
        else classId = st.GetNum(3);
        var npc = NpcCommand.NpcByName(st, h, name);
        if (npc == 0)
        {
            st.PushInt(1); // not found
            return true;
        }
        h.Api!.Unit.NpcDisplay(NpcCommand.Ctx(st), npc, newName, classId, size);
        st.PushInt(0);
        return true;
    }
}

/// <summary>The NPC an npc* command acts on: the named one at loc, else the calling NPC; 0 (logged) when missing.</summary>
internal static class NpcArg
{
    public static int Of(ScriptState st, INpcScriptHost h, int loc)
    {
        if (!st.HasData(loc)) return st.Oid;
        var name = CType.Latin1(st.GetStr(loc));
        var id = NpcCommand.NpcByName(st, h, name);
        if (id == 0) h.Log($"buildin_{st.FuncName}: {name} is a non-existing NPC.");
        return id;
    }
}

/// <summary>npcspeed &lt;speed value&gt;{,"&lt;npc name&gt;"};</summary>
public sealed class Npcspeed : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["npcspeed"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var npc = NpcArg.Of(st, h, 3);
        if (npc == 0) return false;
        var speed = st.GetNum(2);
        if (h.Api!.Unit.NpcSpeed(NpcCommand.Ctx(st), npc, speed).Code == ResultCode.InvalidArgument)
        {
            h.Log($"buildin_npcspeed: invalid speed {speed} (min: 20, max: 1000).");
            return false;
        }
        return true;
    }
}

/// <summary>npcwalkto &lt;x&gt;,&lt;y&gt;{,"&lt;npc name&gt;"};</summary>
public sealed class Npcwalkto : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["npcwalkto"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var npc = NpcArg.Of(st, h, 4);
        if (npc == 0) return false;
        var r = h.Api!.Unit.NpcWalkTo(NpcCommand.Ctx(st), npc, st.GetNum(2), st.GetNum(3));
        if (r.Code == ResultCode.InvalidArgument) h.Log($"buildin_npcwalkto: coordinates {st.GetNum(2)}/{st.GetNum(3)} are out of bounds.");
        else if (!r.Ok) h.Log("buildin_npcwalkto: NPC is not on a map.");
        return r.Ok;
    }
}

/// <summary>npcstop {"&lt;npc name&gt;", {"&lt;flag&gt;"}};</summary>
public sealed class Npcstop : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["npcstop"];

    // e_unit_stop_walking (unit.hpp:104-110): USW_FIXPOS 0x1, USW_MOVE_ONCE 0x2, USW_MOVE_FULL_CELL 0x4, USW_FORCE_STOP 0x8, USW_ALL 0x1F
    private const int UswAll = 0x1F;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var npc = NpcArg.Of(st, h, 2);
        if (npc == 0) return false;
        var flag = -1; // USW_FIXPOS | USW_MOVE_FULL_CELL | USW_FORCE_STOP, force_walk kept
        if (st.HasData(3))
        {
            flag = st.GetNum(3);
            if (flag is < 0 or > UswAll)
            {
                h.Log($"buildin_npcstop: invalid flag {flag}.");
                return false;
            }
        }
        h.Api!.Unit.NpcStop(NpcCommand.Ctx(st), npc, flag);
        return true;
    }
}

/// <summary>unitwalk &lt;GID&gt;,&lt;x&gt;,&lt;y&gt;{,"&lt;event label&gt;"}; unitwalkto &lt;GID&gt;,&lt;target GID&gt;{,"&lt;event label&gt;"};</summary>
public sealed class Unitwalk : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["unitwalk", "unitwalkto"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var gid = UnitCommand.Rid2Bl(st, 2);
        if (gid == 0)
        {
            st.PushInt(0);
            return false;
        }
        var walkTo = st.FuncName == "unitwalkto";
        int x = 0, y = 0, target = 0, off = 5;
        if (!walkTo)
        {
            x = st.GetNum(3);
            y = st.GetNum(4);
        }
        else
        {
            target = st.GetNum(3);
            off = 4;
        }
        string? done = null;
        if (st.HasData(off))
        {
            done = CType.Latin1(st.GetStr(off));
            Donpcevent.CheckEvent(st, done);
        }
        var r = h.Api!.Unit.Walk(NpcCommand.Ctx(st), gid, x, y, target, done);
        switch (r.Code)
        {
            case ResultCode.Ok:
                st.PushInt(r.Value ? 1 : 0);
                return true;
            case ResultCode.Unavailable:
                st.PushInt(0);
                h.Log($"buildin_{st.FuncName}: Unit has already been forced to walk and not reached it's destination yet.");
                return false;
            default:
                if (walkTo) h.Log("buildin_unitwalk: Bad target destination.");
                st.PushInt(0);
                return walkTo ? false : true;
        }
    }
}

/// <summary>unitexists(&lt;GID&gt;)</summary>
public sealed class Unitexists : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["unitexists"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        st.PushInt(h.Api!.Unit.GetData(NpcCommand.Ctx(st), st.GetNum(2)).Code != ResultCode.NotFound ? 1 : 0); // map_id2bl
        return true;
    }
}

/// <summary>getmercinfo(&lt;type&gt;{,&lt;char id&gt;})</summary>
public sealed class Getmercinfo : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["getmercinfo"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 3, "buildin_getmercinfo", out var cid))
        {
            st.PushNil();
            return false;
        }
        var type = st.GetNum(2);
        if (h.Api!.Mercenary.Get(UnitCommand.For(st, cid), cid) is not { Ok: true, Value: { } md })
        {
            if (type == 2) st.PushConstStr(""u8.ToArray());
            else st.PushInt(0);
            return true;
        }
        switch (type)
        {
            case 0: st.PushInt(md.MercId); break;
            case 1: st.PushInt(md.Class); break;
            case 2: st.PushStr(CType.Bytes(md.Name)); break;
            case 3: st.PushInt(md.Faith); break;
            case 4: st.PushInt(md.Calls); break;
            case 5: st.PushInt(md.KillCount); break;
            case 6: st.PushInt((int)Math.Min(md.LifetimeMs, int.MaxValue)); break;
            case 7: st.PushInt(md.Level); break;
            case 8: st.PushInt(md.UnitId); break;
            default:
                h.Log($"buildin_getmercinfo: Invalid type {type} (char_id={cid}).");
                st.PushNil();
                return false;
        }
        return true;
    }
}
