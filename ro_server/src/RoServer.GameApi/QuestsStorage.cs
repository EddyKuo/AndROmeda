// Operation groups for quests and the account storage (PRD §5.4 Quest, §7 M3-3, M3-4).
// Interfaces and values only; RoServer.Core implements them (Core/Quests, Core/Items/Storage.cs).
// Every operation acts on ctx.Subject.
namespace RoServer.GameApi;

/// <summary>e_quest_state.</summary>
public enum QuestStateValue { Inactive = 0, Active = 1, Complete = 2 }

/// <summary>e_quest_check_type: what State asks (checkquest's second argument).</summary>
public enum QuestCheckType { HaveQuest = 0, PlayTime = 1, Hunting = 2 }

/// <summary>One quest of the log: Time is the expiry as Unix seconds (0 = none), Counts the kill counters.</summary>
public sealed record QuestProgress(int QuestId, QuestStateValue State, long Time, IReadOnlyList<int> Counts);

/// <summary>Quests (rathena setquest, changequest, completequest, erasequest, checkquest, isbegin_quest, showevent).</summary>
public interface IQuestApi
{
    /// <summary>quest_add: NotFound for a quest not in quest_db, Unavailable when the player already has it.</summary>
    ApiResult Set(CallContext ctx, int questId);
    /// <summary>quest_change: replaces a quest not yet complete. NotFound / Unavailable like Set and when fromId is missing or complete.</summary>
    ApiResult Change(CallContext ctx, int fromId, int toId);
    /// <summary>quest_update_status(Q_COMPLETE): NotFound when the player has no such quest that is not yet complete.</summary>
    ApiResult Complete(CallContext ctx, int questId);
    /// <summary>quest_delete: NotFound when the quest is not in the log.</summary>
    ApiResult Erase(CallContext ctx, int questId);
    /// <summary>
    /// quest_check: -1 when the quest is not in the log; HaveQuest = 1 active (or inactive), 2 complete;
    /// PlayTime = 2 time is up, 1 complete, 0 otherwise; Hunting = 2 every target killed, 1 time is up, 0 otherwise.
    /// </summary>
    ApiResult<int> State(CallContext ctx, int questId, QuestCheckType type);
    /// <summary>clif_quest_show_event: shows an icon over the calling NPC for the subject only. NotFound without an NPC.</summary>
    ApiResult ShowEvent(CallContext ctx, int icon, int color);
    /// <summary>
    /// questinfo: adds a quest icon to the calling NPC, shown to players for whom condition (script text, null for none) is
    /// true. An icon out of range becomes QTYPE_NONE (9999) and a colour out of range QMARK_NONE. NotFound without an NPC
    /// on a map.
    /// </summary>
    ApiResult Info(CallContext ctx, int icon, int color, string? condition);
    /// <summary>questinfo_refresh: pc_show_questinfo for the subject.</summary>
    ApiResult Refresh(CallContext ctx);
    /// <summary>The whole quest log of an online character. NotFound when offline.</summary>
    ApiResult<IReadOnlyList<QuestProgress>> Get(CallContext ctx, int charId);
    /// <summary>quest_search: whether quest_db has the quest (the GM quest commands check it first). Needs no subject. 0.30</summary>
    ApiResult<bool> Exists(CallContext ctx, int questId);
    /// <summary>
    /// Test tooling, not in rAthena (server MCP quest_progress, for the NPC coverage crawler; System and MCP admin only):
    /// puts the quest in the subject's log in state (adding it when missing); hunted sets every hunting counter to its
    /// target count (checkquest HUNTING 2), expired moves the time limit into the past (checkquest PLAYTIME 2).
    /// NotFound for a quest not in quest_db. 0.30
    /// </summary>
    ApiResult SetProgress(CallContext ctx, int questId, QuestStateValue state, bool hunted, bool expired);
}

/// <summary>The account storage (rathena openstorage, @storage).</summary>
public interface IStorageApi
{
    /// <summary>
    /// storage_storageopen: Unavailable when it is open already or the player's group may not give items.
    /// atCommand adds ACMD_FUNC(storage)'s checks first: Cancelled while the player talks to an NPC, vends, has a
    /// buying store, trades or has the storage open.
    /// </summary>
    ApiResult Open(CallContext ctx, bool atCommand = false);
    /// <summary>Items in the subject's account storage (inspection; the storage need not be open).</summary>
    ApiResult<IReadOnlyList<InventoryEntry>> Items(CallContext ctx, int charId);
}
