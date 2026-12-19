// @jail, @unjail / @discharge, @jailfor and @jailtime (jail55). Arguments and messages as rathena src/map/atcommand.cpp
// (commit 1c33058), GPL-3.0: ACMD_FUNC(jail) 5554-5586, ACMD_FUNC(unjail) 5592-5624, ACMD_FUNC(jailfor) 5626-5690,
// ACMD_FUNC(jailtime) 5693-5722; src/common/timer.cpp:437-463 split_time, 467-515 solve_time and 429-433
// timestamp2string; conf/msg_conf/map_msg.conf 3, 81, 117-121, 400, 402, 702 and 1134-1142. The work is Game API
// Admin.Jail / JailTime (Core/Api/AdminApiService.Jail.cs, pc_jail in Core/Status/Jail.cs). A line rAthena sends to the
// jailed player's fd goes to that player (Unit.DisplayMessage), or into the reply when that player is the one typing.
// rAthena has no @charjailtime: "#jailtime <char name>" (the charcommand) shows another character's jail time.
using System.Globalization;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>
    /// The calendar clock (rathena time(nullptr) and localtime) for @jailfor's time and the release dates; GmModule passes
    /// GameWorld.WallClock.
    /// </summary>
    public TimeProvider WallClock { get; init; } = TimeProvider.System;

    /// <summary>
    /// The lines of a command for the GM and for the player it works on, in the order rAthena sends them: a line for the
    /// player goes to it at once, or joins the reply when the player is the one typing (pl_sd->fd == fd).
    /// </summary>
    private sealed class TwoSided(bool self, Action<string> send)
    {
        public string Reply { get; private set; } = "";
        public void ToTarget(string line)
        {
            if (self) Reply = Join(Reply, line);
            else send(line);
        }
        public void ToGm(string line) => Reply = Join(Reply, line);
    }

    private TwoSided Lines(CallContext ctx, PlayerInfo target) =>
        new(target.AccountId == ctx.Caller.AccountId, line => api.Unit.DisplayMessage(ctx, target.Name, line));

    /// <summary>pc_get_group_level(sd) &lt; pc_get_group_level(pl_sd): msg 81 for the GM (the Game API checks it too).</summary>
    private bool BelowGroupOf(CallContext ctx, PlayerInfo target) =>
        api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } gm } && gm.GroupLevel < target.GroupLevel;

    /// <summary>ACMD_FUNC(jail): sscanf("%23[^\n]"); pc_jail with no end.</summary>
    private Result JailCommand(CallContext ctx, string message)
    {
        if (Scan.Sscanf(message, "%23[^\n]", out var v) < 1)
            return new(false, M(1134)); // Please enter a player name (usage: @jail <char_name>).
        if (api.Player.GetByName(ctx, v[0]) is not { Ok: true, Value: { } target }) return new(false, M(3)); // Character not found.
        if (BelowGroupOf(ctx, target)) return new(false, M(81)); // Your GM level don't authorise you to do this action on this player.
        if (api.Admin.JailTime(ctx, target.CharId).Ok) return new(false, M(118)); // Player warped in jails. (already there)
        var r = api.Admin.Jail(ctx, target.CharId, int.MaxValue);
        if (!r.Ok) return JailFailed(ctx, r);
        var lines = Lines(ctx, target);
        lines.ToTarget(M(117)); // GM has send you in jails.
        lines.ToGm(M(118)); // Player warped in jails.
        return new(true, lines.Reply);
    }

    /// <summary>ACMD_FUNC(unjail): sscanf("%23[^\n]"); pc_jail(pl_sd, 0).</summary>
    private Result Unjail(CallContext ctx, string message)
    {
        if (Scan.Sscanf(message, "%23[^\n]", out var v) < 1)
            return new(false, M(1135)); // Please enter a player name (usage: @unjail/@discharge <char_name>).
        if (api.Player.GetByName(ctx, v[0]) is not { Ok: true, Value: { } target }) return new(false, M(3));
        if (BelowGroupOf(ctx, target)) return new(false, M(81));
        if (!api.Admin.JailTime(ctx, target.CharId).Ok) return new(false, M(119)); // This player is not in jails.
        var r = api.Admin.Jail(ctx, target.CharId, 0); // Reset jail time to 1 sec.
        if (!r.Ok) return JailFailed(ctx, r);
        var lines = Lines(ctx, target);
        lines.ToTarget(M(120)); // A GM has discharged you from jail.
        lines.ToGm(M(121)); // Player unjailed.
        return new(true, lines.Reply);
    }

    /// <summary>
    /// ACMD_FUNC(jailfor): sscanf("%255s %23[^\n]"), the time through solve_time in whole minutes; a running jail with an
    /// end gets the time added (0 or less discharges), else a negative time is invalid.
    /// </summary>
    private Result JailFor(CallContext ctx, string message)
    {
        if (Scan.Sscanf(message, "%255s %23[^\n]", out var v) < 2)
            return new(false, M(400)); // Usage: @jailfor <time> <character name>
        var now = DateTimeOffset.FromUnixTimeSeconds(WallClock.GetUtcNow().ToUnixTimeSeconds()); // time(nullptr)
        var jailtime = unchecked((int)Core.Quests.QuestDb.SolveTime(v[0], Local(now).DateTime)) / 60; // Change to minutes
        if (jailtime == 0)
            return new(false, Join(M(1136), M(702))); // Invalid time for jail command. / Time parameter format is ...
        if (api.Player.GetByName(ctx, v[1]) is not { Ok: true, Value: { } target }) return new(false, M(3));
        if (BelowGroupOf(ctx, target)) return new(false, M(81));
        var lines = Lines(ctx, target);
        // Added by Coltaro: update the player's jail time
        if (api.Admin.JailTime(ctx, target.CharId) is { Ok: true, Value: var left } && left != int.MaxValue)
        {
            jailtime = unchecked(jailtime + left);
            if (jailtime <= 0)
            {
                jailtime = 0;
                lines.ToTarget(M(120)); // GM has discharge you.
                lines.ToGm(M(121)); // Player unjailed
            }
            else
            {
                var (year, month, day, hour, minute) = SplitTime(unchecked(jailtime * 60));
                lines.ToTarget(F(402, M(1137), year, month, day, hour, minute)); // You are now in jail for ...
                lines.ToGm(F(402, M(1138), year, month, day, hour, minute)); // This player is now in jail for ...
                var release = "Release date is: " + ReleaseDate(now, jailtime);
                lines.ToTarget(release);
                lines.ToGm(release);
            }
        }
        else if (jailtime < 0) return new(false, M(1136)); // Invalid time for jail command.
        var r = api.Admin.Jail(ctx, target.CharId, jailtime);
        if (!r.Ok) return JailFailed(ctx, r);
        return new(true, lines.Reply);
    }

    /// <summary>ACMD_FUNC(jailtime): the subject's (for "#jailtime &lt;char name&gt;" that character's) jail time.</summary>
    private Result JailTimeCommand(CallContext ctx)
    {
        var r = api.Admin.JailTime(ctx, ctx.Subject);
        if (r.Code == ResultCode.NotFound) return new(false, M(3));
        if (!r.Ok) return new(false, M(1139)); // You are not in jail.
        if (r.Value == int.MaxValue) return new(true, M(1140)); // You have been jailed indefinitely.
        // Was not jailed with @jailfor (maybe @jail? or warped there? or got recalled?)
        if (r.Value <= 0) return new(false, M(1141)); // You have been jailed for an unknown amount of time.
        var now = DateTimeOffset.FromUnixTimeSeconds(WallClock.GetUtcNow().ToUnixTimeSeconds());
        var (year, month, day, hour, minute) = SplitTime(unchecked(r.Value * 60));
        return new(true, Join(F(402, M(1142), year, month, day, hour, minute), // You will remain in jail for ...
            "Release date is: " + ReleaseDate(now, r.Value)));
    }

    /// <summary>A refused pc_jail: offline by now (msg 3), or a GM below the player's group level (msg 81, as @mute).</summary>
    private Result JailFailed(CallContext ctx, ApiResult r) => r.Code switch
    {
        ResultCode.NotFound => new(false, M(3)),
        ResultCode.NotPermitted when ctx.Caller.Kind == CallerKind.Gm => new(false, M(81)),
        _ => Failed(r),
    };

    /// <summary>localtime of a time(nullptr) value in the wall clock's zone.</summary>
    private DateTimeOffset Local(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, WallClock.LocalTimeZone);

    /// <summary>timestamp2string(timestr, 20, now + minutes*60, "%Y-%m-%d %H:%M"); minutes*60 is an int32 product.</summary>
    private string ReleaseDate(DateTimeOffset now, int minutes) =>
        Local(now.AddSeconds(unchecked(minutes * 60))).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    /// <summary>split_time (timer.cpp:437-463): years of 31556926 s and months of 2629743 s; the seconds are not shown.</summary>
    internal static (int Year, int Month, int Day, int Hour, int Minute) SplitTime(int timein)
    {
        const int factorMin = 60, factorHour = factorMin * 60, factorDay = factorHour * 24;
        const int factorMonth = 2629743; // Approx (30.44 days)
        const int factorYear = 31556926; // Approx (365.24 days)
        var year = timein / factorYear;
        timein -= year * factorYear;
        var month = timein / factorMonth;
        timein -= month * factorMonth;
        var day = timein / factorDay;
        timein -= day * factorDay;
        var hour = timein / factorHour;
        timein -= hour * factorHour;
        var minute = timein / factorMin;
        return (Math.Max(0, year), Math.Max(0, month), Math.Max(0, day), Math.Max(0, hour), Math.Max(0, minute));
    }
}
