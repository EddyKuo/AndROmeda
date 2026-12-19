// Ported from rathena src/map/script.cpp:11957-12010 (BUILDIN_FUNC(announce)) (commit 1c33058), GPL-3.0.
// clif_broadcast / clif_broadcast2 / intif_broadcast are Game API Broadcast.Announce.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Commands;

/// <summary>announce "&lt;text&gt;",&lt;flag&gt;{,&lt;fontColor&gt;{,&lt;fontType&gt;{,&lt;fontSize&gt;{,&lt;fontAlign&gt;{,&lt;fontY&gt;{,&lt;char id&gt;}}}}}};</summary>
public sealed class Announce : IScriptCommand
{
    public IReadOnlyList<string> Names { get; } = ["announce"];

    public bool Run(ScriptState st)
    {
        if (NpcCommand.Host(st) is not { } h) return true;
        var mes = st.GetStr(2);
        var flag = st.GetNum(3);
        var message = Message(st, mes, flag, 4);
        var ctx = NpcCommand.Ctx(st);
        if ((flag & (BcTargetMask | BcSourceMask)) != 0)
        {
            // Broadcast source or broadcast region defined
            int source;
            if ((flag & BcNpc) != 0) source = st.Oid; // use NPC as broadcast source
            else
            {
                if (!st.Vm.CharId2Sd(st, 9, "buildin_announce", out var cid)) return true;
                if (h.Api!.Player.Get(ctx, cid) is not { Ok: true, Value: { } p }) return true;
                source = p.AccountId;
            }
            if (source == 0) return true;
            var target = (flag & BcTargetMask) switch
            {
                BcMap => BroadcastTarget.Map,
                BcArea => BroadcastTarget.Area,
                BcSelf => BroadcastTarget.Self,
                _ => BroadcastTarget.All,
            };
            h.Api!.Broadcast.Announce(ctx, message, target, source);
        }
        else h.Api!.Broadcast.Announce(ctx, message, BroadcastTarget.All, 0); // intif_broadcast(2)
        return true;
    }

    /// <summary>BC_* (src/map/clif.hpp:244-257).</summary>
    internal const int BcTargetMask = 0x07, BcSourceMask = 0x08, BcNpc = 0x08, BcColorMask = 0x30;
    internal const int BcMap = 1, BcArea = 2, BcSelf = 3;

    /// <summary>The message and font arguments starting at loc (fontColor string, fontType, fontSize, fontAlign, fontY).</summary>
    internal static BroadcastMessage Message(ScriptState st, byte[] mes, int type, int loc) => new(new TextBytes(mes), type & BcColorMask,
        st.HasData(loc) ? StrTol(st.GetStr(loc)) : null,
        (short)(st.HasData(loc + 1) ? st.GetNum(loc + 1) : 400), // FW_NORMAL
        (short)(st.HasData(loc + 2) ? st.GetNum(loc + 2) : 12),
        (short)(st.HasData(loc + 3) ? st.GetNum(loc + 3) : 0),
        (short)(st.HasData(loc + 4) ? st.GetNum(loc + 4) : 0));

    /// <summary>strtol(fontColor, nullptr, 0): spaces, sign, 0x hex / 0 octal / decimal, stops at the first bad digit.</summary>
    internal static long StrTol(ReadOnlySpan<byte> s)
    {
        var i = 0;
        while (i < s.Length && CType.IsSpace(s[i])) i++;
        var neg = false;
        if (i < s.Length && s[i] is (byte)'+' or (byte)'-') { neg = s[i] == '-'; i++; }
        var radix = 10;
        if (i + 2 < s.Length && s[i] == '0' && s[i + 1] is (byte)'x' or (byte)'X' && CType.IsXDigit(s[i + 2])) { radix = 16; i += 2; }
        else if (i < s.Length && s[i] == '0') radix = 8;
        long v = 0;
        for (; i < s.Length; i++)
        {
            var c = s[i];
            var d = c is >= (byte)'0' and <= (byte)'9' ? c - '0' : c is >= (byte)'a' and <= (byte)'z' ? c - 'a' + 10 : c is >= (byte)'A' and <= (byte)'Z' ? c - 'A' + 10 : 99;
            if (d >= radix) break;
            v = Math.Min(v * radix + d, (long)int.MaxValue + 1); // long is 32-bit on Windows: LONG_MAX
        }
        return Math.Clamp(neg ? -v : v, int.MinValue, int.MaxValue);
    }
}
