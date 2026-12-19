// The Player service of the Game API (IPlayerApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.M2.cs:
// M2 write operations of the Player group, and the Monster and World groups
// (PRD §5.4, §7 M2-4, M2-6, M2-7). The game rules live in Status/PlayerCommands.cs
// and Battle/Combat.cs; this file checks the caller, finds the subject and runs the
// rule on the right map queue (P3).
//
// From GameApiImpl.PlayerGm.cs:
// GM command operations of the Player group (GameApi/Operations.cs IPlayerApi, PRD M6-4).
// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/atcommand.cpp:2948-3022 ACMD_FUNC(param) (STR..LUK and POW..CRT), 6073-6086 ACMD_FUNC(killable), 9552-9578 ACMD_FUNC(feelreset) and
//     ACMD_FUNC(hatereset); src/map/pc.cpp:9543-9568 pc_resetfeel / pc_resethate, 718-722 sg_info;
//   src/map/unit.cpp unit_stopattack (the units attacking the player stop when it is no longer killable).
// Left out: achievement_update_objective(AG_GOAL_STATUS), and feel_map / hate_mob in memory (ro_server
// has no Star Gladiator feel/hate state yet; the reset clears the six variables the skills would read).
//
// From GameApiImpl.cs:
// Core's implementation of the Game API (PRD §5). Every operation checks the
// caller's permission (P8) and runs on the subject's map queue (P3); values
// handed back are immutable copies (P1).
//
// From GameApiImpl.Fame.cs:
// Fame operations of the Player group (GameApi/Operations.cs IPlayerApi): atcommand @addfame and the script commands
// addfame / getfamerank. getfame is Player.ReadParam with SP_FAME (Status/PlayerParamsPort.cs).
// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/pc.cpp:1079-1097 pc_addfame (Social/Fame.cs AddFame), 1106-1131 pc_famerank (Social/FameLists.cs Rank),
//   src/map/script.cpp:27497-27530 BUILDIN_FUNC(addfame / getfame / getfamerank), src/map/atcommand.cpp:11277-11301 ACMD_FUNC(addfame)
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class PlayerApiService : ApiServiceBase, IPlayerApi
{
    internal PlayerApiService(GameApiFacade api) : base(api) { }

    // ---- Player (reads) ----

    public ApiResult<PlayerDetail> GetDetail(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Player.GetDetail")) return ResultCode.NotPermitted;
        var p = _world.OnlineByChar(charId);
        if (p is null) return ResultCode.NotFound;
        return ApiResult<PlayerDetail>.Success(OnMapSync(p, () =>
        {
            var c = p.Character;
            var items = p.Inventory.OrderBy(i => i.Index).Select(i => new InventoryEntry(i.Index, i.NameId, i.Amount, (int)i.Equip, i.Refine)).ToList();
            return new PlayerDetail(SnapshotOf(p), c.Str, c.Agi, c.Vit, c.Int, c.Dex, c.Luk, c.StatusPoint, c.SkillPoint, c.TraitPoint,
                p.IsDead || c.Hp == 0, p.Status.Weight, p.Status.MaxWeight, items);
        }));
    }

    // Ported from rathena src/map/pc.cpp:10204-10300 pc_readparam (Status/PlayerParamsPort.cs) (commit 1c33058), GPL-3.0
    public ApiResult<long> ReadParam(CallContext ctx, int charId, int type)
    {
        if (Denied(ctx, "Player.ReadParam")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return ApiResult<long>.Success(OnMapSync(p, () => RoServer.Core.Status.PlayerParams.Read(p, _world.Data.Jobs, type)));
    }

    // Ported from rathena src/map/pc.hpp pc_has_permission, src/map/pc_groups.cpp:361-370 (s_player_group::has_permission),
    // src/map/pc_groups.hpp:16-56 (e_pc_permission) (commit 1c33058), GPL-3.0. sd->permissions starts as the group's
    // (pc_group_pc_load); permission_add / permission_remove change the character's copy (Units/Player.cs, since 0.38).
    ApiResult<bool> IPlayerApi.HasPermission(CallContext ctx, int charId, int permission)
    {
        if (Denied(ctx, "Player.HasPermission")) return ResultCode.NotPermitted;
        if (permission < (int)Data.PcPermission.Trade || permission > (int)Data.PcPermission.TradeUnconditional) return ResultCode.InvalidArgument;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return ApiResult<bool>.Success(p.HasPermission(_world.Data.Groups, (Data.PcPermission)permission));
    }

    // Ported from rathena src/map/script.cpp:27771-27795 BUILDIN_FUNC(permission_add) / permission_remove (commit 1c33058),
    // GPL-3.0: sd->permissions.set / reset, the character's copy only (the group and other characters keep theirs).
    ApiResult IPlayerApi.SetPermission(CallContext ctx, int charId, int permission, bool on)
    {
        if (Denied(ctx, "Player.SetPermission")) return ResultCode.NotPermitted;
        if (permission < (int)Data.PcPermission.Trade || permission > (int)Data.PcPermission.TradeUnconditional) return ResultCode.InvalidArgument;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        p.SetPermission((Data.PcPermission)permission, on);
        return ApiResult.Success;
    }

    // ---- Player (writes) ----

    public ApiResult<int> Heal(CallContext ctx, int hp, int sp)
    {
        if (Denied(ctx, "Player.Heal")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => p.Map is { } map ? ApiResult<int>.Success(PlayerCommands.Heal(map, p, hp, sp)) : ResultCode.Unavailable);
    }

    // Ported from rathena src/map/status.cpp:1803-1880 (status_heal's AP part) (commit 1c33058), GPL-3.0
    ApiResult<int> IPlayerApi.HealAp(CallContext ctx, int ap)
    {
        if (Denied(ctx, "Player.HealAp")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => ApiResult<int>.Success(ApPort.Heal(p, ap)));
    }

    // Ported from rathena src/map/atcommand.cpp:1397-1412 (commit 1c33058), GPL-3.0
    public ApiResult<int> HealAsCommand(CallContext ctx, int hp, int sp)
    {
        if (Denied(ctx, "Player.HealAsCommand")) return ResultCode.NotPermitted; // the same rule as Player.Heal
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Map is not { } map) return ResultCode.Unavailable;
            var healed = PlayerCommands.Heal(map, p, hp, sp);
            // status_damage(...), then clif_damage(*sd, *sd, gettick(), 0, 0, -hp, 0, DMG_ENDURE, 0, false)
            if (hp < 0 && p.OnMap) Combat.ClifDamage(map, p, p, map.Now, 0, 0, -(long)hp, 0, DamageType.Endure, 0, false);
            return ApiResult<int>.Success(healed);
        });
    }

    public ApiResult Kill(CallContext ctx)
    {
        if (Denied(ctx, "Player.Kill")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => p.Map is { } map && PlayerCommands.Kill(map, p) ? ApiResult.Success : ResultCode.Unavailable);
    }

    public ApiResult Revive(CallContext ctx, int hpPercent, int spPercent)
    {
        if (Denied(ctx, "Player.Revive")) return ResultCode.NotPermitted;
        if (hpPercent is < 0 or > 100 || spPercent is < 0 or > 100) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => p.Map is { } map && PlayerCommands.Revive(map, p, hpPercent, spPercent) ? ApiResult.Success : ResultCode.Unavailable);
    }

    public ApiResult<int> SetBaseLevel(CallContext ctx, int level, string? notice = null) =>
        SetLevel(ctx, "Player.SetBaseLevel", level, job: false, notice);

    public ApiResult<int> SetJobLevel(CallContext ctx, int level, string? notice = null) =>
        SetLevel(ctx, "Player.SetJobLevel", level, job: true, notice);

    private ApiResult<int> SetLevel(CallContext ctx, string op, int level, bool job, string? notice)
    {
        var said = CallerNotice(ctx, notice);
        if (Denied(ctx, op)) return ResultCode.NotPermitted;
        if (level < 1) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var data = _world.Data;
        return OnMapSync<ApiResult<int>>(p, () =>
        {
            var c = p.Character;
            var cur = job ? c.JobLevel : c.BaseLevel;
            var max = job ? Experience.MaxJobLevel(p, data) : Experience.MaxBaseLevel(p, data);
            var target = Math.Clamp(level, 1, Math.Max(1, max));
            if (target == cur) return ResultCode.Unavailable;
            if (job) PlayerCommands.ChangeJobLevel(p, data, target - cur, said);
            else PlayerCommands.ChangeBaseLevel(p, data, target - cur, said);
            return ApiResult<int>.Success(job ? c.JobLevel : c.BaseLevel);
        });
    }

    public ApiResult<int> AddZeny(CallContext ctx, int amount)
    {
        if (Denied(ctx, "Player.AddZeny")) return ResultCode.NotPermitted;
        if (amount == 0) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (amount == int.MinValue) amount++; // cap_value(zeny, -MAX_ZENY, MAX_ZENY)
        return OnMapSync<ApiResult<int>>(p, () =>
        {
            if (amount > 0) Experience.GetZeny(p, amount);
            else if (p.Character.Zeny < -amount) return ResultCode.NotEnoughZeny;
            else Experience.PayZeny(p, -amount);
            return ApiResult<int>.Success(p.Character.Zeny);
        });
    }

    public ApiResult<int> AdjustAllStats(CallContext ctx, int amount)
    {
        if (Denied(ctx, "Player.AdjustAllStats")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<int>>(p, () =>
        {
            // ACMD_FUNC(stat_all) (atcommand.cpp:3043-3049): PC_PERM_BYPASS_MAX_STAT lifts the cap to SHRT_MAX for a given
            // value; ro_server never passed it before local batch 25
            var bypass = p.HasPermission(_world.Data.Groups, Data.PcPermission.BypassMaxStat);
            var n = PlayerCommands.AdjustAllStats(p, _world.Data, amount, bypass);
            return n == 0 ? ResultCode.Unavailable : ApiResult<int>.Success(n);
        });
    }

    public ApiResult<int> ResetItems(CallContext ctx)
    {
        if (Denied(ctx, "Player.ResetItems")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<int>.Success(OnMapSync(p, () => PlayerCommands.ResetItems(p, _world.Data)));
    }

    public ApiResult<int> AdjustStat(CallContext ctx, int stat, int amount)
    {
        if (Denied(ctx, "Player.AdjustStat")) return ResultCode.NotPermitted;
        if (amount == 0 || stat is < 0 or > 11) return ResultCode.InvalidArgument; // msg 1013
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<int>>(p, () =>
        {
            var bypass = p.HasPermission(_world.Data.Groups, PcPermission.BypassMaxStat); // PC_PERM_BYPASS_MAX_STAT
            var n = stat < 6
                ? PlayerCommands.AdjustStat(p, _world.Data, Sp.Str + stat, amount, bypass)
                : PlayerCommands.AdjustTrait(p, _world.Data, ScriptStats.Pow + stat - 6, amount, bypass);
            return n == -2 ? ResultCode.NotFound : n < 0 ? ResultCode.Unavailable : ApiResult<int>.Success(n);
        });
    }

    // Ported from rathena src/map/atcommand.cpp:3090-3157 ACMD_FUNC(trait_all) (commit 1c33058), GPL-3.0. Since 0.39.
    public ApiResult<int> AdjustAllTraits(CallContext ctx, int amount)
    {
        if (Denied(ctx, "Player.AdjustAllTraits")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<int>>(p, () =>
        {
            var bypass = p.HasPermission(_world.Data.Groups, PcPermission.BypassMaxStat); // PC_PERM_BYPASS_MAX_STAT
            var n = PlayerCommands.AdjustAllTraits(p, _world.Data, amount, bypass);
            return n == -2 ? ResultCode.NotFound : n == 0 ? ResultCode.Unavailable : ApiResult<int>.Success(n);
        });
    }

    // Ported from rathena src/map/atcommand.cpp:10929-11026 ACMD_FUNC(clonestat) (commit 1c33058), GPL-3.0. Since 0.39.
    // The source is read on its own map's queue first, then the subject changes on its queue (rAthena has one thread).
    public ApiResult<IReadOnlyList<StatCloneLimit>> CloneStats(CallContext ctx, int fromCharId)
    {
        if (Denied(ctx, "Player.CloneStats")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.OnlineByChar(fromCharId) is not { } from) return ResultCode.NotFound;
        var source = OnMapSync(from, () => PlayerCommands.StatsOf(from.Character));
        return OnMapSync<ApiResult<IReadOnlyList<StatCloneLimit>>>(p, () =>
        {
            var bypass = p.HasPermission(_world.Data.Groups, PcPermission.BypassStatOnClone); // PC_PERM_BYPASS_STAT_ONCLONE
            return ApiResult<IReadOnlyList<StatCloneLimit>>.Success(PlayerCommands.CloneStats(p, _world.Data, source, bypass));
        });
    }

    public ApiResult<bool> ToggleKillable(CallContext ctx)
    {
        if (Denied(ctx, "Player.ToggleKillable")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            p.Killable = !p.Killable;
            if (!p.Killable && p.Map is { } map)
            {
                // map_foreachinallrange(unit_stopattack, sd, AREA_SIZE, BL_CHAR, sd->id)
                foreach (var u in map.Units.ToList())
                    if (u.Target == p.Id && Math.Abs(u.X - p.X) <= MapInstance.AreaSize && Math.Abs(u.Y - p.Y) <= MapInstance.AreaSize)
                        Combat.StopAttack(map, u);
            }
            return ApiResult<bool>.Success(p.Killable);
        });
    }

    // Ported from rathena src/map/atcommand.cpp:9518-9529 ACMD_FUNC(noask) (commit 1c33058), GPL-3.0; the flag is read by
    // Social/NoAsk.cs's callers.
    public ApiResult<bool> ToggleNoAsk(CallContext ctx)
    {
        if (Denied(ctx, "Player.ToggleNoAsk")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            p.NoAsk = !p.NoAsk;
            return ApiResult<bool>.Success(p.NoAsk);
        });
    }

    private static readonly string[] FeelVars = ["PC_FEEL_SUN", "PC_FEEL_MOON", "PC_FEEL_STAR"];

    private static readonly string[] HateVars = ["PC_HATE_MOB_SUN", "PC_HATE_MOB_MOON", "PC_HATE_MOB_STAR"];

    public ApiResult ResetFeelHate(CallContext ctx, bool hate)
    {
        if (Denied(ctx, "Player.ResetFeelHate")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var jobs = _world.Data.Jobs;
        // (sd->class_&MAPID_SECONDMASK) != MAPID_STAR_GLADIATOR: msg 35
        if (jobs.Get(p.Character.Class) is not { } job || !jobs.IsJob(job.MapId, JobDb.SecondMask, "STAR_GLADIATOR"))
            return ResultCode.Unavailable;
        foreach (var name in hate ? HateVars : FeelVars)
        {
            var r = Variables.Set(ctx, name, 0);
            if (!r.Ok) return r;
        }
        return ApiResult.Success;
    }

    // ---- Player ----

    public ApiResult<PlayerInfo> Get(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Player.Get")) return ResultCode.NotPermitted;
        if (RoServer.Core.Status.StatusCalcPort.Calculating(charId) is { } calc) return ApiResult<PlayerInfo>.Success(SnapshotOf(calc)); // item scripts in status_calc_pc
        var p = _world.OnlineByChar(charId);
        if (p is null) return ResultCode.NotFound;
        // A read from another map's actor takes the snapshot in place instead of waiting on the player's map (review I1):
        // rathena's map_nick2sd / map_charid2sd are global lookups any script may use, a player loading another map
        // included (map.cpp, live batch 43: getcharid(0,"name") from an NPC on izlude for a player headed to prontera).
        // The snapshot only reads; changes still go through the player's map queue.
        var map = p.Map ?? p.PendingMap;
        if (RoServer.Core.World.MapActor.Current is { WaitsOnMaps: false } && map is not null && !map.Actor.IsCurrent)
            return ApiResult<PlayerInfo>.Success(SnapshotOf(p));
        return ApiResult<PlayerInfo>.Success(OnMap(p, () => SnapshotOf(p)).GetAwaiter().GetResult());
    }

    public ApiResult<PlayerInfo> GetByName(CallContext ctx, string name)
    {
        if (Denied(ctx, "Player.GetByName")) return ResultCode.NotPermitted;
        var p = _world.OnlineByName(name);
        return p is null ? ResultCode.NotFound : Get(ctx, p.CharId);
    }

    public ApiResult<IReadOnlyList<int>> Online(CallContext ctx)
    {
        if (Denied(ctx, "Player.Online")) return ResultCode.NotPermitted;
        return ApiResult<IReadOnlyList<int>>.Success(_world.Online.Select(p => p.CharId).Order().ToList());
    }

    public ApiResult<int> CharOfAccount(CallContext ctx, int accountId)
    {
        if (Denied(ctx, "Player.CharOfAccount")) return ResultCode.NotPermitted;
        return _world.OnlineByAccount(accountId) is { } p ? ApiResult<int>.Success(p.CharId) : ResultCode.NotFound;
    }

    // Ported from rathena src/map/script.cpp:18812-18820 BUILDIN_FUNC(checkidle) (commit 1c33058), GPL-3.0:
    // DIFF_TICK(last_tick, sd->idletime) (Units/PlayerIdle.cs)
    public ApiResult<long> IdleSeconds(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Player.IdleSeconds")) return ResultCode.NotPermitted;
        return _world.OnlineByChar(charId) is { } p ? ApiResult<long>.Success(PlayerIdle.Seconds(p, PlayerIdle.Now(p))) : ResultCode.NotFound;
    }

    // Ported from rathena src/map/script.cpp:18823-18842 BUILDIN_FUNC(checkidlehom) / (checkidlemer) (commit 1c33058),
    // GPL-3.0: DIFF_TICK(last_tick, sd->idletime_hom / idletime_mer) (Units/PlayerIdle.cs)
    public ApiResult<long> IdleSeconds(CallContext ctx, int charId, IdleClock clock)
    {
        if (Denied(ctx, "Player.IdleSeconds")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        var now = PlayerIdle.Now(p);
        return ApiResult<long>.Success(clock switch
        {
            IdleClock.Homunculus => now - PlayerIdle.HomIdleTime(p),
            IdleClock.Mercenary => now - PlayerIdle.MerIdleTime(p),
            _ => PlayerIdle.Seconds(p, now),
        });
    }

    public ApiResult AddFame(CallContext ctx, int count)
    {
        if (Denied(ctx, "Player.AddFame")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        // pc_addfame returns false (and logs a warning) for a class without a fame list
        return OnMapSync(p, () => Fame.AddFame(p, _world.Data, count) ? ApiResult.Success : ResultCode.Unavailable);
    }

    public ApiResult<int> FameRank(CallContext ctx)
    {
        if (Denied(ctx, "Player.FameRank")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        // pc_famerank(sd->status.char_id, sd->class_ & MAPID_SECONDMASK): 0 for other classes or when not listed
        return OnMapSync(p, () => ApiResult<int>.Success(
            Fame.RankTypeOf(_world.Data, p.Character.Class) is { } type ? Fame.RankOf(p, p.CharId, type) : 0));
    }
}
