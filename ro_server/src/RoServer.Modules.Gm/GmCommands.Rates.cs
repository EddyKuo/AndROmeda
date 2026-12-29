// @exprate and @droprate: the server's experience and drop rates changed at once, as a multiple (1 is rathena's normal
// rate). rathena only shows them (@rates) and changes them one battle_config flag at a time (@setbattleflag), so these are
// ro_server's own commands (AtCommandNames.RoServerOnly). Nothing is saved: a restart goes back to conf/battle/*.conf.
// Written for ro_server.
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>The highest rate the commands take (ServerConfig.MaxRateCommand).</summary>
    public int MaxRate { get; init; } = 1000;

    private static readonly string[] ExpFlags = ["base_exp_rate", "job_exp_rate", "mvp_exp_rate", "quest_exp_rate"];

    private static readonly string[] DropFlags =
    [
        .. from kind in new[] { "common", "heal", "use", "equip", "card" }
           from mob in new[] { "", "_boss", "_mvp" }
           select $"item_rate_{kind}{mob}",
        "item_rate_mvp", "item_rate_treasure",
        // ro_server's own: rathena has no rate for db/map_drops.yml, nor for the drops that a worn item adds
        RoServer.Core.Data.BattleConfig.MapDropRate, RoServer.Core.Data.BattleConfig.BonusDropRate,
    ];

    /// <summary>@exprate / @droprate {&lt;1-MaxRate&gt;}; without a number it shows the rate.</summary>
    private Result RateCommand(CallContext ctx, string command, string typed, string message)
    {
        if (!NpcFileAllowed(ctx, command, typed)) return new(false, M(246)); // Your GM level doesn't authorize you to perform this action.
        var exp = command == "exprate";
        var (flags, what) = exp ? (ExpFlags, "Experience") : (DropFlags, "Drop");
        var text = message.Trim();
        if (text.Length == 0)
        {
            var now = api.World.BattleFlag(ctx, flags[0]);
            if (!now.Ok) return Failed(new(now.Code));
            return new(true, $"{what} rate: x{(now.Value / 100.0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}. Change it with @{command} <1-{MaxRate}>.");
        }
        if (!int.TryParse(text, System.Globalization.NumberStyles.None, null, out var times) || times < 1 || times > MaxRate)
            return new(false, $"Usage: @{command} <1-{MaxRate}> (1 is the normal rate)");
        for (var i = 0; i < flags.Length; i++)
        {
            // the monsters' exp is worked out again once, after the last flag; drop rates are read when a monster dies
            var r = api.Unit.SetBattleFlag(ctx, flags[i], (times * 100).ToString(), reload: exp && i == flags.Length - 1);
            if (!r.Ok) return Failed(r);
        }
        return new(true, $"{what} rate: x{times} until the server restarts.");
    }
}
