// @set: sets or shows a script variable of the character (or an account or server one) by name, through the Game API's
// Variables group, so the value is the one the NPC scripts read. Arguments and messages as rathena
// src/map/atcommand.cpp:10168-10272 ACMD_FUNC(set) and conf/msg_conf/map_msg.conf 1367-1375 (commit 1c33058), GPL-3.0.
// The dialog crawler (tools/RoServer.Diff/Crawl.cs) uses it to put quest variables in place before it talks to an NPC.
using System.Globalization;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>ACMD_FUNC(set): "@set name value" sets, "@set name" shows; NPC (.) and instance (') variables are refused.</summary>
    private Result SetVariable(CallContext ctx, string message)
    {
        // sscanf(message, "%45s %127[^\n]s", reg, val)
        var text = message.TrimStart();
        var end = 0;
        while (end < text.Length && !char.IsWhiteSpace(text[end])) end++;
        if (end == 0) return new(false, string.Join('\n', M(1367), M(1368), M(1369), M(1370))); // Usage: @set <variable name> <value> ...
        var reg = text[..Math.Min(end, 45)];
        var rest = text[end..].TrimStart();
        var nl = rest.IndexOf('\n');
        var val = (nl < 0 ? rest : rest[..nl]);
        if (val.Length > 127) val = val[..127];
        var toset = val.Length > 0 ? 2 : 1;

        // "they require a proper script state to function, so allowing them would crash the server"
        if (reg[0] == '.') return new(false, M(1371)); // NPC variables may not be used with @set.
        if (reg[0] == '\'') return new(false, M(1372)); // Instance variables may not be used with @set.

        // sscanf(reg, "%31[^[][%u]", name, &index): without brackets the index is 0
        var bracket = reg.IndexOf('[');
        var name = bracket < 0 ? reg : reg[..bracket];
        if (name.Length > 31) name = name[..31];
        var index = 0;
        if (bracket >= 0)
        {
            var close = reg.IndexOf(']', bracket);
            var digits = reg[(bracket + 1)..(close < 0 ? reg.Length : close)];
            if (!uint.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var u) || u > int.MaxValue) index = 0;
            else index = (int)u;
        }
        var isStr = name.EndsWith('$');

        if (val.Length > 1 && val[0] == '"' && val[^1] == '"') val = val[1..^1]; // strip quotes

        if (toset >= 2)
        {
            var set = isStr
                ? api.Variables.SetText(ctx, name, TextBytes.From(val), index)
                : api.Variables.Set(ctx, name, StrToLl(val), index);
            if (set.Code is ResultCode.NoSubject or ResultCode.NotFound or ResultCode.NotPermitted) return Failed(set);
        }

        if (isStr)
        {
            var value = api.Variables.GetText(ctx, name, index);
            if (value.Code is ResultCode.NoSubject or ResultCode.NotFound) return Failed(new(value.Code));
            var s = value.Ok ? value.Value!.ToString() : "";
            return new(true, s.Length == 0 ? F(1375, reg) : F(1374, reg, s)); // %s is blank. / %s value is now: %s
        }
        var number = api.Variables.Get(ctx, name, index);
        if (number.Code is ResultCode.NoSubject or ResultCode.NotFound) return Failed(new(number.Code));
        return new(true, F(1373, reg, number.Ok ? number.Value : 0)); // %s value is now: %lld
    }

    /// <summary>strtoll(val, nullptr, 10): leading blanks, a sign and digits; 0 without digits, clamped on overflow.</summary>
    private static long StrToLl(string s)
    {
        var i = 0;
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        var neg = false;
        if (i < s.Length && s[i] is '-' or '+') neg = s[i++] == '-';
        decimal v = 0;
        var any = false;
        while (i < s.Length && s[i] is >= '0' and <= '9')
        {
            any = true;
            if (v <= long.MaxValue) v = v * 10 + (s[i] - '0');
            i++;
        }
        if (!any) return 0;
        if (neg) v = -v;
        return (long)Math.Clamp(v, long.MinValue, long.MaxValue);
    }
}
