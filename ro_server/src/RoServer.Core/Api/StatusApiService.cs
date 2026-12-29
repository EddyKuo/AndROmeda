// The Status service of the Game API (IStatusApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Items.cs:
// The Status and Skill groups of the Game API (PRD §5.4, §6.4 S4, §7 M2-2): item scripts add
// bonuses through Status.AddModifier while status_calc_pc runs them, consumables heal through
// Status.ItemHeal / PercentHeal and cast item skills through Skill.ItemSkill (Skills/SkillItems.cs). The rules are in
// Status/BonusPort.cs, Status/StatusCalcPort.cs and Items/ItemUse.cs.
//
// From GameApiImpl.GuildInfo.cs:
// Guild.RequestInfo (requestguildinfo) and Status.AreaPercentHeal (areapercentheal).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/guild.cpp:750-769 guild_npc_request_info, 905-914 (guild_recv_info: the waiting events run, npc_event_do)
//  - src/map/script.cpp:5737-5765 buildin_areapercentheal_sub / BUILDIN_FUNC(areapercentheal) (map_foreachinallarea, BL_PC)
// Differences: the waiting events are kept per call (an awaited load) instead of a list per guild id; each runs once
// the guild is held by the server, none when the guild does not exist (guild_recv_noinfo drops them in rathena too).
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class StatusApiService : ApiServiceBase, IStatusApi
{
    internal StatusApiService(GameApiFacade api) : base(api) { }

    public ApiResult AddModifier(CallContext ctx, StatusModifier modifier)
    {
        if (Denied(ctx, "Status.AddModifier")) return ResultCode.NotPermitted;
        // The player being calculated may not be online yet (or at all, e.g. a preview); look there first.
        if (((ctx.Subject == 0 ? null : StatusCalcPort.Calculating(ctx.Subject)) ?? Subject(ctx)) is not { } p) return ResultCode.NoSubject;
        if (modifier.Values.Count is < 1 or > 5) return ResultCode.InvalidArgument;
        // Runs inline: the calculation that ran the script is on this thread (status_calc_pc -> run_script -> pc_bonus).
        return StatusCalcPort.ApplyModifier(p, modifier.Type, modifier.Values, modifier.Skill) switch
        {
            null => ResultCode.Unavailable,
            false => ResultCode.NotFound,
            true => ApiResult.Success,
        };
    }

    // Ported from rathena src/map/script.cpp:10128-10250 (buildin_autobonus, autobonus2, autobonus3) (commit 1c33058), GPL-3.0
    public ApiResult AddAutoBonus(CallContext ctx, int kind, string script, int rate, long durationMs, int flag, string? otherScript)
    {
        if (Denied(ctx, "Status.AddAutoBonus")) return ResultCode.NotPermitted;
        if (kind is < 1 or > 3) return ResultCode.InvalidArgument;
        // Only while status_calc_pc runs the item's script: the position is that of current_equip_item_index.
        if ((ctx.Subject == 0 ? null : StatusCalcPort.Calculating(ctx.Subject)) is not { } p) return ResultCode.Unavailable;
        var k = (AutoBonusKind)kind;
        if (k == AutoBonusKind.OnSkill && _world.Data.Skills.Get(flag) is null) return ResultCode.NotFound; // skill_get_index
        var pos = StatusCalcPort.BonusOf(p).CurrentEquipPos;
        rate = (short)rate; // int16 rate
        var dur = (long)(uint)durationMs; // uint32 dur
        if (rate == 0 || dur == 0 || pos == 0) return ApiResult.Success;
        AutoBonus.Add(p, k, script, rate, dur, flag, otherScript, pos);
        return ApiResult.Success;
    }

    // Ported from rathena src/map/script.cpp:10252-10340 (buildin_petautobonus, petautobonus2, petautobonus3) (commit 1c33058), GPL-3.0
    public ApiResult AddPetAutoBonus(CallContext ctx, int kind, string script, int rate, long durationMs, int flag, string? otherScript)
    {
        if (Denied(ctx, "Status.AddPetAutoBonus")) return ResultCode.NotPermitted;
        if (kind is < 1 or > 3) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p || PetPort.PetOf(p) is not { } pd) return ResultCode.NoSubject; // "Requires an active pet."
        var k = (AutoBonusKind)kind;
        rate = (short)rate; // int16 rate
        var dur = (long)(uint)durationMs; // uint32 dur
        if (rate == 0 || dur == 0 || string.IsNullOrEmpty(script)) return ApiResult.Success;
        if (k == AutoBonusKind.OnSkill && _world.Data.Skills.Get(flag) is null) return ResultCode.NotFound; // skill_get_index
        AutoBonus.AddPet(pd, k, script, rate, dur, flag, otherScript);
        return ApiResult.Success;
    }

    public ApiResult<int> ItemHeal(CallContext ctx, int itemId, int hp, int sp)
    {
        if (Denied(ctx, "Status.ItemHeal")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => p.Map is { } map ? ApiResult<int>.Success(ItemUse.ItemHeal(map, p, itemId, hp, sp)) : ResultCode.Unavailable);
    }

    public ApiResult<int> PercentHeal(CallContext ctx, int hpRate, int spRate)
    {
        if (Denied(ctx, "Status.PercentHeal")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => p.Map is { } map ? ApiResult<int>.Success(ItemUse.ScriptPercentHeal(map, p, hpRate, spRate)) : ResultCode.Unavailable);
    }

    ApiResult IStatusApi.AreaPercentHeal(CallContext ctx, string mapName, int x0, int y0, int x1, int y1, int hpRate, int spRate)
    {
        if (Denied(ctx, "Status.AreaPercentHeal")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        if (Loaded(mapName) is not { } map) return ApiResult.Success; // nobody there
        if (x0 > x1) (x0, x1) = (x1, x0);
        if (y0 > y1) (y0, y1) = (y1, y0);
        void Heal()
        {
            foreach (var p in map.Players.ToList())
                if (p.X >= x0 && p.X <= x1 && p.Y >= y0 && p.Y <= y1) ItemUse.PercentHeal(map, p, hpRate, spRate); // pc_percentheal
        }
        if (map.Actor.IsCurrent) Heal();
        else map.Actor.Post(Heal);
        return ApiResult.Success;
    }
}
