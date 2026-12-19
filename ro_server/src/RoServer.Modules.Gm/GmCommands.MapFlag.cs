// @mapflag (ACMD_FUNC(mapflag), rathena src/map/atcommand.cpp:9081-9160, commit 1c33058, GPL-3.0).
// The flag names are the mf_* script constants of e_mapflag (map.hpp:614-698, script_constants.hpp) in lower case,
// as map_getmapflag_name / map_getmapflag_by_name give them (map.cpp:4635-4673). Missing before live batch 22.
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>mf_* names by e_mapflag value; null where no constant is exported (MF_RAIN is commented out, 21 is unused).</summary>
    internal static readonly string?[] MapFlagNames =
    [
        "nomemo", "noteleport", "nosave", "nobranch", "nopenalty", "nozenypenalty", "pvp", "pvp_noparty", "pvp_noguild", "gvg",
        "gvg_noparty", "notrade", "noskill", "nowarp", "partylock", "noicewall", "snow", "fog", "sakura", "leaves", null, null,
        "nogo", "clouds", "clouds2", "fireworks", "gvg_castle", "gvg_dungeon", "nightenabled", "nobaseexp", "nojobexp",
        "nomobloot", "nomvploot", "noreturn", "nowarpto", "pvp_nightmaredrop", "restricted", "nocommand", "nodrop", "jexp",
        "bexp", "novending", "loadevent", "nochat", "noexppenalty", "guildlock", "town", "autotrade", "allowks",
        "monster_noteleport", "pvp_nocalcrank", "battleground", "reset", "nomapchannelautojoin", "nousecart",
        "noitemconsumption", "nosunmoonstarmiracle", "forcemineffect", "nolockon", "notomb", "skill_damage", "nocostume",
        "gvg_te_castle", "gvg_te", "hidemobhpbar", "noloot", "noexp", "privateairship_source", "privateairship_destination",
        "skill_duration", "nocashshop", "norodex", "norenewalexppenalty", "norenewaldroppenalty", "nopetcapture",
        "nobuyingstore", "nodynamicnpc", "nobank", "specialpopup", "nomacrochecker", "invincible_time",
    ];

    /// <summary>Flags @mapflag will not turn on because they need values it cannot give (atcommand.cpp:9112-9120).</summary>
    private static readonly HashSet<string> MapFlagsNeedingValues =
        ["nosave", "pvp_nightmaredrop", "restricted", "nocommand", "bexp", "jexp", "battleground", "skill_damage", "skill_duration"];

    /// <summary>
    /// No name: the flags on at the caller's map (return 1, so "failed" follows). "available": every name, six to a line.
    /// A name: map_setmapflag(m, mf, flag != 0), or the refusal for the flags that need values (return 0).
    /// </summary>
    private Result MapFlag(CallContext ctx, int callerCharId, string message)
    {
        var me = api.Player.Get(ctx, callerCharId);
        if (!me.Ok) return new(false, M(3));
        var map = me.Value!.Position.Map;
        // sscanf(message, "%49s %6hd", flag_name, &flag) < 1
        var words = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            var lines = new List<string> { M(1311), "----------------------------------" }; // Enabled Mapflags in this map:
            for (var i = 0; i < MapFlagNames.Length; i++)
                if (MapFlagNames[i] is { } n && api.World.GetMapFlag(ctx, map, i) is { Ok: true, Value: not 0 })
                    lines.Add(n);
            lines.Add(" ");
            lines.Add(M(1312)); // Usage: "@mapflag monster_noteleport 1" (0=Off | 1=On)
            lines.Add(M(1313)); // Type "@mapflag available" to list the available mapflags.
            return new(false, string.Join('\n', lines));
        }
        var name = words[0].Length > 49 ? words[0][..49] : words[0];
        short flag = 0;
        if (words.Length > 1)
        {
            var d = System.Text.RegularExpressions.Regex.Match(words[1].Length > 6 ? words[1][..6] : words[1], @"^[+-]?\d+");
            if (d.Success) flag = unchecked((short)int.Parse(d.Value));
        }
        if (!name.Equals("available", StringComparison.OrdinalIgnoreCase))
        {
            name = name.ToLowerInvariant();
            var mf = Array.IndexOf(MapFlagNames, name);
            if (mf < 0) return new(false, M(1314) + "\n" + M(1313)); // Invalid flag name or flag.
            if (flag > 0 && MapFlagsNeedingValues.Contains(name))
                return new(true, $"[ @mapflag ] {name} flag cannot be enabled as it requires unique values.");
            api.World.SetMapFlag(ctx, map, mf, flag != 0 ? 1 : 0);
            return new(true, $"[ @mapflag ] {name} flag has been set to {(flag != 0 ? "On" : "Off")} value = {flag}");
        }
        var all = new List<string> { M(1315), "----------------------------------" }; // Available Flags:
        var buf = new System.Text.StringBuilder();
        var j = 0;
        for (var i = 0; i < MapFlagNames.Length; i++)
        {
            if (MapFlagNames[i] is { } n)
            {
                buf.Append(n);
                if (i + 1 < MapFlagNames.Length) buf.Append(", ");
                j++;
            }
            if (i > 0 && (j == 6 || i + 1 == MapFlagNames.Length))
            {
                all.Add(buf.ToString());
                buf.Clear();
                j = 0;
            }
        }
        all.Add(M(1312));
        return new(true, string.Join('\n', all));
    }
}
