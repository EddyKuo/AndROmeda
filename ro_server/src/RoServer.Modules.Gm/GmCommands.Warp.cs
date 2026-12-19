// @warp (@rura, @mapmove) and @jumpto (@goto, @warpto): the GM moves to a map or to another player.
// Ported from rathena src/map/atcommand.cpp:595-646 ACMD_FUNC(mapmove), 682-724 ACMD_FUNC(jumpto) and
// src/map/map.cpp:2406-2450 map_nick2sd (commit 1c33058), GPL-3.0.
// Before local batch 25 @warp had no MF_NOWARPTO / MF_NOWARP / pc_job_can_entermap check and @jumpto did not exist.
// Left out: warp_get_suggestions after "Map not found." (battle_config warp_suggestions_enabled, "feature.warp_suggestions: off" in
// conf/battle/feature.conf:30).
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    // CellChkNoPass (CELL_CHKNOPASS) is in GmCommands.Clone.cs

    /// <summary>
    /// ACMD_FUNC(mapmove): @warp &lt;map&gt; [x y] or @warp &lt;map&gt;,x,y. The checks run in rAthena's order: map not
    /// found (msg 1), a blocked cell (msg 2 and a free cell within 10), MF_NOWARPTO on the target map or a job that may
    /// not enter it (msg 247), MF_NOWARP on the current map (msg 248); PC_PERM_WARP_ANYWHERE (any_warp) skips both flags.
    /// </summary>
    private async Task<Result> MapMoveAsync(CallContext ctx, string message)
    {
        // sscanf(message, "%15s %6hd %6hd") < 3 && sscanf(message, "%15[^,],%6hd,%6hd") < 1: the second form runs whenever
        // the first did not fill all three, and overwrites what it fills ("@warp prontera 150" reads the map
        // "prontera 150", which is not found, like rAthena)
        string mapName = "";
        short x = 0, y = 0;
        var usage = message.Length == 0;
        if (!usage)
        {
            var n = Scan.Sscanf(message, "%15s %6d %6d", out var v);
            Fill(v, ref mapName, ref x, ref y);
            if (n < 3)
            {
                var n2 = Scan.Sscanf(message, "%15[^,],%6d,%6d", out var w);
                Fill(w, ref mapName, ref x, ref y);
                usage = n2 < 1;
            }
        }
        if (usage) return new(false, M(909)); // Please enter a map (usage: @warp/@rura/@mapmove <mapname> <x> <y>).
        var me = api.Player.Get(ctx, ctx.Subject);
        if (!me.Ok) return new(false, M(3)); // Character not found.

        // mapindex_name2idx / map_mapindex2mapid: m < 0 means on different server! [Kevin]
        if (api.World.GetMap(ctx, mapName) is not { Ok: true, Value: { } target }) return new(false, M(1)); // Map not found.
        var map = target.Name;

        var before = "";
        if ((x != 0 || y != 0) && api.Unit.GetCell(ctx, map, x, y, CellChkNoPass) is { Ok: true, Value: not 0 })
        {
            // This is to prevent the pc_setpos call from printing an error.
            before = M(2); // Invalid coordinates, using random target cell.
            (x, y) = FreeCellOrZero(ctx, map, x, y);
        }
        var anyWarp = api.Player.HasPermission(ctx, ctx.Subject, (int)PcPermission.WarpAnywhere) is { Ok: true, Value: true };
        var groupLevel = api.Unit.GroupLevel(ctx) is { Ok: true } gl ? gl.Value : 0;
        if ((api.World.GetMapFlag(ctx, map, MapFlags.NoWarpTo) is { Ok: true, Value: not 0 } && !anyWarp)
            || api.World.JobCanEnterMap(ctx, map, me.Value!.Class, groupLevel) is not { Ok: true, Value: true })
            return new(false, Join(before, M(247))); // You are not authorized to warp to this map.
        if (api.World.GetMapFlag(ctx, me.Value.Position.Map, MapFlags.NoWarp) is { Ok: true, Value: not 0 } && !anyWarp)
            return new(false, Join(before, M(248))); // You are not authorized to warp from your current map.

        var r = await api.Movement.Warp(ctx, new MapPosition(map, x, y));
        if (r.Code == ResultCode.Unavailable && (x != 0 || y != 0) && before.Length == 0)
        {
            // The cell could not be read from here (Unit.GetCell answers 0 off the map's queue) and pc_setpos found it
            // blocked: the same msg 2 and a random cell.
            before = M(2); // Invalid coordinates, using random target cell.
            r = await api.Movement.Warp(ctx, new MapPosition(map, 0, 0));
        }
        return r.Code switch
        {
            ResultCode.Ok => new(true, Join(before, M(0))), // Warped.
            ResultCode.NoSubject or ResultCode.NotPermitted => Failed(new(r.Code)),
            _ => new(false, Join(before, M(1))), // pc_setpos != SETPOS_OK: Map not found.
        };

        static void Fill(List<string> v, ref string name, ref short px, ref short py)
        {
            if (v.Count >= 1) name = v[0];
            if (v.Count >= 2) px = unchecked((short)Scan.Int(v, 1));
            if (v.Count >= 3) py = unchecked((short)Scan.Int(v, 2));
        }
    }

    /// <summary>map_search_freecell(nullptr, m, &amp;x, &amp;y, 10, 10, 1), or 0,0 (a random cell) when none is free.</summary>
    private (short X, short Y) FreeCellOrZero(CallContext ctx, string map, short x, short y)
    {
        // Unit.FreeCell answers the center when no cell is free; the center is the blocked cell itself
        if (api.Unit.FreeCell(ctx, map, x, y, 10, 10, 1) is { Ok: true, Value: { } c } && (c.X != x || c.Y != y)
            && api.Unit.GetCell(ctx, map, c.X, c.Y, CellChkNoPass) is { Ok: true, Value: 0 })
            return ((short)c.X, (short)c.Y);
        return (0, 0); // Invalid cell, use random spot.
    }

    /// <summary>
    /// ACMD_FUNC(jumpto): @jumpto &lt;char name/ID&gt;. The name is looked up with map_nick2sd(name, true), then as a char
    /// id; MF_NOWARPTO on the target's map (msg 247) and MF_NOWARP on the caller's (msg 248) unless the caller has
    /// any_warp, then the dead check (msg 664). pc_setpos goes to the target's map index and cell, which for a player
    /// still loading a map are already the new ones (pc_setpos sets them before the client answers); rAthena has no
    /// other check for that case.
    /// </summary>
    private async Task<Result> JumpToAsync(CallContext ctx, string message)
    {
        // sscanf(message, "%23[^\n]", atcmd_player_name) < 1
        var name = message.Split('\n')[0];
        if (name.Length > 23) name = name[..23];
        if (name.Length == 0) return new(false, M(911)); // Please enter a player name (usage: @jumpto/@warpto/@goto <char name/ID>).
        var me = api.Player.Get(ctx, ctx.Subject);
        if (!me.Ok) return new(false, M(3)); // Character not found.

        // (pl_sd = map_nick2sd(name, true)) == nullptr && (pl_sd = map_charid2sd(atoi(name))) == nullptr
        var target = Nick2Sd(ctx, name, allowPartial: true);
        if (target is null && Scan.Atoi(name) is var id && id != 0 && api.Player.Get(ctx, id) is { Ok: true, Value: { } byId })
            target = byId;
        if (target is null) return new(false, M(3)); // Character not found.

        var anyWarp = api.Player.HasPermission(ctx, ctx.Subject, (int)PcPermission.WarpAnywhere) is { Ok: true, Value: true };
        if (api.World.GetMapFlag(ctx, target.Position.Map, MapFlags.NoWarpTo) is { Ok: true, Value: not 0 } && !anyWarp)
            return new(false, M(247)); // You are not authorized to warp to this map.
        if (api.World.GetMapFlag(ctx, me.Value!.Position.Map, MapFlags.NoWarp) is { Ok: true, Value: not 0 } && !anyWarp)
            return new(false, M(248)); // You are not authorized to warp from your current map.
        if (api.Player.GetDetail(ctx, ctx.Subject) is { Ok: true, Value.Dead: true })
            return new(false, M(664)); // You cannot use this command when dead.

        // pc_setpos(sd, pl_sd->mapindex, pl_sd->x, pl_sd->y, CLR_TELEPORT): its answer is not checked
        var r = await api.Movement.Warp(ctx, target.Position);
        if (r.Code is ResultCode.NoSubject or ResultCode.NotPermitted) return Failed(r);
        return new(true, F(4, target.Name)); // Jump to %s
    }

    /// <summary>
    /// map_nick2sd (map.cpp:2406-2450): with allowPartial and battle_config partial_name_scan (conf/battle/gm.conf: yes)
    /// a name that starts with the text, ignoring case; an exact (case sensitive) match wins, otherwise exactly one
    /// player may match. Without the partial scan only a case-insensitive exact match.
    /// </summary>
    private PlayerInfo? Nick2Sd(CallContext ctx, string nick, bool allowPartial)
    {
        var partialScan = api.World.BattleFlag(ctx, "partial_name_scan") is { Ok: true, Value: not 0 };
        if (api.Player.Online(ctx) is not { Ok: true, Value: { } online }) return null;
        PlayerInfo? found = null;
        var qty = 0;
        foreach (var cid in online)
        {
            if (api.Player.Get(ctx, cid) is not { Ok: true, Value: { } pl }) continue;
            if (allowPartial && partialScan)
            {
                if (pl.Name.StartsWith(nick, StringComparison.OrdinalIgnoreCase))
                {
                    found = pl;
                    if (pl.Name == nick) { qty = 1; break; } // Perfect Match
                    qty++;
                }
            }
            else if (string.Equals(pl.Name, nick, StringComparison.OrdinalIgnoreCase))
            {
                found = pl;
                qty = 1;
                break;
            }
        }
        return partialScan && qty != 1 ? null : found;
    }
}
