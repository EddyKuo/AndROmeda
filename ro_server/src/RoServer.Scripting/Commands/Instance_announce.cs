// Ported from rathena src/map/script.cpp:21982-22009 (BUILDIN_FUNC(instance_announce)) and the per-player part of
// buildin_announce_sub (clif_broadcast / clif_broadcast2) (commit 1c33058), GPL-3.0. Each map of the instance gets the
// message through Broadcast.MapAnnounce.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>instance_announce &lt;instance id&gt;,"&lt;text&gt;",&lt;flag&gt;{,&lt;fontColor&gt;{,&lt;fontType&gt;{,&lt;fontSize&gt;{,&lt;fontAlign&gt;{,&lt;fontY&gt;}}}}};</summary>
public sealed class Instance_announce : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["instance_announce"];

    /// <summary>BC_COLOR_MASK (clif.hpp:258), FW_NORMAL (script.hpp:438).</summary>
    private const int BcColorMask = 0x30, FwNormal = 400;

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var instanceId = st.GetNum(2);
        var mes = st.GetStr(3);
        var flag = st.GetNum(4);
        var fontColor = st.HasData(5) ? st.GetStr(5) : null;
        var fontType = st.GetOptNum(6, FwNormal);
        var fontSize = st.GetOptNum(7, 12);
        var fontAlign = st.GetOptNum(8);
        var fontY = st.GetOptNum(9);
        if (instanceId <= 0) instanceId = InstanceIds.Of(st, h, InstanceMode.None);
        var ctx = new CallContext(Caller.Npc(st.Oid));
        if (instanceId <= 0 || h.Api!.Instance.LiveInfo(ctx, instanceId) is not { Ok: true, Value: { } live })
        {
            h.Log("buildin_instance_announce: Instance not found.");
            return false;
        }
        var msg = new BroadcastMessage(new TextBytes(mes), flag & BcColorMask, fontColor is null ? null : StrTol(fontColor),
            (short)fontType, (short)fontSize, (short)fontAlign, (short)fontY);
        foreach (var m in live.Maps) h.Api.Broadcast.MapAnnounce(ctx, m.Map, msg);
        return true;
    }

    /// <summary>strtol(fontColor, nullptr, 0): decimal, 0x hex or 0 octal; stops at the first other character.</summary>
    internal static long StrTol(byte[] s)
    {
        var i = 0;
        while (i < s.Length && (s[i] == ' ' || (s[i] >= '\t' && s[i] <= '\r'))) i++;
        var neg = false;
        if (i < s.Length && s[i] is (byte)'+' or (byte)'-') { neg = s[i] == '-'; i++; }
        var radix = 10;
        if (i + 1 < s.Length && s[i] == '0' && (s[i + 1] | 0x20) == 'x') { radix = 16; i += 2; }
        else if (i < s.Length && s[i] == '0') radix = 8;
        long acc = 0;
        for (; i < s.Length; i++)
        {
            var c = s[i] | 0x20;
            var d = s[i] is >= (byte)'0' and <= (byte)'9' ? s[i] - '0' : c is >= 'a' and <= 'z' ? c - 'a' + 10 : 99;
            if (d >= radix) break;
            acc = Math.Min(acc * radix + d, (long)int.MaxValue + 1);
        }
        return neg ? -acc : acc;
    }
}
