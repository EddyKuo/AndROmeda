// The Quest service of the Game API (IQuestApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Quests.cs:
// Game API: the Quest and Storage groups and Admin.Hide (PRD §5.4, §7 M3-3, M3-4, M3-6).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:21057-21206 setquest, erasequest, completequest, changequest, checkquest,
//    isbegin_quest, showevent (icon and colour checks); 10959-10968 openstorage
//  - src/map/atcommand.cpp:1037-1053 ACMD_FUNC(storage), 1127-1163 ACMD_FUNC(hide); src/map/clif.cpp:4380-4411 clif_changeoption
//
// @hide is Units/GmHide.cs (Admin.Hide in AdminApiService.cs).
using RoServer.Core.Items;
using RoServer.Core.Quests;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Api;

internal sealed partial class QuestApiService : ApiServiceBase, IQuestApi
{
    internal QuestApiService(GameApiFacade api) : base(api) { }

    private const int QTypeNone = 9999;       // script.hpp QTYPE_NONE

    private const int QMarkMax = 4;           // script.hpp QMARK_MAX (NONE, YELLOW, GREEN, PURPLE)

    // ---- Quest ----

    ApiResult IQuestApi.Set(CallContext ctx, int questId) => WithSubject(ctx, "Quest.Set", p =>
    {
        if (_world.Data.Quests.Get(questId) is null) return ResultCode.NotFound;
        if (QuestPort.Add(p, _world.Data, questId) != 0) return ResultCode.Unavailable;
        QuestInfo.Show(p); // script.cpp:21073
        return ApiResult.Success;
    });

    ApiResult IQuestApi.Change(CallContext ctx, int fromId, int toId) => WithSubject(ctx, "Quest.Change", p =>
    {
        if (_world.Data.Quests.Get(toId) is null) return ResultCode.NotFound;
        if (QuestPort.Change(p, _world.Data, fromId, toId) != 0) return ResultCode.Unavailable;
        QuestInfo.Show(p); // script.cpp:21128
        return ApiResult.Success;
    });

    ApiResult IQuestApi.Complete(CallContext ctx, int questId) => WithSubject(ctx, "Quest.Complete", p =>
        ShowAfter(p, QuestPort.UpdateStatus(p, questId, QuestState.Complete) == 0 ? ApiResult.Success : ResultCode.NotFound)); // script.cpp:21108

    ApiResult IQuestApi.Erase(CallContext ctx, int questId) => WithSubject(ctx, "Quest.Erase", p =>
        ShowAfter(p, QuestPort.Delete(p, questId) == 0 ? ApiResult.Success : ResultCode.NotFound)); // script.cpp:21091

    ApiResult<int> IQuestApi.State(CallContext ctx, int questId, QuestCheckType type) => WithSubject(ctx, "Quest.State", p =>
        type is < QuestCheckType.HaveQuest or > QuestCheckType.Hunting
            ? ResultCode.InvalidArgument
            : ApiResult<int>.Success(QuestPort.Check(p, _world.Data, questId, (QuestCheck)type)));

    ApiResult IQuestApi.ShowEvent(CallContext ctx, int icon, int color) => WithSubject(ctx, "Quest.ShowEvent", p =>
    {
        if (_world.Npcs.Get(ctx.Caller.NpcId) is not { } nd) return ResultCode.NotFound;
        if (color < 0 || color >= QMarkMax) color = 0; // Invalid color, defaulting to QMARK_NONE
        if (icon < 0 || (icon > 8 && icon != QTypeNone) || icon == 7) icon = QTypeNone; // PACKETVER >= 20120410
        QuestPort.ShowEvent(p, nd, icon, color);
        return ApiResult.Success;
    });

    /// <summary>The script commands call pc_show_questinfo after quest_update_status / quest_delete whatever they returned.</summary>
    private static ApiResult ShowAfter(Units.Player p, ApiResult r)
    {
        QuestInfo.Show(p);
        return r;
    }

    ApiResult IQuestApi.Info(CallContext ctx, int icon, int color, string? condition)
    {
        if (Denied(ctx, "Quest.Info")) return ResultCode.NotPermitted;
        // BUILDIN_FUNC(questinfo): "No NPC attached." when there is no NPC or it is not on a map (floating NPC)
        if (_world.Npcs.Get(ctx.Caller.NpcId) is not { } nd || nd.MapName == "-" || _world.Map(nd.MapName) is null)
            return ResultCode.NotFound;
        if (color < QuestInfo.QMarkNone || color >= QuestInfo.QMarkMax) color = QuestInfo.QMarkNone;
        QuestInfo.Register(_world, nd, QuestInfo.CheckIcon(icon), color, condition);
        return ApiResult.Success;
    }

    ApiResult IQuestApi.Refresh(CallContext ctx) => WithSubject(ctx, "Quest.Refresh", p =>
    {
        QuestInfo.Show(p); // BUILDIN_FUNC(questinfo_refresh)
        return ApiResult.Success;
    });

    ApiResult<IReadOnlyList<QuestProgress>> IQuestApi.Get(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Quest.Get")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return OnMap(p, () => ApiResult<IReadOnlyList<QuestProgress>>.Success(QuestLog.Of(p).Entries
            .Select(e => new QuestProgress(e.QuestId, (QuestStateValue)e.State, e.Time, e.Count.ToArray())).ToList())).GetAwaiter().GetResult();
    }

    ApiResult<bool> IQuestApi.Exists(CallContext ctx, int questId) =>
        Denied(ctx, "Quest.Exists") ? ResultCode.NotPermitted : ApiResult<bool>.Success(_world.Data.Quests.Get(questId) is not null);

    ApiResult IQuestApi.SetProgress(CallContext ctx, int questId, QuestStateValue state, bool hunted, bool expired) =>
        WithSubject(ctx, "Quest.SetProgress", p =>
        {
            if (state is < QuestStateValue.Inactive or > QuestStateValue.Complete) return ResultCode.InvalidArgument;
            return QuestPort.SetProgress(p, _world.Data, questId, (QuestState)state, hunted, expired) == 0 ? ApiResult.Success : ResultCode.NotFound;
        });
}
