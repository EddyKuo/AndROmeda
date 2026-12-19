// Ported from rathena src/map/script.cpp:15281-15353 (BUILDIN_FUNC(soundeffect), BUILDIN_FUNC(soundeffectall)),
// 6977-7024 (BUILDIN_FUNC(viewpoint), BUILDIN_FUNC(viewpointmap)), 15796-15816 (BUILDIN_FUNC(dispbottom)) and
// 22745-22786 (BUILDIN_FUNC(showdigit)) (commit 1c33058), GPL-3.0.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>soundeffect "&lt;effect filename&gt;",&lt;type&gt;;</summary>
public sealed class Soundeffect : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["soundeffect"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (st.Vm.Rid2Sd(st, "buildin_soundeffect"))
            h.Api!.Unit.Sound(NpcCommand.Ctx(st), st.GetLatin1(2), st.GetNum(3));
        return true;
    }
}

/// <summary>soundeffectall "&lt;effect filename&gt;",&lt;type&gt;{,"&lt;map name&gt;"}{,&lt;x0&gt;,&lt;y0&gt;,&lt;x1&gt;,&lt;y1&gt;};</summary>
public sealed class Soundeffectall : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["soundeffectall"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var ctx = st.Rid != 0 && st.Vm.Host.IsAttached(st.Rid) ? NpcCommand.Ctx(st) : new CallContext(Caller.Npc(st.Oid)); // sd, else the NPC
        var name = st.GetLatin1(2);
        var type = st.GetNum(3);
        if (!st.HasData(4)) h.Api!.Unit.SoundAll(ctx, name, type, null, 0, 0, -1, -1); // area around
        else if (!st.HasData(5)) h.Api!.Unit.SoundAll(ctx, name, type, st.GetLatin1(4), 0, 0, -1, -1); // entire map
        else if (st.HasData(8)) // specified part of map
            h.Api!.Unit.SoundAll(ctx, name, type, st.GetLatin1(4), st.GetNum(5), st.GetNum(6), st.GetNum(7), st.GetNum(8));
        else h.Log("buildin_soundeffectall: insufficient arguments for specific area broadcast.");
        return true;
    }
}

/// <summary>viewpoint &lt;action&gt;,&lt;x&gt;,&lt;y&gt;,&lt;point number&gt;,&lt;color&gt;{,&lt;char id&gt;};</summary>
public sealed class Viewpoint : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["viewpoint"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 7, "buildin_viewpoint", out var cid))
        {
            st.State = ScriptRunState.End;
            return false;
        }
        h.Api!.Unit.ViewPoint(UnitCommand.For(st, cid), null, st.GetNum(2), st.GetNum(3), st.GetNum(4), st.GetNum(5), st.GetNum(6));
        return true;
    }
}

/// <summary>viewpointmap "&lt;map name&gt;",&lt;action&gt;,&lt;x&gt;,&lt;y&gt;,&lt;point number&gt;,&lt;color&gt;;</summary>
public sealed class Viewpointmap : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["viewpointmap"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var map = st.GetLatin1(2);
        if (!NpcCommand.MapExists(st, h, map))
        {
            h.Log($"buildin_viewpointmap: Unknown map name {map}.");
            return false;
        }
        h.Api!.Unit.ViewPoint(NpcCommand.Ctx(st), map, st.GetNum(3), st.GetNum(4), st.GetNum(5), st.GetNum(6), st.GetNum(7));
        return true;
    }
}

/// <summary>dispbottom "&lt;message&gt;"{,&lt;color&gt;{,&lt;char id&gt;}};</summary>
public sealed class Dispbottom : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["dispbottom"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (!st.Vm.CharId2Sd(st, 4, "buildin_dispbottom", out var cid)) return false;
        var message = st.GetStr(2);
        var colored = st.HasData(3);
        h.Api!.Unit.ShowMessage(UnitCommand.For(st, cid), new TextBytes(message), colored, colored ? st.GetNum(3) : 0);
        return true;
    }
}

/// <summary>showdigit &lt;value&gt;{,&lt;type&gt;};</summary>
public sealed class Showdigit : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["showdigit"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid)) return true; // script_rid2sd
        var value = st.GetNum(2);
        var type = st.HasData(3) ? (uint)st.GetNum(3) : 0;
        switch (type)
        {
            case 0:
                break;
            case 1:
            case 2:
                value = -Math.Abs(value); // the negative value of it as starting value
                break;
            case 3:
                value = Math.Abs(value);
                if (value > 99)
                {
                    h.Log($"buildin_showdigit: type 3 can display 2 digits at max. Capping value {value} to 99...");
                    value = 99;
                }
                break;
            default:
                h.Log($"buildin_showdigit: Invalid type {type}.");
                return false;
        }
        h.Api!.Unit.ShowDigit(NpcCommand.Ctx(st), (int)type, value);
        return true;
    }
}
