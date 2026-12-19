// @where, @who (@whois, @who2, @who3, @whomap, @whomap2, @whomap3) and @showmobs: where players and monsters are.
// Ported from rathena src/map/atcommand.cpp:652-676 ACMD_FUNC(where), 767-873 ACMD_FUNC(who) and 8241-8296
// ACMD_FUNC(showmobs) (commit 1c33058), GPL-3.0. Local batch 26: before it @where and @who did not look at the group
// permissions hide_session and who_display_aid, @who had only display type 1 without the group title, and @who2, @who3,
// @whomap* and @showmobs were msg 153.
// The group levels are PlayerInfo.GroupLevel (pc_get_group_level); PlayerInfo.GmLevel is the group id
// (pc_get_group_id), which @who only uses for "has a title".
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>e_mode MD_STATUSIMMUNE (mob.hpp).</summary>
    private const int MdStatusImmune = 0x4000000;

    private bool HasPerm(CallContext ctx, int charId, int permission) =>
        api.Player.HasPermission(ctx, charId, permission) is { Ok: true, Value: true };

    /// <summary>
    /// ACMD_FUNC(where): @where &lt;char name&gt;. map_nick2sd(name, true) must give a player whose name is exactly the text
    /// (strncmp, so case counts); a player with hide_session in a higher group level than the caller is "not found" unless
    /// the caller has who_display_aid. Without a character (MCP) every player is shown.
    /// </summary>
    private Result Where(CallContext ctx, string message)
    {
        var name = message.Split('\n')[0];
        if (name.Length > 23) name = name[..23];
        if (name.Length == 0) return new(false, M(910)); // Please enter a player name (usage: @where <char name>).
        var me = api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } self } ? self : null;
        var pl = Nick2Sd(ctx, name, allowPartial: true);
        if (pl is null || pl.Name != name
            || (me is not null && HasPerm(ctx, pl.CharId, (int)PcPermission.HideSession) && pl.GroupLevel > me.GroupLevel && !HasPerm(ctx, me.CharId, (int)PcPermission.WhoDisplayAid)))
            return new(false, M(3)); // Character not found.
        return new(true, $"{pl.Name} {pl.Position.Map} {pl.Position.X} {pl.Position.Y}");
    }

    /// <summary>
    /// ACMD_FUNC(who): display type 1 (@who: title, party, guild), 2 ("2" in the command: title, levels, job) or 3 ("3":
    /// CID/AID with who_display_aid, title, location); "map" in the command limits it to a map (the caller's when the
    /// map is missing or unknown). The name filter is a case-insensitive substring. A player with hide_session or under
    /// @hide in a higher group level than the caller is left out. The command is the one typed, as rAthena reads it.
    /// </summary>
    private Result Who(CallContext ctx, string message, string typed)
    {
        var me = api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } self } ? self : null;
        var playerName = "";
        string? mapName = null;
        if (typed.Contains("map", StringComparison.Ordinal))
        {
            var n = Scan.Sscanf(message, "%15s %23s", out var v);
            if (n >= 2) playerName = v[1];
            if (n >= 1 && api.World.GetMap(ctx, v[0]) is { Ok: true, Value: { } m }) mapName = m.Name;
            else if (me is not null) mapName = me.Position.Map; // map_id = sd->m
            else return new(false, M(3));
        }
        else if (Scan.Sscanf(message, "%23s", out var v) >= 1) playerName = v[0];
        var displayType = typed.Contains('2') ? 2 : typed.Contains('3') ? 3 : 1;
        var level = me?.GroupLevel ?? int.MaxValue; // pc_get_group_level(sd); an MCP call sees everyone
        var showAid = me is null || HasPerm(ctx, me.CharId, (int)PcPermission.WhoDisplayAid);

        var r = api.Admin.Who(ctx);
        if (!r.Ok) return Failed(new(r.Code));
        var lines = new List<string>();
        foreach (var pl in r.Value!)
        {
            if ((HasPerm(ctx, pl.CharId, (int)PcPermission.HideSession) || pl.Invisible) && pl.GroupLevel > level) continue; // you can look only lower or same level
            if (!pl.Name.Contains(playerName, StringComparison.OrdinalIgnoreCase)) continue; // search with no case sensitive
            if (mapName is not null && !string.Equals(pl.Position.Map, mapName, StringComparison.OrdinalIgnoreCase)) continue;
            var title = pl.GmLevel > 0 ? F(344, pl.GroupName) : ""; // pc_get_group_id(pl_sd) > 0: "(%s) "
            var line = displayType switch
            {
                2 => F(343, pl.Name) + title + F(347, pl.BaseLevel, pl.JobLevel, JobNameOf(ctx, pl.Class)), // "Name: %s " "| Lv:%d/%d | Job: %s"
                3 => (showAid ? F(912, pl.CharId, pl.AccountId) : "") + F(343, pl.Name) + title
                     + F(348, pl.Position.Map, pl.Position.X, pl.Position.Y), // "(CID:%d/AID:%d) " "| Location: %s %d %d"
                _ => F(343, pl.Name) + title + PartyGuild(ctx, pl.CharId),
            };
            lines.Add(line);
        }
        var count = lines.Count;
        if (mapName is null)
            lines.Add(count switch { 0 => M(28), 1 => M(29), _ => F(30, count) }); // No player found. / 1 player found. / %d players found.
        else
            lines.Add(count switch { 0 => F(54, mapName), 1 => F(55, mapName), _ => F(56, count, mapName) }); // ... in map '%s'.
        return new(true, string.Join('\n', lines));
    }

    /// <summary>" | Party: '%s'" and " | Guild: '%s'" of @who's display type 1.</summary>
    private string PartyGuild(CallContext ctx, int charId)
    {
        var s = "";
        if (api.Social.Of(ctx, charId) is { Ok: true, Value: > 0 } pid && api.Social.Get(ctx, pid.Value) is { Ok: true, Value: { } party })
            s += F(345, party.Name);
        if (api.Guild.IdOf(ctx, charId) is { Ok: true, Value: > 0 } gid && api.Guild.Get(ctx, gid.Value) is { Ok: true, Value: { } guild })
            s += F(346, guild.Name);
        return s;
    }

    /// <summary>job_name(class_): the msg_txt line naming the job.</summary>
    private string JobNameOf(CallContext ctx, int cls) => api.Unit.JobName(ctx, cls) is { Ok: true, Value: { } n } ? n.ToString() : "";

    /// <summary>
    /// ACMD_FUNC(showmobs): @showmobs &lt;monster ID or name&gt;. strtol, else mobdb_searchname; an unknown monster is msg 1250
    /// and a boss (MD_STATUSIMMUNE) without show_bossmobs msg 1251, both returning 0 (no "failed."). A number shows the
    /// monster's Japanese name in msg 1252; then each monster gets a mark on the minimap (Monster.ShowOnMinimap).
    /// </summary>
    private Result ShowMobs(CallContext ctx, string message)
    {
        // sscanf(message, "%99[^\n]", mob_name) < 0: only an empty message (EOF) fails, with no message of its own
        if (message.Length == 0) return new(false, "");
        var mobName = message.Split('\n')[0];
        if (mobName.Length > 99) mobName = mobName[..99];
        if (api.Player.Get(ctx, ctx.Subject) is not { Ok: true, Value: { } me }) return new(false, M(3)); // nullpo
        var number = StrToL(mobName);
        var mobId = number;
        if (mobId == 0) mobId = api.Monster.SearchName(ctx, mobName) is { Ok: true } f ? f.Value : 0; // mobdb_searchname (not Find: no AegisName-first step)
        if (mobId <= 0 || api.Monster.Template(ctx, mobId) is not { Ok: true, Value: { } mob }) // mob_db.find, mobdb_checkid
            return new(true, F(1250, mobName)); // Invalid mob id %s!
        if ((mob.Mode & MdStatusImmune) != 0 && !HasPerm(ctx, me.CharId, (int)PcPermission.ShowBoss)) // If player group does not have access to boss mobs.
            return new(true, M(1251)); // Can't show boss mobs!
        if (mobId == number && mob.Name.Length > 0) mobName = mob.Name; // --ja--
        // msg 1252 goes out before the marks (clif_displaymessage, then clif_viewpoint per monster), so it is sent to the
        // player here instead of being the reply
        api.Unit.DisplayMessage(ctx, me.Name, F(1252, mobName, me.Position.Map)); // Mob Search... %s %s
        var r = api.Monster.ShowOnMinimap(ctx, mobId);
        return r.Code is ResultCode.NotPermitted or ResultCode.NoSubject ? Failed(new(r.Code)) : new(true, "");
    }

    /// <summary>strtol(s, nullptr, 10) cut to int: leading spaces, a sign and the digits; 0 when there are none.</summary>
    private static int StrToL(string s) => Scan.Atoi(s);
}
