// @trait_all (@alltrait, @alltraits, @traitall, @traitsall) and @clonestat (@stclone): all traits at once, and a copy of
// another character's stats. Ported from rathena src/map/atcommand.cpp:3090-3157 ACMD_FUNC(trait_all) and 10929-11026
// ACMD_FUNC(clonestat) (commit 1c33058), GPL-3.0. Local batch 26. The stat changes are Core/Status/PlayerCommands.cs
// (AdjustAllTraits, CloneStats) behind Player.AdjustAllTraits / Player.CloneStats (Game API 0.39).
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>
    /// ACMD_FUNC(trait_all): @trait_all [value]; no value (or 0) raises POW..CRT to the maximum. Not a 4th class: msg 797;
    /// nothing changed: msg 177 for a negative value, else 178; done: msg 84.
    /// </summary>
    private Result TraitAll(CallContext ctx, string message)
    {
        var value = Scan.Sscanf(message, "%11d", out var v) < 1 ? 0 : Scan.Int(v, 0);
        var r = api.Player.AdjustAllTraits(ctx, value);
        return r.Code switch
        {
            ResultCode.Ok => new(true, M(84)), // All stats changed!
            ResultCode.NotFound => new(false, M(797)), // This command is unavailable to non-4th class.
            ResultCode.Unavailable => new(false, value < 0 ? M(177) : M(178)), // You cannot decrease / increase that stat anymore.
            _ => Failed(new(r.Code)),
        };
    }

    /// <summary>
    /// ACMD_FUNC(clonestat): @clonestat &lt;char name/ID&gt; (map_nick2sd(name, true), then the char id). Oneself: msg 734;
    /// a higher group level: msg 736; else the stats are copied, msg 737 for each one over the caller's maximum, then
    /// msg 738.
    /// </summary>
    private Result CloneStat(CallContext ctx, string message, string typed)
    {
        var name = message.Split('\n')[0];
        if (name.Length > 23) name = name[..23];
        if (name.Length == 0) return new(false, F(735, typed)); // Usage: %s <char name/ID>
        var target = Nick2Sd(ctx, name, allowPartial: true);
        if (target is null && Scan.Atoi(name) is var id && id != 0 && api.Player.Get(ctx, id) is { Ok: true, Value: { } byId })
            target = byId;
        if (target is null) return new(false, M(3)); // Character not found.
        if (api.Player.Get(ctx, ctx.Subject) is not { Ok: true, Value: { } me }) return new(false, M(3)); // nullpo
        if (me.CharId == target.CharId) return new(false, F(734, "status")); // Cannot clone your own %s.
        if (me.GroupLevel < target.GroupLevel) return new(false, F(736, "status")); // Cannot clone %s from this player.
        var r = api.Player.CloneStats(ctx, target.CharId);
        if (r.Code == ResultCode.NotFound) return new(false, M(3));
        if (!r.Ok) return Failed(new(r.Code));
        var lines = r.Value!.Select(l => F(737, l.Stat, l.Value, l.Limit)).ToList(); // '%s' (%d) cannot be cloned, limit (%d).
        lines.Add(F(738, "status")); // Clone '%s' is done.
        return new(true, string.Join('\n', lines));
    }
}
