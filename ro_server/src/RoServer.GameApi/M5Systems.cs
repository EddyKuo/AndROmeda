// Operation groups of the smaller M5 systems (PRD §5.4, §7 M5): achievements and titles, the cash shop
// points, the bank, clans, and marriage and adoption. Interfaces and values only; RoServer.Core implements
// them (Core/Achievements, Core/Economy, Core/Social). All of them act on ctx.Subject unless an id is given.
namespace RoServer.GameApi;

/// <summary>
/// One achievement of a player as rathena keeps it (struct achievement): Counts are the ten objective counters,
/// CompletedAt and RewardedAt are Unix times (0 = not yet).
/// </summary>
public sealed record AchievementProgress(int Id, IReadOnlyList<int> Counts, long CompletedAt, long RewardedAt, int Score)
{
    public bool Completed => CompletedAt > 0;
    public bool Rewarded => RewardedAt > 0;
}

/// <summary>Achievement level and score as the client shows them (achievement_level).</summary>
public sealed record AchievementSummary(int Level, int TotalScore, int LevelPoints, int LevelPointsNeeded,
    IReadOnlyList<AchievementProgress> Achievements, IReadOnlyList<int> Titles, int TitleId);

/// <summary>Achievements (rathena achievementadd, achievementremove, achievementcomplete, achievementexists, achievementinfo, achievementupdate).</summary>
public interface IAchievementApi
{
    /// <summary>achievement_add: NotFound for an id not in achievement_db, Unavailable when the player already has it.</summary>
    ApiResult Add(CallContext ctx, int achievementId);
    /// <summary>achievement_remove: NotFound for an unknown id, Unavailable when the player does not have it.</summary>
    ApiResult Remove(CallContext ctx, int achievementId);
    /// <summary>achievementcomplete: adds the achievement when missing and completes it, ignoring its requirements.</summary>
    ApiResult Complete(CallContext ctx, int achievementId);
    /// <summary>achievementexists: true when the player completed it. NotFound for an unknown id.</summary>
    ApiResult<bool> Exists(CallContext ctx, int achievementId);
    /// <summary>
    /// achievement_check_progress: type is ACHIEVEINFO_* (1-10 counters, 11 complete, 12 complete date, 13 got reward,
    /// 14 level, 15 score). The value is -1 when the player does not have the achievement, -2 for an unknown type.
    /// </summary>
    ApiResult<int> Info(CallContext ctx, int achievementId, int type);
    /// <summary>achievementupdate: sets a counter, the complete date or the reward date. InvalidArgument for another type.</summary>
    ApiResult Update(CallContext ctx, int achievementId, int type, int value);
    /// <summary>Everything the achievement window shows. NotFound when the character is offline.</summary>
    ApiResult<AchievementSummary> Get(CallContext ctx, int charId);
}

/// <summary>Cash and Kafra points (#CASHPOINTS, #KAFRAPOINTS).</summary>
public sealed record CashPoints(int Cash, int Kafra);

/// <summary>The cash shop and its points (cashshop.cpp, pc_getcash, pc_paycash).</summary>
public interface ICashShopApi
{
    ApiResult<CashPoints> GetPoints(CallContext ctx);
    /// <summary>
    /// pc_getcash for positive amounts (capped at MAX_CASHPOINT), pc_paycash for negative ones (NotEnoughZeny when the
    /// points are short; nothing is taken). InvalidArgument when both are 0. Value = points afterwards.
    /// </summary>
    ApiResult<CashPoints> AddPoints(CallContext ctx, int cash, int kafra);
    /// <summary>
    /// cashshop_buylist for the subject: Value is the CASHSHOP_RESULT_* code (0 success). Ok only when everything was
    /// bought and written; the points are taken and the items given in one database write.
    /// </summary>
    ApiResult<int> Buy(CallContext ctx, IReadOnlyList<CashShopPurchase> items, int kafraPoints);
}

/// <summary>One line of a cash shop purchase: Tab is CASHSHOP_TAB_* (0 New .. 8 Sale).</summary>
public sealed record CashShopPurchase(int ItemId, int Amount, int Tab);

/// <summary>The zeny bank (pc_bank_deposit, pc_bank_withdraw; bank_vault per account).</summary>
public interface IBankApi
{
    ApiResult<long> Balance(CallContext ctx);
    /// <summary>Value is e_BANKING_DEPOSIT_ACK (0 success, 1 error, 2 not enough zeny, 3 overflow). Zeny and vault are written together.</summary>
    ApiResult<int> Deposit(CallContext ctx, int zeny);
    /// <summary>Value is e_BANKING_WITHDRAW_ACK (0 success, 1 not enough money, 2 error).</summary>
    ApiResult<int> Withdraw(CallContext ctx, int zeny);
}

/// <summary>
/// Cash points, the cash shop and the bank as one group (IGameApi.Economy, since 0.45; PRD §5.4 Economy). The
/// operations keep the permission names of the interface that declares them (CashShop.Buy, Bank.Deposit).
/// IGameApi.CashShop and Bank are obsolete aliases of this group, removed in 1.0.
/// </summary>
public interface IEconomyApi : ICashShopApi, IBankApi
{
}

/// <summary>A clan (table clan): ally and antagonist names come from clan_alliance.</summary>
public sealed record ClanInfo(int Id, string Name, string Master, string Map, int MaxMember, int Online,
    IReadOnlyList<string> Allies, IReadOnlyList<string> Antagonists);

/// <summary>Clans (clan.cpp; rathena clan_join, clan_leave).</summary>
public interface IClanApi
{
    /// <summary>ClanInfo by id; NotFound for an unknown clan.</summary>
    ApiResult<ClanInfo> Get(CallContext ctx, int clanId);
    /// <summary>The subject's clan id, 0 for none.</summary>
    ApiResult<int> Of(CallContext ctx);
    /// <summary>clan_member_join: NotFound for an unknown clan, Unavailable when the subject is already in one.</summary>
    ApiResult Join(CallContext ctx, int clanId);
    /// <summary>clan_member_leave: Unavailable when the subject is in no clan.</summary>
    ApiResult Leave(CallContext ctx);
}

/// <summary>Partner, parents and child of a character (char partner_id, father, mother, child; 0 = none).</summary>
public sealed record FamilyInfo(int PartnerId, int FatherId, int MotherId, int ChildId, bool PartnerOnline);

/// <summary>Marriage and adoption (pc_marriage, pc_divorce, pc_try_adopt, pc_adoption, clif_wedding_effect).</summary>
public interface IFamilyApi
{
    ApiResult<FamilyInfo> Get(CallContext ctx);
    /// <summary>pc_marriage between the subject and the online character partnerName: Unavailable when either is married or a baby.</summary>
    ApiResult Marry(CallContext ctx, string partnerName);
    /// <summary>pc_divorce: Unavailable when the subject is not married. An offline partner is divorced in the database.</summary>
    ValueTask<ApiResult> Divorce(CallContext ctx);
    /// <summary>clif_wedding_effect around a unit (a player's account id or an NPC; 0 = the subject).</summary>
    ApiResult WeddingEffect(CallContext ctx, int unitId);
    /// <summary>
    /// The adopt script command: checks pc_try_adopt for parent, the parent's partner and baby (character ids) and, when
    /// allowed, asks the baby (ZC_REQ_BABY). Value is the adopt_responses code (0 = asked).
    /// </summary>
    ApiResult<int> Adopt(CallContext ctx, int parentCharId, int babyCharId);
}
