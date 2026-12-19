// @go, @load (@return), @recall, @recallall, @guildrecall and @partyrecall: the GM goes to a town or the save point, or
// brings players to the GM. Ported from rathena src/map/atcommand.cpp:977-1000 ACMD_FUNC(load), 2104-2306 ACMD_FUNC(go),
// 3377-3420 ACMD_FUNC(recall), 4181-4221 ACMD_FUNC(recallall), 4226-4281 ACMD_FUNC(guildrecall), 4286-4340
// ACMD_FUNC(partyrecall), src/map/guild.cpp:526-550 guild_searchname / guild_searchnameid, src/map/party.cpp:130-142
// party_searchname and src/common/mapindex.hpp:13-54 (the MAP_* town names) (commit 1c33058), GPL-3.0. Local batch 26.
// pc_setpos is Movement.WarpPlayer (Game API 0.39); its SETPOS_AUTOTRADE answer is what the recall commands count.
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>clr_type (map.hpp): CLR_OUTSIGHT, CLR_RESPAWN, CLR_TELEPORT.</summary>
    private const int ClrOutsight = 0, ClrRespawn = 2, ClrTeleport = 3;
    /// <summary>e_setpos SETPOS_OK, SETPOS_AUTOTRADE (pc.hpp:1426-1431).</summary>
    private const int SetposOk = 0, SetposAutotrade = 3;

    /// <summary>ACMD_FUNC(go)'s data[] for RENEWAL: town number to map and cell.</summary>
    private static readonly (string Map, int X, int Y)[] GoTowns =
    [
        ("prontera", 156, 191), ("morocc", 156, 93), ("geffen", 119, 59), ("payon", 162, 233), ("alberta", 192, 147),
        ("izlude", 128, 146), ("aldebaran", 140, 131), ("xmas", 147, 134), ("comodo", 209, 143), ("yuno", 157, 51),
        ("amatsu", 198, 84), ("gonryun", 160, 120), ("umbala", 89, 157), ("niflheim", 21, 153), ("louyang", 217, 40),
        ("iz_int", 18, 26), ("sec_pri", 23, 61), ("jawaii", 249, 127), ("ayothaya", 151, 117), ("einbroch", 64, 200),
        ("lighthalzen", 158, 92), ("einbech", 70, 95), ("hugel", 96, 145), ("rachel", 130, 110), ("veins", 216, 123),
        ("moscovia", 223, 184), ("mid_camp", 180, 240), ("manuk", 282, 138), ("splendide", 201, 147), ("brasilis", 182, 239),
        ("dicastes01", 198, 187), ("mora", 44, 151), ("dewata", 200, 180), ("malangdo", 140, 114), ("malaya", 242, 211),
        ("eclage", 110, 39), ("lasagna", 193, 182),
    ];

    /// <summary>strncmp(a, b, n) == 0 for C strings (the end of a string reads as '\0').</summary>
    private static bool StrNEq(string a, string b, int n)
    {
        for (var i = 0; i < n; i++)
        {
            var ca = i < a.Length ? a[i] : '\0';
            var cb = i < b.Length ? b[i] : '\0';
            if (ca != cb) return false;
            if (ca == '\0') return true;
        }
        return true;
    }

    /// <summary>ACMD_FUNC(go)'s name table: the town number a (lower-case) name stands for, or -1.</summary>
    private static int GoTownByName(string n) =>
        StrNEq(n, "prontera", 3) ? 0
        : StrNEq(n, "morocc", 4) || StrNEq(n, "morroc", 4) ? 1
        : StrNEq(n, "geffen", 3) ? 2
        : StrNEq(n, "payon", 3) ? 3
        : StrNEq(n, "alberta", 3) ? 4
        : StrNEq(n, "izlude", 3) ? 5
        : StrNEq(n, "aldebaran", 3) ? 6
        : StrNEq(n, "lutie", 3) || n == "christmas" || StrNEq(n, "xmas", 3) || StrNEq(n, "x-mas", 3) ? 7
        : StrNEq(n, "comodo", 3) ? 8
        : StrNEq(n, "juno", 3) || StrNEq(n, "yuno", 3) ? 9
        : StrNEq(n, "amatsu", 3) ? 10
        : StrNEq(n, "kunlun", 3) || StrNEq(n, "gonryun", 3) ? 11
        : StrNEq(n, "umbala", 3) ? 12
        : StrNEq(n, "niflheim", 3) ? 13
        : StrNEq(n, "louyang", 3) ? 14
        : StrNEq(n, "new_1-1", 3) || StrNEq(n, "startpoint", 3) || StrNEq(n, "beginning", 3) ? 15
        : StrNEq(n, "sec_pri", 3) || StrNEq(n, "prison", 3) || StrNEq(n, "jail", 3) ? 16
        : StrNEq(n, "jawaii", 3) ? 17
        : StrNEq(n, "ayothaya", 3) ? 18
        : StrNEq(n, "einbroch", 5) ? 19
        : StrNEq(n, "lighthalzen", 3) ? 20
        : StrNEq(n, "einbech", 5) ? 21
        : StrNEq(n, "hugel", 3) ? 22
        : StrNEq(n, "rachel", 3) ? 23
        : StrNEq(n, "veins", 3) ? 24
        : StrNEq(n, "moscovia", 3) ? 25
        : StrNEq(n, "mid_camp", 3) ? 26
        : StrNEq(n, "manuk", 3) ? 27
        : StrNEq(n, "splendide", 3) ? 28
        : StrNEq(n, "brasilis", 3) ? 29
        : StrNEq(n, "dicastes01", 3) ? 30
        : n == "mora" ? 31
        : StrNEq(n, "dewata", 3) ? 32
        : StrNEq(n, "malangdo", 5) ? 33
        : StrNEq(n, "malaya", 5) ? 34
        : StrNEq(n, "eclage", 3) ? 35
        : StrNEq(n, "lasagna", 2) ? 36
        : -1;

    private bool AnyWarp(CallContext ctx) => api.Player.HasPermission(ctx, ctx.Subject, (int)PcPermission.WarpAnywhere) is { Ok: true, Value: true };

    private bool FlagOn(CallContext ctx, string map, int flag) => api.World.GetMapFlag(ctx, map, flag) is { Ok: true, Value: not 0 };

    /// <summary>
    /// ACMD_FUNC(go): @go &lt;city number or name&gt;. MF_NOGO on the caller's map answers msg 995 and the command still
    /// counts as done (return 0). A number is atoi(message); a name is matched on its first letters (the strncmp table),
    /// and a name the table does not know keeps the number atoi gave (0, Prontera). Then MF_NOWARPTO on the town (247)
    /// and MF_NOWARP here (248) unless any_warp, and pc_setpos with CLR_TELEPORT (msg 0, or msg 1 when it fails).
    /// </summary>
    private async Task<Result> GoAsync(CallContext ctx, string message)
    {
        if (api.Player.Get(ctx, ctx.Subject) is not { Ok: true, Value: { } me }) return new(false, M(3)); // nullpo
        var anyWarp = AnyWarp(ctx);
        if (FlagOn(ctx, me.Position.Map, MapFlags.NoGo) && !anyWarp)
            return new(true, M(995)); // You cannot use @go on this map.
        var town = Scan.Atoi(message); // get the number
        if (message.Length == 0 || Scan.Sscanf(message, "%11s", out var v) < 1 || town < 0 || town >= GoTowns.Length)
        {
            // no value matched so send the list of locations: msg 38, then atcommand_help_string(command)
            var help = _msg.AtcommandHelp("go");
            return new(false, help is null ? M(38) : Join(M(38), help.TrimEnd('\n'))); // Invalid location number, or name.
        }
        // get possible name of the city: map_name[MAP_NAME_LENGTH-1] = '\0', TOLOWER
        var name = v[0].ToLowerInvariant();
        if (GoTownByName(name) is var byName and >= 0) town = byName;
        var (map, x, y) = GoTowns[town];
        if (api.World.GetMap(ctx, map).Ok && FlagOn(ctx, map, MapFlags.NoWarpTo) && !anyWarp)
            return new(false, M(247)); // You are not authorized to warp to this map.
        if (FlagOn(ctx, me.Position.Map, MapFlags.NoWarp) && !anyWarp)
            return new(false, M(248)); // You are not authorized to warp from your current map.
        var r = await api.Movement.WarpPlayer(ctx, me.CharId, new MapPosition(map, x, y), ClrTeleport);
        if (r.Code is ResultCode.NotPermitted or ResultCode.NoSubject) return Failed(new(r.Code));
        return r is { Ok: true, Value: SetposOk } ? new(true, M(0)) : new(false, M(1)); // Warped. / Map not found.
    }

    /// <summary>
    /// ACMD_FUNC(load): @load (@return) goes to the save point with CLR_OUTSIGHT: MF_NOWARPTO on the save map (msg 249)
    /// and MF_NOWARP here (msg 248) unless any_warp; msg 7 whatever pc_setpos answers.
    /// </summary>
    private async Task<Result> LoadAsync(CallContext ctx)
    {
        if (api.Player.Get(ctx, ctx.Subject) is not { Ok: true, Value: { } me }) return new(false, M(3)); // nullpo
        var anyWarp = AnyWarp(ctx);
        var save = me.SavePoint;
        if (api.World.GetMap(ctx, save.Map).Ok && FlagOn(ctx, save.Map, MapFlags.NoWarpTo) && !anyWarp)
            return new(false, M(249)); // You are not authorized to warp to your save map.
        if (FlagOn(ctx, me.Position.Map, MapFlags.NoWarp) && !anyWarp)
            return new(false, M(248)); // You are not authorized to warp from your current map.
        var r = await api.Movement.WarpPlayer(ctx, me.CharId, save, ClrOutsight);
        if (r.Code is ResultCode.NotPermitted or ResultCode.NoSubject) return Failed(new(r.Code));
        return new(true, M(7)); // Warping to save point..
    }

    /// <summary>
    /// ACMD_FUNC(recall): @recall &lt;char name/ID&gt;. map_nick2sd(name, true), then the char id; a target of a higher group
    /// level (msg 81); MF_NOWARPTO here (1019) and MF_NOWARP on the target's map (1020) unless any_warp; a target on the
    /// caller's cell already only fails; pc_setpos(CLR_RESPAWN) to the caller's cell, msg 1025 for an autotrader.
    /// </summary>
    private async Task<Result> RecallAsync(CallContext ctx, string message)
    {
        // sscanf(message, "%23[^\n]", atcmd_player_name) < 1
        var name = message.Split('\n')[0];
        if (name.Length > 23) name = name[..23];
        if (name.Length == 0) return new(false, M(1018)); // Please enter a player name (usage: @recall <char name/ID>).
        if (api.Player.Get(ctx, ctx.Subject) is not { Ok: true, Value: { } me }) return new(false, M(3)); // nullpo
        var target = Nick2Sd(ctx, name, allowPartial: true);
        if (target is null && Scan.Atoi(name) is var id && id != 0 && api.Player.Get(ctx, id) is { Ok: true, Value: { } byId })
            target = byId;
        if (target is null) return new(false, M(3)); // Character not found.
        if (me.GroupLevel < target.GroupLevel)
            return new(false, M(81)); // Your GM level doesn't authorize you to perform this action on the specified player.
        var anyWarp = AnyWarp(ctx);
        if (FlagOn(ctx, me.Position.Map, MapFlags.NoWarpTo) && !anyWarp)
            return new(false, M(1019)); // You are not authorized to warp someone to this map.
        if (FlagOn(ctx, target.Position.Map, MapFlags.NoWarp) && !anyWarp)
            return new(false, M(1020)); // You are not authorized to warp this player from their map.
        if (target.Position == me.Position) return new(false, "");
        var r = await api.Movement.WarpPlayer(ctx, target.CharId, me.Position, ClrRespawn);
        if (r.Code is ResultCode.NotPermitted or ResultCode.NoSubject) return Failed(new(r.Code));
        if (r is { Ok: true, Value: SetposAutotrade })
            return new(false, M(1025)); // The player is currently autotrading and cannot be recalled.
        return new(true, F(46, target.Name)); // %s recalled!
    }

    /// <summary>
    /// ACMD_FUNC(recallall): every online character of another account and a group level not above the caller's, except
    /// those on the caller's cell; MF_NOWARP on their map (unless any_warp) and autotraders are counted as not recalled
    /// (msg 1033 after msg 92). MF_NOWARPTO here first: msg 1032.
    /// </summary>
    private async Task<Result> RecallAllAsync(CallContext ctx)
    {
        if (api.Player.Get(ctx, ctx.Subject) is not { Ok: true, Value: { } me }) return new(false, M(3)); // nullpo
        var anyWarp = AnyWarp(ctx);
        if (FlagOn(ctx, me.Position.Map, MapFlags.NoWarpTo) && !anyWarp)
            return new(false, M(1032)); // You are not authorized to warp someone to your current map.
        var count = await RecallEachAsync(ctx, me, anyWarp, pl => me.GroupLevel >= pl.GroupLevel);
        var line = M(92); // All characters recalled!
        return new(true, count != 0 ? Join(line, F(1033, count)) : line); // Because you are not authorized to warp from some maps, %d player(s) have not been recalled.
    }

    /// <summary>
    /// ACMD_FUNC(guildrecall) / ACMD_FUNC(partyrecall): &lt;name/ID&gt; of a guild (guild_searchnameid: the exact name, then
    /// the id) or a party (party_searchname without case, then party_search(atoi)); the online members of another account
    /// and a group level not above the caller's come to the caller (msg 93 / 95, then 1033 for those not recalled).
    /// </summary>
    private async Task<Result> GroupRecallAsync(CallContext ctx, string message, bool guild)
    {
        var name = message.Split('\n')[0];
        if (name.Length > 23) name = name[..23];
        if (name.Length == 0)
            return new(false, guild ? M(1034) : M(1035)); // Please enter a guild / party name/ID (usage: @guildrecall / @partyrecall <..._name/ID>).
        if (api.Player.Get(ctx, ctx.Subject) is not { Ok: true, Value: { } me }) return new(false, M(3)); // nullpo
        var anyWarp = AnyWarp(ctx);
        if (FlagOn(ctx, me.Position.Map, MapFlags.NoWarpTo) && !anyWarp)
            return new(false, M(1032)); // You are not authorized to warp someone to your current map.
        int groupId;
        string groupName;
        if (guild)
        {
            var gid = api.Guild.Find(ctx, name) is { Ok: true } byName ? byName.Value : Scan.Atoi(name);
            if (gid == 0 || api.Guild.Get(ctx, gid) is not { Ok: true, Value: { } g })
                return new(false, M(94)); // Incorrect name/ID, or no one from the specified guild is online.
            (groupId, groupName) = (g.GuildId, g.Name);
        }
        else
        {
            // name first to avoid error when name begin with a number; then party_search(atoi(message))
            var pid = api.Social.Find(ctx, name) is { Ok: true } byName ? byName.Value : Scan.Atoi(message);
            if (pid == 0 || api.Social.Get(ctx, pid) is not { Ok: true, Value: { } p })
                return new(false, M(96)); // Incorrect name/ID, or no one from the specified party is online.
            (groupId, groupName) = (pid, p.Name);
        }
        var count = await RecallEachAsync(ctx, me, anyWarp, pl =>
            (guild ? api.Guild.IdOf(ctx, pl.CharId) : api.Social.Of(ctx, pl.CharId)) is { Ok: true } of && of.Value == groupId
            && pl.GroupLevel <= me.GroupLevel); // Skip GMs greater than you
        var line = guild ? F(93, groupName) : F(95, groupName); // All online characters of the %s guild / party have been recalled to your position.
        return new(true, count != 0 ? Join(line, F(1033, count)) : line);
    }

    /// <summary>
    /// The loop the recall commands share: every online character of another account that passes the filter and is not
    /// on the caller's cell is moved there with CLR_RESPAWN; the ones on an MF_NOWARP map (unless any_warp) and
    /// autotraders count as not recalled.
    /// </summary>
    private async Task<int> RecallEachAsync(CallContext ctx, PlayerInfo me, bool anyWarp, Func<PlayerInfo, bool> filter)
    {
        if (api.Player.Online(ctx) is not { Ok: true, Value: { } online }) return 0;
        var count = 0;
        foreach (var cid in online)
        {
            if (api.Player.Get(ctx, cid) is not { Ok: true, Value: { } pl }) continue;
            if (pl.AccountId == me.AccountId || !filter(pl)) continue;
            if (pl.Position == me.Position) continue; // Don't waste time warping the character to the same place.
            if (FlagOn(ctx, pl.Position.Map, MapFlags.NoWarp) && !anyWarp)
                count++;
            else if (await api.Movement.WarpPlayer(ctx, pl.CharId, me.Position, ClrRespawn) is { Ok: true, Value: SetposAutotrade })
                count++;
        }
        return count;
    }
}
