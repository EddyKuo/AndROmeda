// The Achievement service of the Game API (IAchievementApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.M5.cs:
// Game API of the smaller M5 systems (GameApi/M5Systems.cs): achievements, cash points and the cash shop,
// the bank, clans, marriage and adoption. The work is in Core/Achievements, Core/Economy and Core/Social;
// this file checks permissions, finds the players and runs each change on the player's map queue.
using RoServer.Core.Achievements;
using RoServer.Core.Economy;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class AchievementApiService : ApiServiceBase, IAchievementApi
{
    internal AchievementApiService(GameApiFacade api) : base(api) { }

    ApiResult IAchievementApi.Add(CallContext ctx, int achievementId)
    {
        if (Denied(ctx, "Achievement.Add")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (!Ach.Db.Exists(achievementId)) return ResultCode.NotFound;
        return OnMapSync(p, () => Ach.Add(p, achievementId) is not null ? ApiResult.Success : ResultCode.Unavailable);
    }

    ApiResult IAchievementApi.Remove(CallContext ctx, int achievementId)
    {
        if (Denied(ctx, "Achievement.Remove")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (!Ach.Db.Exists(achievementId)) return ResultCode.NotFound;
        return OnMapSync(p, () => Ach.Remove(p, achievementId) ? ApiResult.Success : ResultCode.Unavailable);
    }

    ApiResult IAchievementApi.Complete(CallContext ctx, int achievementId)
    {
        if (Denied(ctx, "Achievement.Complete")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (!Ach.Db.Exists(achievementId)) return ResultCode.NotFound;
        return OnMapSync(p, () =>
        {
            // buildin_achievementcomplete
            if (AchievementLog.Of(p).Find(achievementId) is null) Ach.Add(p, achievementId);
            Ach.UpdateAchievement(p, achievementId, true);
            return ApiResult.Success;
        });
    }

    ApiResult<bool> IAchievementApi.Exists(CallContext ctx, int achievementId)
    {
        if (Denied(ctx, "Achievement.Exists")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (!Ach.Db.Exists(achievementId)) return ResultCode.NotFound;
        return OnMapSync(p, () => ApiResult<bool>.Success(AchievementLog.Of(p).Find(achievementId) is { Completed: > 0 }));
    }

    ApiResult<int> IAchievementApi.Info(CallContext ctx, int achievementId, int type)
    {
        if (Denied(ctx, "Achievement.Info")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (!Ach.Db.Exists(achievementId)) return ResultCode.NotFound;
        return OnMapSync(p, () => ApiResult<int>.Success(Ach.CheckProgress(p, achievementId, type)));
    }

    ApiResult IAchievementApi.Update(CallContext ctx, int achievementId, int type, int value)
    {
        if (Denied(ctx, "Achievement.Update")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (!Ach.Db.Exists(achievementId)) return ResultCode.NotFound;
        return OnMapSync(p, () =>
        {
            // buildin_achievementupdate
            var log = AchievementLog.Of(p);
            if (log.Find(achievementId) is null) Ach.Add(p, achievementId);
            if (log.Find(achievementId) is not { } e) return ResultCode.Unavailable;
            if (type is >= AchieveInfo.Count1 and <= AchieveInfo.Count10) e.Count[type - 1] = value;
            else if (type is AchieveInfo.Complete or AchieveInfo.CompleteDate) e.Completed = value;
            else if (type == AchieveInfo.GotReward) e.Rewarded = value;
            else return ResultCode.InvalidArgument;
            log.Dirty = true;
            Ach.UpdateAchievement(p, achievementId, false);
            return ApiResult.Success;
        });
    }

    ApiResult<AchievementSummary> IAchievementApi.Get(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Achievement.Get")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return OnMapSync(p, () =>
        {
            var log = AchievementLog.Of(p);
            var (left, right) = Ach.Level(p, false);
            var list = log.Entries.Select(e => new AchievementProgress(e.Id, e.Count.ToArray(), e.Completed, e.Rewarded, e.Score)).ToList();
            return ApiResult<AchievementSummary>.Success(new AchievementSummary(log.Level, log.TotalScore, left, right, list, log.Titles.ToList(), p.Character.TitleId));
        });
    }
}
