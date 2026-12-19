// Duels, battlegrounds and NPC waiting rooms (§5.4, M4): the @duel family, the bg_* script commands and the
// waitingroom commands. Values and the interfaces only; RoServer.Core implements them (Core/Battle/Duels.cs,
// Core/Battle/Battlegrounds.cs, Core/Social/ChatRooms.cs, Core/Api/DuelApiService.cs, BattlegroundApiService.cs, WaitingRoomApiService.cs).
namespace RoServer.GameApi;

/// <summary>The duel GM commands (atcommand.cpp ACMD_FUNC duel / invite / leave / accept / reject).</summary>
public enum DuelCommand { Duel, Invite, Leave, Accept, Reject }

/// <summary>Ok = false when the command fails (is_atcommand then adds "%s failed."); Lines go to the player.</summary>
public sealed record DuelReply(bool Ok, IReadOnlyList<string> Lines);

public interface IDuelApi
{
    /// <summary>
    /// Runs a duel command for the subject. message is the text after the command, typed the command as typed (for
    /// msg 435). NoSubject without an online subject.
    /// </summary>
    ApiResult<DuelReply> Command(CallContext ctx, DuelCommand command, string message, string typed);
    /// <summary>sd->duel_group of an online character (0 for none). NotFound when offline.</summary>
    ApiResult<int> DuelOf(CallContext ctx, int charId);
}

/// <summary>battleground_db.yml's entry (bg_info).</summary>
public sealed record BattlegroundInfo(int Id, string Name, int RequiredPlayers, int MaxPlayers, int MinLevel, int MaxLevel,
    IReadOnlyList<string> Maps, int DeserterTime);

/// <summary>waitingroom2bg: the new team and the account ids that joined it ($@arenamembers).</summary>
public sealed record WaitingRoomTeam(int BgId, IReadOnlyList<int> Joined);

public interface IBattlegroundApi
{
    /// <summary>bg_create: map "-" has no respawn point. Value = the team id, 0 for an unknown map.</summary>
    ApiResult<int> Create(CallContext ctx, string map, int x, int y, string quitEvent, string deathEvent);
    /// <summary>
    /// bg_join: the character joins and goes to the map (null: the team's respawn point). Value = false when the team
    /// does not exist, the map is unknown, or the join / warp fails. InvalidArgument when the map has no battleground flag.
    /// NotFound when the character is offline.
    /// </summary>
    ApiResult<bool> Join(CallContext ctx, int bgId, int charId, string? map, int x, int y);
    /// <summary>bg_leave / bg_desert (deserter): nothing when the character is in no team. NotFound when offline.</summary>
    ApiResult Leave(CallContext ctx, int charId, bool deserter);
    /// <summary>bg_destroy.</summary>
    ApiResult Destroy(CallContext ctx, int bgId);
    /// <summary>bg_warp: every member to the map. NotFound for an unknown map.</summary>
    ApiResult Warp(CallContext ctx, int bgId, string map, int x, int y);
    /// <summary>bg_team_setxy: the team's respawn point.</summary>
    ApiResult SetRespawn(CallContext ctx, int bgId, int x, int y);
    /// <summary>bg_monster (mob_spawn_bg): Value = the unit id, 0 when not spawned (unknown map, monster or cell).</summary>
    ApiResult<int> SpawnMonster(CallContext ctx, int bgId, string map, int x, int y, string name, int mobId, string eventLabel);
    /// <summary>bg_monster_set_team: the monster changes team and forgets its target. Nothing for an unknown unit.</summary>
    ApiResult SetMonsterTeam(CallContext ctx, int unitId, int bgId);
    /// <summary>bg_getareausers: Value = 0 for an unknown team or map.</summary>
    ApiResult<int> AreaUsers(CallContext ctx, int bgId, string map, int x0, int y0, int x1, int y1);
    /// <summary>bg_updatescore: the map's camp points, sent to everyone on it. NotFound for an unknown map.</summary>
    ApiResult UpdateScore(CallContext ctx, string map, int lion, int eagle);
    /// <summary>bg_get_data: the members' account ids. NotFound when the team does not exist.</summary>
    ApiResult<IReadOnlyList<int>> Members(CallContext ctx, int bgId);
    /// <summary>bg_reserve / bg_unbook: Value = false when no battleground uses the map.</summary>
    ApiResult<bool> Reserve(CallContext ctx, string map, bool reserve, bool ended);
    /// <summary>bg_info. NotFound for an unknown name.</summary>
    ApiResult<BattlegroundInfo> Info(CallContext ctx, string name);
    /// <summary>getcharid(4): the character's team, 0 for none. NotFound when offline.</summary>
    ApiResult<int> TeamOf(CallContext ctx, int charId);
    /// <summary>
    /// waitingroom2bg: a team for the users of the NPC's waiting room. Value.BgId = 0 when the NPC has no room, the map is
    /// unknown or no team was made.
    /// </summary>
    ApiResult<WaitingRoomTeam> FromWaitingRoom(CallContext ctx, int npcId, string map, int x, int y, string quitEvent, string deathEvent);
    /// <summary>
    /// waitingroom2bg_single: the first user of the NPC's waiting room joins and goes to the map (null: the respawn point).
    /// Value = false as for Join; InvalidArgument when the map has no battleground flag.
    /// </summary>
    ApiResult<bool> JoinFirstWaiting(CallContext ctx, int bgId, int npcId, string? map, int x, int y);
}

/// <summary>getwaitingroomstate: users, limit, trigger (with bit 0x80 when disabled), title, password, event.</summary>
public sealed record WaitingRoomState(int Users, int Limit, int Trigger, byte[] Title, byte[] Password, string Event);

public interface IWaitingRoomApi
{
    /// <summary>
    /// waitingroom (chat_createnpcchat): the NPC's waiting room. InvalidArgument when the NPC already has one or zeny /
    /// level are over the limit (rathena prints an error); NotFound for an unknown NPC.
    /// </summary>
    ApiResult Create(CallContext ctx, int npcId, byte[] title, int limit, string eventLabel, int trigger, int zeny, int minLevel, int maxLevel);
    /// <summary>delwaitingroom. NotFound when the NPC has no room.</summary>
    ApiResult Delete(CallContext ctx, int npcId);
    /// <summary>waitingroomkick: the user with that name leaves as kicked.</summary>
    ApiResult Kick(CallContext ctx, int npcId, byte[] name);
    /// <summary>kickwaitingroomall.</summary>
    ApiResult KickAll(CallContext ctx, int npcId);
    /// <summary>getwaitingroomusers: the users' account ids. NotFound when the NPC has no room.</summary>
    ApiResult<IReadOnlyList<int>> Users(CallContext ctx, int npcId);
    /// <summary>enablewaitingroomevent / disablewaitingroomevent.</summary>
    ApiResult SetEvent(CallContext ctx, int npcId, bool enabled);
    /// <summary>getwaitingroomstate. NotFound when the NPC has no room.</summary>
    ApiResult<WaitingRoomState> State(CallContext ctx, int npcId);
    /// <summary>
    /// warpwaitingpc: up to count users (null: the trigger) leave the room, pay its fee and go to the map ("Random",
    /// "SavePoint" or a map name). Value = their account ids in order. NotFound when the NPC has no room.
    /// </summary>
    ApiResult<IReadOnlyList<int>> WarpUsers(CallContext ctx, int npcId, string map, int x, int y, int? count);
}
