// Game API Admin.MacroChecker (@macrochecker) and Admin.StartMacroDetector (script macro_detector). Ported from rathena
// (commit 1c33058), GPL-3.0: src/map/atcommand.cpp:11414-11483 (atcommand_macrochecker_sub, ACMD_FUNC(macrochecker)),
// src/map/clif.cpp:25608-25617 (clif_macro_checker), src/map/script.cpp:27543-27560 (BUILDIN_FUNC(macro_detector)).
// The check itself is Units/MacroDetector.cs; it runs on each player's map queue.
using System.Collections.Concurrent;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Api;

internal sealed partial class AdminApiService
{
    /// <summary>
    /// mapdata->last_macrocheck by map name. Inference: rAthena starts it at 0 and compares with gettick(), the machine's
    /// uptime, which is past macrochecker_delay on any server up for a while; a map never checked has no entry here.
    /// </summary>
    private readonly ConcurrentDictionary<string, long> _lastMacroCheck = new(StringComparer.OrdinalIgnoreCase);

    public ApiResult<MacroCheckerResult> MacroChecker(CallContext ctx, string mapName)
    {
        if (Denied(ctx, "Admin.MacroChecker")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } sd) return ResultCode.NoSubject;
        ApiResult<MacroCheckerResult> Answer(int result, int count = 0)
        {
            sd.Send(new ZcGmChecker { Result = (short)result }); // clif_macro_checker
            return ApiResult<MacroCheckerResult>.Success(new MacroCheckerResult(result, count));
        }
        MapInstance? map;
        if (string.IsNullOrEmpty(mapName)) map = sd.Map ?? sd.PendingMap;
        else map = _world.HasMap(mapName) ? _world.Map(mapName) : null; // map_mapname2mapid
        if (map is null) return Answer(MacroDetector.CheckerUnknownMap);
        if (_world.MapFlags.On(map.Name, MapFlags.NoMacroChecker)) return Answer(MacroDetector.CheckerMapFlag);
        var now = _world.Clock.NowMs;
        var delay = _world.Data.Battle.Get("macrochecker_delay", 600000);
        if (_lastMacroCheck.TryGetValue(map.Name, out var last) && now - last < delay) return Answer(MacroDetector.CheckerCooldown);
        // map_foreachinmap(atcommand_macrochecker_sub, mapid, BL_PC, ...): the players on the map's block list
        var groupLevel = _world.Data.Groups.Level(sd.GroupId);
        var count = 0;
        foreach (var tsd in _world.Online)
        {
            if (tsd.Map != map || !MacroDetector.Eligible(_world.Data, tsd, sd.AccountId, groupLevel)) continue;
            count++;
            var reporterAid = sd.AccountId;
            if (map.Actor.IsCurrent) MacroDetector.Process(map, tsd, reporterAid); // Start the macro checking on the player
            else map.Actor.Post(() => { if (tsd.Map == map) MacroDetector.Process(map, tsd, reporterAid); });
        }
        var answer = Answer(MacroDetector.CheckerSuccess, count);
        if (count > 0) _lastMacroCheck[map.Name] = now;
        return answer;
    }

    public ApiResult StartMacroDetector(CallContext ctx) => WithSubject(ctx, "Admin.StartMacroDetector", p =>
    {
        if (p.Map is { } map) MacroDetector.Process(map, p); // Reporter Account ID as -1 for server.
        return ApiResult.Success;
    });
}
