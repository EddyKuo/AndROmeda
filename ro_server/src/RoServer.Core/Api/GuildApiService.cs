// The Guild service of the Game API (IGuildApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Guild.cs:
// Game API: the Guild group (PRD §5.4 Social, M4). Reads go through GuildService's lock;
// SkillUp runs guild_skillup like rathena's guildskill (src/map/script.cpp:10399-10415,
// commit 1c33058, GPL-3.0).
//
// From GameApiImpl.GuildInfo.cs:
// Guild.RequestInfo (requestguildinfo) and Status.AreaPercentHeal (areapercentheal).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/guild.cpp:750-769 guild_npc_request_info, 905-914 (guild_recv_info: the waiting events run, npc_event_do)
//  - src/map/script.cpp:5737-5765 buildin_areapercentheal_sub / BUILDIN_FUNC(areapercentheal) (map_foreachinallarea, BL_PC)
// Differences: the waiting events are kept per call (an awaited load) instead of a list per guild id; each runs once
// the guild is held by the server, none when the guild does not exist (guild_recv_noinfo drops them in rathena too).
//
// From GameApiImpl.Woe.cs:
// Game API for the siege scripts: guardians, maprespawnguildid, getguildalliance, mapwarp and jobcanentermap.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:13840-13893 buildin_maprespawnguildid_sub_pc / _sub_mob / BUILDIN_FUNC(maprespawnguildid),
//    14311-14360 BUILDIN_FUNC(mapwarp), 14597-14631 BUILDIN_FUNC(guardian), 14681-14715 BUILDIN_FUNC(guardianinfo),
//    25007-25036 BUILDIN_FUNC(jobcanentermap), 25048-25090 BUILDIN_FUNC(getguildalliance)
//  - src/map/pc.cpp:15455-15484 pc_job_can_entermap; src/map/map.cpp:4872-4890 (MF_RESTRICTED zone bits)
// Clones are killed only with guild_maprespawn_clones (script.cpp:13861).
using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class GuildApiService : ApiServiceBase, IGuildApi
{
    internal GuildApiService(GameApiFacade api) : base(api) { }

    ApiResult<GuildInfo> IGuildApi.Get(CallContext ctx, int guildId)
    {
        if (Denied(ctx, "Guild.Get")) return ResultCode.NotPermitted;
        var info = _world.Guilds.Read(() => _world.Guilds.Find(guildId) is { } g ? Info(g) : null);
        return info is null ? ResultCode.NotFound : ApiResult<GuildInfo>.Success(info);
    }

    private static GuildInfo Info(RoServer.Core.Social.Guild g) => new(
        g.GuildId, g.Name, g.Master, g.Members[0].CharId, g.GuildLv, g.MemberCount, g.MaxMember, g.ConnectMember, g.AverageLv,
        g.Exp, g.NextExp, g.SkillPoint, g.EmblemId, g.Mes1, g.Mes2);

    ApiResult<int> IGuildApi.Find(CallContext ctx, string name)
    {
        if (Denied(ctx, "Guild.Find")) return ResultCode.NotPermitted;
        return _world.Guilds.FindByName(name) is { } g ? ApiResult<int>.Success(g.GuildId) : ResultCode.NotFound;
    }

    ApiResult<int> IGuildApi.IdOf(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Guild.IdOf")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return ApiResult<int>.Success(_world.Guilds.Read(() => p.Character.GuildId ?? 0));
    }

    ApiResult<IReadOnlyList<GuildMemberSummary>> IGuildApi.Members(CallContext ctx, int guildId)
    {
        if (Denied(ctx, "Guild.Members")) return ResultCode.NotPermitted;
        var list = _world.Guilds.Read(() =>
        {
            if (_world.Guilds.Find(guildId) is not { } g) return null;
            return (IReadOnlyList<GuildMemberSummary>)g.Members.Take(g.MaxMember).Where(m => m.AccountId > 0)
                .Select(m => new GuildMemberSummary(m.AccountId, m.CharId, m.Name, m.Position,
                    m.Position is >= 0 and < RoServer.Core.Social.Guild.MaxPosition ? g.Positions[m.Position].Name : "",
                    m.Online != 0, m.Lv, m.Class, m.Exp))
                .ToList();
        });
        return list is null ? ResultCode.NotFound : ApiResult<IReadOnlyList<GuildMemberSummary>>.Success(list);
    }

    ApiResult<int> IGuildApi.SkillLevel(CallContext ctx, int guildId, int skillId)
    {
        if (Denied(ctx, "Guild.SkillLevel")) return ResultCode.NotPermitted;
        var lv = _world.Guilds.Read(() => _world.Guilds.Find(guildId) is { } g ? g.SkillLevel(skillId) : (int?)null);
        return lv is { } v ? ApiResult<int>.Success(v) : ResultCode.NotFound;
    }

    ApiResult<int> IGuildApi.SkillUp(CallContext ctx, int skillId, int times)
    {
        if (Denied(ctx, "Guild.SkillUp")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var gained = 0;
        for (var i = 0; i < times; i++)
        {
            var before = _world.Guilds.Read(() => p.GuildState.Guild?.SkillLevel(skillId) ?? 0);
            _world.Guilds.SkillUp(p, skillId);
            if (_world.Guilds.Read(() => p.GuildState.Guild?.SkillLevel(skillId) ?? 0) > before) gained++;
        }
        return ApiResult<int>.Success(gained);
    }

    // Ported from rathena src/map/atcommand.cpp:3164-3199 ACMD_FUNC(guildlevelup) and src/char/int_guild.cpp:1487-1496
    // (commit 1c33058), GPL-3.0; GuildService.ChangeLevel holds the rules.
    ApiResult<int> IGuildApi.ChangeLevel(CallContext ctx, int levels, string? notice)
    {
        if (Denied(ctx, "Guild.ChangeLevel")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return _world.Guilds.ChangeLevel(p, levels, CallerNotice(ctx, notice)) is { } added ? ApiResult<int>.Success(added) : ResultCode.NotFound;
    }

    // Ported from rathena src/map/guild.cpp:689-718 guild_create and 2289-2364 guild_break (commit 1c33058), GPL-3.0,
    // for ACMD_FUNC(guild) / ACMD_FUNC(breakguild) (src/map/atcommand.cpp:3975-4028); GuildService holds the rules.
    // Both run on the subject's map queue, like the packets that ask for them.
    ApiResult IGuildApi.Create(CallContext ctx, string name, bool emperiumCheck)
    {
        if (Denied(ctx, "Guild.Create")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => _world.Guilds.Create(p, name ?? "", emperiumCheck)) ? ApiResult.Success : ResultCode.Unavailable;
    }

    ApiResult IGuildApi.Break(CallContext ctx, string name)
    {
        if (Denied(ctx, "Guild.Break")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Guilds.Read(() => p.GuildState.Guild is null)) return ResultCode.NotFound;
        return OnMapSync(p, () => _world.Guilds.Break(p, name ?? "")) ? ApiResult.Success : ResultCode.Unavailable;
    }

    // Ported from rathena src/map/atcommand.cpp:6870-6917 ACMD_FUNC(changegm) and src/map/guild.cpp:2193-2223
    // guild_gm_change (commit 1c33058), GPL-3.0; GuildService.ChangeGmCommand holds the rules. On the subject's map queue.
    ApiResult<int> IGuildApi.ChangeGm(CallContext ctx, string? memberName)
    {
        if (Denied(ctx, "Guild.ChangeGm")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var refused = OnMapSync(p, () => _world.Guilds.ChangeGmCommand(p, memberName));
        return refused is { } msg ? new ApiResult<int>(ResultCode.Unavailable, msg) : ApiResult<int>.Success(0);
    }

    // Ported from rathena src/map/guild.cpp:2639-2647 guild_has_permission (commit 1c33058), GPL-3.0
    ApiResult<bool> IGuildApi.HasPermission(CallContext ctx, int permission)
    {
        if (Denied(ctx, "Guild.HasPermission")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<bool>.Success(_world.Guilds.Read(() =>
        {
            if (p.GuildState.Guild is not { } g) return false;
            var pos = GuildPackets.PositionOf(g, p);
            return pos >= 0 && (g.Positions[pos].Mode & permission) != 0;
        }));
    }

    // Ported from rathena src/map/atcommand.cpp:1056-1087 ACMD_FUNC(gstorage) and src/map/script.cpp:10970-10981
    // BUILDIN_FUNC(guildopenstorage) (commit 1c33058), GPL-3.0
    ApiResult<int> IGuildApi.OpenStorage(CallContext ctx, bool atCommand)
    {
        if (Denied(ctx, "Guild.OpenStorage")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMap(p, () =>
        {
            // ACMD_FUNC(gstorage): sd->npc_id || vending || buyingstore || trading
            if (atCommand && (_world.NpcScripts?.IsBusy(p.CharId) == true || Items.Vending.IsBusy(p) || Items.Trade.IsTrading(p)))
                return (ApiResult<int>)ResultCode.Cancelled;
            return ApiResult<int>.Success((int)Items.GuildStorage.Open(p, _world));
        }).GetAwaiter().GetResult();
    }

    // Ported from rathena src/map/script.cpp:10983-10998 BUILDIN_FUNC(guildopenstorage_log) (commit 1c33058), GPL-3.0
    ApiResult<int> IGuildApi.StorageLog(CallContext ctx)
    {
        if (Denied(ctx, "Guild.StorageLog")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<int>.Success((int)Items.GuildStorage.ReadLog(p, _world));
    }

    ApiResult<IReadOnlyList<InventoryEntry>> IGuildApi.StorageItems(CallContext ctx, int guildId)
    {
        if (Denied(ctx, "Guild.StorageItems")) return ResultCode.NotPermitted;
        if (_world.Guilds.FindStorage(guildId) is not { } box) return ResultCode.NotFound;
        lock (box)
            return ApiResult<IReadOnlyList<InventoryEntry>>.Success(box.Items.OrderBy(i => i.Index)
                .Select(i => new InventoryEntry(i.Index, i.NameId, i.Amount, (int)i.Equip, i.Refine)).ToList());
    }

    ApiResult IGuildApi.GiveExp(CallContext ctx, long exp)
    {
        if (Denied(ctx, "Guild.GiveExp")) return ResultCode.NotPermitted;
        if (exp <= 0) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return _world.Guilds.GetExp(p, exp) > 0 ? ApiResult.Success : ResultCode.NotFound;
    }

    ApiResult IGuildApi.RequestInfo(CallContext ctx, int guildId, string ev)
    {
        if (Denied(ctx, "Guild.RequestInfo")) return ResultCode.NotPermitted;
        if (guildId <= 0) return ApiResult.Success;
        if (_world.Guilds.Find(guildId) is not null)
        {
            if (ev.Length > 0) _world.RaiseEvent(new PlayerNpcEvent(ev, 0)); // npc_event_doall(event)
            return ApiResult.Success;
        }
        _ = Task.Run(async () =>
        {
            await _world.Guilds.RequestInfoAsync(guildId); // guild_request_info
            if (ev.Length > 0 && _world.Guilds.Find(guildId) is not null) _world.RaiseEvent(new PlayerNpcEvent(ev, 0)); // npc_event_do(ev->name)
        });
        return ApiResult.Success;
    }

    ApiResult<int> IGuildApi.Alliance(CallContext ctx, int guildId1, int guildId2)
    {
        if (Denied(ctx, "Guild.Alliance")) return ResultCode.NotPermitted;
        if (guildId1 < 1 || guildId2 < 1) return ApiResult<int>.Success(0);
        if (guildId1 == guildId2) return ApiResult<int>.Success(1);
        var g1 = _world.Guilds.Find(guildId1);
        if (g1 is null) return ApiResult<int>.Success(-2);
        if (_world.Guilds.Find(guildId2) is null) return ApiResult<int>.Success(-1);
        return ApiResult<int>.Success(_world.Guilds.Read(() =>
        {
            var a = g1.Alliances.FirstOrDefault(x => x.GuildId == guildId2);
            return a is null ? 0 : a.Opposition != 0 ? 2 : 1;
        }));
    }
}
