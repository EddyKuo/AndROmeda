// Ported from rathena src/map/script.cpp:5781-5933 (BUILDIN_FUNC(warpparty)), 5938-6001 (BUILDIN_FUNC(warpguild)) and
// 5695-5740 (BUILDIN_FUNC(areawarp)) (commit 1c33058), GPL-3.0. Who goes where is the server's (Game API
// Unit.WarpParty / WarpGuild / AreaWarp).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>warpparty "&lt;to map&gt;",&lt;x&gt;,&lt;y&gt;,&lt;party id&gt;,{"&lt;from map&gt;",&lt;range x&gt;,&lt;range y&gt;};</summary>
public sealed class Warpparty : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["warpparty"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        var partyId = st.GetNum(5);
        var from = st.GetOptLatin1(6);
        var rx = st.GetOptNum(7);
        var ry = st.GetOptNum(8);
        CallContext ctx;
        if (str is "SavePoint" or "RandomAll")
        {
            if (!st.Vm.Rid2Sd(st, "buildin_warpparty")) return false; // uses the attached player
            ctx = NpcCommand.Ctx(st);
        }
        else ctx = st.Rid != 0 && st.Vm.Host.IsAttached(st.Rid) ? NpcCommand.Ctx(st) : new CallContext(Caller.Npc(st.Oid));
        var r = h.Api!.Unit.WarpParty(ctx, partyId, str, x, y, from, rx, ry);
        if (r.Code == ResultCode.NotFound) return true; // no such party
        if (!r.Ok)
        {
            h.Log($"buildin_warpparty: moving party {partyId} to \"{str}\",{x},{y} failed.");
            return false;
        }
        return true;
    }
}

/// <summary>warpguild "&lt;map name&gt;",&lt;x&gt;,&lt;y&gt;,&lt;guild id&gt;;</summary>
public sealed class Warpguild : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["warpguild"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var str = st.GetLatin1(2);
        var x = st.GetNum(3);
        var y = st.GetNum(4);
        var guildId = st.GetNum(5);
        CallContext ctx;
        if (str == "SavePoint")
        {
            if (st.Rid == 0 || !st.Vm.Host.IsAttached(st.Rid)) return true; // "SavePoint" uses the attached player
            ctx = NpcCommand.Ctx(st);
        }
        else ctx = new CallContext(Caller.Npc(st.Oid));
        var r = h.Api!.Unit.WarpGuild(ctx, guildId, str, x, y);
        return r.Code != ResultCode.InvalidArgument; // an unknown map fails
    }
}

/// <summary>areawarp "&lt;from map&gt;",&lt;x1&gt;,&lt;y1&gt;,&lt;x2&gt;,&lt;y2&gt;,"&lt;to map&gt;",&lt;x3&gt;,&lt;y3&gt;{,&lt;x4&gt;,&lt;y4&gt;};</summary>
public sealed class Areawarp : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["areawarp"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var map = st.GetLatin1(2);
        int x0 = (short)st.GetNum(3), y0 = (short)st.GetNum(4), x1 = (short)st.GetNum(5), y1 = (short)st.GetNum(6);
        var str = st.GetLatin1(7);
        int x2 = (short)st.GetNum(8), y2 = (short)st.GetNum(9), x3 = 0, y3 = 0;
        if (st.HasData(10) && st.HasData(11)) // warp area to area
        {
            if ((x3 = (short)st.GetNum(10)) < 0 || (y3 = (short)st.GetNum(11)) < 0)
            {
                x3 = 0;
                y3 = 0;
            }
            else if (x3 != 0 && y3 != 0)
            {
                // normalize x3/y3 coordinates
                if (x3 < x2) (x3, x2) = (x2, x3);
                if (y3 < y2) (y3, y2) = (y2, y3);
            }
        }
        var r = h.Api!.Unit.AreaWarp(NpcCommand.Ctx(st), map, x0, y0, x1, y1, str, x2, y2, x3, y3);
        return r.Ok;
    }
}
