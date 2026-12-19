// Events (§5.5): delivered on the map queue that raised them, once per
// subscriber, in order; a subscriber that throws does not stop the others.
using System.Text.Json.Serialization;

namespace RoServer.GameApi;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(PlayerLogin), "Player.Login")]
[JsonDerivedType(typeof(PlayerLogout), "Player.Logout")]
[JsonDerivedType(typeof(PlayerMapLoaded), "Player.MapLoaded")]
[JsonDerivedType(typeof(PlayerDied), "Player.Died")]
[JsonDerivedType(typeof(PlayerKilledPlayer), "Player.KilledPlayer")]
[JsonDerivedType(typeof(PlayerKilledMonster), "Player.KilledMonster")]
[JsonDerivedType(typeof(PlayerBaseLevelUp), "Player.BaseLevelUp")]
[JsonDerivedType(typeof(PlayerJobLevelUp), "Player.JobLevelUp")]
[JsonDerivedType(typeof(PlayerIdentifiedItem), "Player.IdentifiedItem")]
[JsonDerivedType(typeof(MonsterEventDied), "Monster.Died")]
[JsonDerivedType(typeof(UnitWalkDone), "Unit.WalkDone")]
[JsonDerivedType(typeof(PlayerNpcEvent), "Player.NpcEvent")]
[JsonDerivedType(typeof(BattlegroundQueueStarted), "Battleground.QueueStarted")]
// Every sealed subclass needs a line above (MCP wait_event serialises events as GameEvent): the GameApi test
// SerializationTests.EveryGameEventSubclassIsADerivedType fails when one is missing.
public abstract record GameEvent
{
    /// <summary>Increasing number so a reconnecting subscriber can catch up (§5.10).</summary>
    public long Seq { get; init; }
}

/// <summary>OnPCLoginEvent.</summary>
public sealed record PlayerLogin(int CharId, int AccountId, string Name) : GameEvent;
/// <summary>OnPCLogoutEvent.</summary>
public sealed record PlayerLogout(int CharId, int AccountId, string Name) : GameEvent;
/// <summary>OnPCLoadMapEvent.</summary>
public sealed record PlayerMapLoaded(int CharId, string Map, int X, int Y) : GameEvent;
/// <summary>OnPCDieEvent. KillerId is the unit id of the killer (account id for players), 0 for none.</summary>
public sealed record PlayerDied(int CharId, string Map, int X, int Y, int KillerId) : GameEvent;
/// <summary>OnPCKillEvent: CharId killed VictimCharId.</summary>
public sealed record PlayerKilledPlayer(int CharId, int VictimCharId) : GameEvent;
/// <summary>OnNPCKillEvent: raised for the player with loot priority (rathena first_sd), with the monster's mob id and unit id.</summary>
public sealed record PlayerKilledMonster(int CharId, int MobId, int MonsterUnitId, string Map) : GameEvent;
/// <summary>OnPCBaseLvUpEvent: the base level the player reached.</summary>
public sealed record PlayerBaseLevelUp(int CharId, int BaseLevel) : GameEvent;
/// <summary>OnPCJobLvUpEvent: the job level the player reached.</summary>
public sealed record PlayerJobLevelUp(int CharId, int JobLevel) : GameEvent;
/// <summary>OnPCIdentifyEvent: the player appraised the item at this inventory index (rathena skill_identify, skill.cpp:10582-10585;
/// scripts read it as @identify_idx).</summary>
public sealed record PlayerIdentifiedItem(int CharId, int InventoryIndex) : GameEvent;

/// <summary>
/// A monster spawned with an event label died (rathena mob_dead: md->npc_event without state.npc_killmonster). CharId is
/// the player the event runs for (the killer when mob_npc_event_type is 1, else the one with loot priority; 0 runs it
/// without a player, npc_event_do). KillerId is the killing player's account id (0 for none).
/// </summary>
public sealed record MonsterEventDied(string Event, int CharId, int KillerId, int MobId, int MonsterUnitId, string Map) : GameEvent;

/// <summary>
/// A unit forced to walk by unitwalk / unitwalkto with a done event got there (rathena unit_walktoxy_timer:
/// npc_event_do_id(ud->walk_done_event, bl->id)). CharId is the walker when it is a player, else 0.
/// </summary>
public sealed record UnitWalkDone(string Event, int UnitId, int CharId) : GameEvent;

/// <summary>
/// npc_event(sd, "name::label", 0) for a player outside a script: the battleground quit / death / active events
/// (rathena battleground.cpp bg_team_leave, status.cpp status_damage, bg_join_active). CharId 0 runs it without a player
/// (npc_event_do: chat.cpp chat_triggerevent, the waiting room event).
/// </summary>
public sealed record PlayerNpcEvent(string Event, int CharId) : GameEvent;

/// <summary>
/// A battleground queue started its battleground (rathena battleground.cpp bg_queue_start_battleground): the script
/// side sets the map's team id variables (mapreg_setreg team1 / team2 bg_id_var) and runs its start event
/// (npc_event_do bgcallscript).
/// </summary>
public sealed record BattlegroundQueueStarted(string Team1Var, int Team1Id, string Team2Var, int Team2Id, string StartEvent) : GameEvent;

public interface IGameEvents
{
    /// <summary>Calls handler for every event of type T until the returned handle is disposed.</summary>
    IDisposable Subscribe<T>(Action<T> handler) where T : GameEvent;
}
