// Guild group (§5.4 Social, M4): reading guilds and the script commands that act on them.
// Values and the interface only; RoServer.Core implements them (Core/Social/GuildService*.cs,
// Core/Api/GuildApiService.cs).
namespace RoServer.GameApi;

/// <summary>A guild as the map side knows it (rathena mmo_guild, the parts scripts and tools read).</summary>
public sealed record GuildInfo(int GuildId, string Name, string Master, int MasterCharId, int Level, int Members, int MaxMembers,
    int OnlineMembers, int AverageLevel, long Exp, long NextExp, int SkillPoints, int EmblemId, string NoticeSubject, string Notice);

/// <summary>One member of a guild (guild_member).</summary>
public sealed record GuildMemberSummary(int AccountId, int CharId, string Name, int Position, string PositionName, bool Online,
    int Level, int Class, long Exp);

public interface IGuildApi
{
    /// <summary>guild_search: the guild by id. NotFound when the server does not hold it (no member logged in since start).</summary>
    ApiResult<GuildInfo> Get(CallContext ctx, int guildId);
    /// <summary>guild_searchname: the id of the guild with this exact name. NotFound otherwise.</summary>
    ApiResult<int> Find(CallContext ctx, string name);
    /// <summary>status.guild_id of an online character (getcharid(2)); 0 when not in a guild. NotFound when offline.</summary>
    ApiResult<int> IdOf(CallContext ctx, int charId);
    /// <summary>The members in slot order (the master first). NotFound for an unknown guild.</summary>
    ApiResult<IReadOnlyList<GuildMemberSummary>> Members(CallContext ctx, int guildId);
    /// <summary>guild_checkskill: the guild's level of a GD_* skill (0 for other ids). NotFound for an unknown guild.</summary>
    ApiResult<int> SkillLevel(CallContext ctx, int guildId, int skillId);
    /// <summary>
    /// guildskill: guild_skillup for the subject <paramref name="times"/> times (each needs a skill point, the subject must
    /// be the guild master). Value = levels actually gained. NoSubject without an online subject.
    /// </summary>
    ApiResult<int> SkillUp(CallContext ctx, int skillId, int times);
    /// <summary>
    /// @guildlevelup (0.36): changes the subject's guild level by <paramref name="levels"/>, clamped to 1..MAX_GUILDLEVEL;
    /// a rise adds as many skill points. Value = the levels applied (0 when nothing could change). NotFound outside a
    /// guild, NoSubject without an online subject. <paramref name="notice"/> (0.48): a line for the calling GM's own
    /// character (from a script, 0.51: the online subject), sent before the guild update when the level changes, like
    /// ACMD_FUNC(guildlevelup)'s "Guild level changed." ahead of the char server's answer; not sent otherwise.
    /// </summary>
    ApiResult<int> ChangeLevel(CallContext ctx, int levels, string? notice = null);
    /// <summary>
    /// guild_create for the subject (0.41, @guild): the name is cut to 23 bytes and trimmed; false
    /// <paramref name="emperiumCheck"/> skips the Emperium requirement only (one the subject has is still used up, as
    /// ACMD_FUNC(guild) leaves guild_created's check on). Ok when the request went to the char side (the subject then
    /// gets ZC_RESULT_MAKE_GUILD 0, or 2 for a taken name); Unavailable when guild_create refused (empty name,
    /// already in a guild: result 1, no Emperium: result 3). NoSubject without an online subject.
    /// </summary>
    ApiResult Create(CallContext ctx, string name, bool emperiumCheck = true);
    /// <summary>
    /// guild_break for the subject (0.41, @breakguild): Ok when the guild was broken; Unavailable when guild_break
    /// returned 0 (not the master, wrong name, other members left: ZC_ACK_DISORGANIZE_GUILD_RESULT 2, a guildlock map:
    /// msg 228, a guild instance with instance_block_leave on). NotFound outside a guild, NoSubject without an online subject.
    /// </summary>
    ApiResult Break(CallContext ctx, string name);
    /// <summary>
    /// @changegm (0.42, ACMD_FUNC(changegm) after its argument parse): makes the online guild member
    /// <paramref name="memberName"/> the subject's guild master through guild_gm_change. Ok when guild_gm_change was
    /// asked (it may still change nothing: a guild instance with instance_block_leaderchange on, the same master).
    /// Unavailable with Value = the map_msg id of the refusal: 1181 the subject is not the master, 1182 a guildlock or
    /// GvG castle map, 1183 <paramref name="memberName"/> null (the argument did not parse), 1184 the target is not
    /// online or not in the guild; Value 0 when the refusal went to the subject as ZC_MSG (2963 during WoE without
    /// guild_leaderchange_woe, 2964 within guild_leaderchange_delay). NoSubject without an online subject.
    /// </summary>
    ApiResult<int> ChangeGm(CallContext ctx, string? memberName);
    /// <summary>
    /// guild_has_permission: whether the subject's position in its guild has the permission bits
    /// (GUILD_PERM_INVITE 0x1, GUILD_PERM_EXPEL 0x10, GUILD_PERM_STORAGE 0x100). False outside a guild.
    /// </summary>
    ApiResult<bool> HasPermission(CallContext ctx, int permission);
    /// <summary>guildgetexp: guild_getexp, exp (&gt; 0) to the subject's guild in the subject's name. NotFound without a guild.</summary>
    ApiResult GiveExp(CallContext ctx, long exp);
    /// <summary>
    /// guild_npc_request_info: when the server holds the guild, runs the event now (npc_event_doall); otherwise loads
    /// the guild and runs the event once its info has arrived (guild_recv_info, npc_event_do). Event "" only loads it.
    /// </summary>
    ApiResult RequestInfo(CallContext ctx, int guildId, string ev);

    // ---- guild storage (storage.cpp gstorage_*) ----

    /// <summary>
    /// storage_guild_storageopen for the subject. Value = e_guild_storage_flags: 0 opened (or loading, opens when read),
    /// 1 the account storage is open, 2 already open (also by another member), 3 no guild, 4 no GD_GUILD_STORAGE,
    /// 5 no permission. With atCommand, a subject in an NPC dialog, vending, buying store or trade gets Cancelled
    /// (ACMD_FUNC(gstorage)).
    /// </summary>
    ApiResult<int> OpenStorage(CallContext ctx, bool atCommand = false);
    /// <summary>storage_guild_log_read: sends ZC_ACK_GUILDSTORAGE_LOG to the subject. Value = e_guild_storage_log (1 rows, 2 empty, 3 failed).</summary>
    ApiResult<int> StorageLog(CallContext ctx);
    /// <summary>The guild storage's items in slot order. NotFound when the guild's storage was not loaded since start.</summary>
    ApiResult<IReadOnlyList<InventoryEntry>> StorageItems(CallContext ctx, int guildId);
    /// <summary>
    /// getguildalliance: 0 no relation (or an id below 1), 1 allies (or the same guild), 2 antagonists; -2 when guild 1
    /// is unknown, -1 when guild 2 is unknown (those two also fail the script).
    /// </summary>
    ApiResult<int> Alliance(CallContext ctx, int guildId1, int guildId2);
}
