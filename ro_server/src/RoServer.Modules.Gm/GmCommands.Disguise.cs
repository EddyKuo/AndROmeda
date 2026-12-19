// @disguise, @undisguise, @disguiseall, @disguiseguild, @undisguiseall and @undisguiseguild. Ported from rathena
// src/map/atcommand.cpp:5729-5925 (commit 1c33058), GPL-3.0. What a disguise looks like is Core/Units/Disguise.cs, reached
// through the Game API.
// The -all and -guild forms go through the online characters in Player.Online's order; rAthena walks mapit_getallusers or
// the guild's member slots (推論: only the order between players differs, each player's packets stay the same).
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    private Result DisguiseCommand(CallContext ctx, string message)
    {
        if (message.Length == 0) return new(false, M(1143)); // Please enter a Monster/NPC name/ID (usage: @disguise <name/ID>).
        var id = api.Unit.FindDisguise(ctx, message);
        if (id.Code == ResultCode.NotFound) return new(false, M(123)); // Invalid Monster/NPC name/ID specified.
        if (!id.Ok) return Failed(new(id.Code));
        var r = api.Unit.Disguise(ctx, id.Value);
        if (!r.Ok) return Failed(new(r.Code));
        return r.Value switch
        {
            DisguiseResult.Mounted => new(false, M(1144)), // Character cannot be disguised while mounted.
            DisguiseResult.Transformed => new(false, M(730)), // Character cannot be disguised while in monster transform.
            _ => new(true, M(122)), // Disguise applied.
        };
    }

    private Result UndisguiseCommand(CallContext ctx)
    {
        var r = api.Unit.Undisguise(ctx);
        if (!r.Ok) return Failed(new(r.Code));
        return r.Value ? new(true, M(124)) : new(false, M(125)); // Undisguise applied. / You're not disguised.
    }

    private Result DisguiseAll(CallContext ctx, string message)
    {
        if (message.Length == 0) return new(false, M(1145)); // Please enter a Monster/NPC name/ID (usage: @disguiseall <name/ID>).
        // check name first (to avoid possible name beginning by a number)
        var id = api.Monster.SearchName(ctx, message) is { Ok: true, Value: > 0 } byName ? byName.Value : Scan.Atoi(message);
        if (id <= 0 || api.Unit.FindDisguise(ctx, id.ToString(System.Globalization.CultureInfo.InvariantCulture)) is not { Ok: true })
            return new(false, M(123)); // Monster/NPC name/id not found.
        foreach (var cid in OnlineChars(ctx)) api.Unit.SetDisguise(ctx with { Subject = cid }, id);
        return new(true, M(122)); // Disguise applied.
    }

    private Result UndisguiseAll(CallContext ctx)
    {
        foreach (var cid in OnlineChars(ctx)) api.Unit.SetDisguise(ctx with { Subject = cid }, 0); // if (pl_sd->disguise)
        return new(true, M(124)); // Undisguise applied.
    }

    private Result DisguiseGuild(CallContext ctx, string message)
    {
        // sscanf(message, "%23[^,], %23[^\r\n]", monster, guild) < 2
        if (Scan.Sscanf(message, "%23[^,], %23[^\r\n]", out var args) < 2)
            return new(false, M(1146)); // Please enter a mob name/ID and guild name/ID (usage: @disguiseguild <mob name/ID>, <guild name/ID>).
        var id = api.Unit.FindDisguise(ctx, args[0]);
        if (!id.Ok) return new(false, M(123)); // Monster/NPC name/id hasn't been found.
        if (FindGuild(ctx, args[1]) is not { } guildId) return new(false, M(94)); // Incorrect name/ID, or no one from the guild is online.
        foreach (var cid in GuildMembersOnline(ctx, guildId)) api.Unit.SetDisguise(ctx with { Subject = cid }, id.Value, skipMounted: true);
        return new(true, M(122)); // Disguise applied.
    }

    private Result UndisguiseGuild(CallContext ctx, string message)
    {
        if (Scan.Sscanf(message, "%23[^\n]", out var args) < 1)
            return new(false, M(1147)); // Please enter guild name/ID (usage: @undisguiseguild <guild name/ID>).
        if (FindGuild(ctx, args[0]) is not { } guildId) return new(false, M(94)); // Incorrect name/ID, or no one from the guild is online.
        foreach (var cid in GuildMembersOnline(ctx, guildId)) api.Unit.SetDisguise(ctx with { Subject = cid }, 0);
        return new(true, M(124)); // Undisguise applied.
    }

    private IReadOnlyList<int> OnlineChars(CallContext ctx) => api.Player.Online(ctx) is { Ok: true, Value: { } online } ? online : [];

    /// <summary>guild_searchnameid: the exact name, then the id (as @guildrecall does).</summary>
    private int? FindGuild(CallContext ctx, string name)
    {
        var gid = api.Guild.Find(ctx, name) is { Ok: true } byName ? byName.Value : Scan.Atoi(name);
        return gid != 0 && api.Guild.Get(ctx, gid) is { Ok: true } ? gid : null;
    }

    private IEnumerable<int> GuildMembersOnline(CallContext ctx, int guildId) =>
        OnlineChars(ctx).Where(cid => api.Guild.IdOf(ctx, cid) is { Ok: true } of && of.Value == guildId);
}
