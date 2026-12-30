// Core's implementation of the Game API (PRD §5): a thin facade over one *ApiService per IGameApi group. Every operation
// checks the caller's permission (P8) and runs on the subject's map queue (P3); values handed back are immutable
// copies (P1). The services share the world, the random source, the dialog sessions and the event bus held here
// (ApiServiceBase); the facade itself has no game rules. Until Wave 4 this was the 35-file partial class GameApiImpl
// (docs/9-archive/91-plans/918-code-review-and-refactor-plan.md axis B item 5).
using System.Collections.Concurrent;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Api;

public sealed class GameApiFacade : IGameApi
{
    private readonly DialogApiService _dialog;
    private readonly PlayerApiService _player;
    private readonly MovementApiService _movement;
    private readonly InventoryApiService _inventory;
    private readonly AdminApiService _admin;
    private readonly MonsterApiService _monster;
    private readonly WorldApiService _worldApi;
    private readonly StatusApiService _status;
    private readonly SkillApiService _skill;
    private readonly NpcApiService _npc;
    private readonly BroadcastApiService _broadcast;
    private readonly AchievementApiService _achievement;
    private readonly EconomyApiService _economy;
    private readonly ClanApiService _clan;
    private readonly FamilyApiService _family;
    private readonly QuestApiService _quest;
    private readonly InstanceApiService _instance;
    private readonly PetApiService _pet;
    private readonly ItemUiApiService _itemUi;
    private readonly GuildApiService _guild;
    private readonly CastleApiService _castle;
    private readonly HomunculusApiService _homunculus;
    private readonly MercenaryApiService _mercenary;
    private readonly SocialApiService _social;
    private readonly MarketApiService _market;
    private readonly VariablesApiService _variables;
    private readonly UnitApiService _unit;
    private readonly DuelApiService _duel;
    private readonly BattlegroundApiService _battleground;
    private readonly WaitingRoomApiService _waitingRoom;

    public GameApiFacade(GameWorld world, IDialogOutput dialogOutput, IRandom? random = null)
    {
        GameWorld = world;
        Random = random ?? new SeededRandom(Environment.TickCount);
        Dialogs = new DialogSessions(dialogOutput, () => world.Clock.NowMs, (charId, dueMs, job) => AtPlayer(world, charId, dueMs, job));
        _dialog = new(this);
        _player = new(this);
        _movement = new(this);
        _inventory = new(this);
        _admin = new(this);
        _monster = new(this);
        _worldApi = new(this);
        _status = new(this);
        _skill = new(this);
        _npc = new(this);
        _broadcast = new(this);
        _achievement = new(this);
        _economy = new(this);
        _clan = new(this);
        _family = new(this);
        _quest = new(this);
        _instance = new(this);
        _pet = new(this);
        _itemUi = new(this);
        _guild = new(this);
        _castle = new(this);
        _homunculus = new(this);
        _mercenary = new(this);
        _social = new(this);
        _market = new(this);
        _variables = new(this);
        _unit = new(this);
        _duel = new(this);
        _battleground = new(this);
        _waitingRoom = new(this);
        world.RaiseEvent = e => Bus.Publish(e); // events raised by map code (PRD §5.5)
        world.CloseNpc = CloseNpc;
        _instance.InitInstances(); // instance maps copy and drop the map flags of the flag table
    }

    /// <summary>
    /// pc_close_npc (pc.cpp:9726-9766): the dialog session ends (a waiting step gets SessionClosed) and the script host
    /// drops the character's script (sd->st freed, sd->npc_id = 0), and the shop windows are closed on the server's side.
    /// closeButton sends ZC_CLOSE_DIALOG (flag 1). Call on the character's map actor.
    /// </summary>
    public void CloseNpc(int charId, CancelReason reason, bool closeButton)
    {
        Dialogs.Cancel(charId, reason, clear: closeButton, code: ResultCode.SessionClosed);
        GameWorld.NpcScripts?.Close(charId);
        if (GameWorld.OnlineByChar(charId) is { } p) Core.Economy.NpcShops.CloseWindows(p.Map ?? p.PendingMap, p);
    }

    /// <summary>
    /// clif_parse_LoadEndAck of every entry but the login ("abort currently running script", clif.cpp:11002-11011,
    /// commit 1c33058, GPL-3.0): npc_event_dequeue frees the script the player still has. The client has closed the window
    /// at the map change, so no answer would ever come, and the player could neither walk nor cast (a portal that a dialog
    /// enables under the player's feet: npc/re/instances/HazyForest.txt F_Mora_Mist). Only a dialog that waits for the
    /// player is ended here; one that sleeps goes on (deliberate difference). Call on the character's map actor.
    /// </summary>
    public void LoadEnd(int charId)
    {
        if (Dialogs.Current(charId) is not { Step: not (DialogStep.Running or DialogStep.Sleeping or DialogStep.Closed) }) return;
        Dialogs.Cancel(charId, CancelReason.Warped, clear: false, code: ResultCode.SessionClosed);
        GameWorld.NpcScripts?.Close(charId);
    }

    /// <summary>
    /// A dialog timer (the idle timeout check): a timer on the map actor of the character at dueMs on the world clock;
    /// when it fires on a map the character has left, the job goes to the character's map now. Dropped when offline.
    /// </summary>
    private static void AtPlayer(GameWorld world, int charId, long dueMs, Action job)
    {
        if (world.OnlineByChar(charId) is not { } p || (p.Map ?? p.PendingMap) is not { } map) return;
        void Fire()
        {
            if (world.OnlineByChar(charId) is not { } now || (now.Map ?? now.PendingMap) is not { } at) return;
            if (at.Actor.IsCurrent) job();
            else at.Actor.Post(job);
        }
        if (map.Actor.IsCurrent) map.Actor.AddTimer(dueMs, _ => Fire());
        else map.Actor.Post(() => map.Actor.AddTimer(dueMs, _ => Fire()));
    }

    internal GameWorld GameWorld { get; }
    internal IRandom Random { get; }

    /// <summary>
    /// bg_monster ids handed out before their posted spawn ran, with the map it was posted to (Battleground.Monster
    /// writes it, Unit.SetMobData reads it). One table for the whole API, as it was one field of GameApiImpl.
    /// </summary>
    internal ConcurrentDictionary<int, MapInstance> PendingSpawns { get; } = new();

    public EventBus Bus { get; } = new();
    public DialogSessions Dialogs { get; }

    public IDialogApi Dialog => _dialog;
    public IPlayerApi Player => _player;
    public IMovementApi Movement => _movement;
    public IInventoryApi Inventory => _inventory;
    public IAdminApi Admin => _admin;
    public IMonsterApi Monster => _monster;
    public IWorldApi World => _worldApi;
    public IStatusApi Status => _status;
    public ISkillApi Skill => _skill;
    public INpcApi Npc => _npc;
    public IBroadcastApi Broadcast => _broadcast;
    public IGameEvents Events => Bus;
    public IAchievementApi Achievement => _achievement;
    public IEconomyApi Economy => _economy;
    public IClanApi Clan => _clan;
    public IFamilyApi Family => _family;
    public IQuestApi Quest => _quest;
    public IStorageApi Storage => _inventory;
    public IInstanceApi Instance => _instance;
    public IPetApi Pet => _pet;
    public IItemUiApi ItemUi => _itemUi;
    public IGuildApi Guild => _guild;
    public ICastleApi Castle => _castle;
    public IHomunculusApi Homunculus => _homunculus;
    public IMercenaryApi Mercenary => _mercenary;
    public ISocialApi Social => _social;
    public IMarketApi Market => _market;
    public IVariablesApi Variables => _variables;
    public IUnitApi Unit => _unit;
    public IDuelApi Duel => _duel;
    public IBattlegroundApi Battleground => _battleground;
    public IWaitingRoomApi WaitingRoom => _waitingRoom;

    /// <summary>Runs the text as a GM command for the character (atcommand / charcommand); set by the host.</summary>
    public Func<Caller, int, string, Task<bool>>? AtCommandRunner
    {
        get => _unit.AtCommandRunner;
        set => _unit.AtCommandRunner = value;
    }

    /// <summary>The answer to an adoption request (CZ_JOIN_BABY); see FamilyApiService.AdoptReply.</summary>
    public bool AdoptReply(Units.Player baby, int fatherAid, int motherAid, bool accepted) =>
        _family.AdoptReply(baby, fatherAid, motherAid, accepted);

    /// <summary>pc_job_can_entermap; see WorldApiService.JobCanEnterMap.</summary>
    public static bool JobCanEnterMap(GameWorld world, string map, int jobId, int groupLevel) =>
        WorldApiService.JobCanEnterMap(world, map, jobId, groupLevel);

    /// <summary>The player as a PlayerInfo. groups gives GroupLevel and GroupName (pc_get_group_level, group-&gt;name); without
    /// it the level is the group id and the name empty (an empty GameData in unit tests reads the same way).</summary>
    public static PlayerInfo Snapshot(Units.Player p, Data.PlayerGroupDb? groups = null)
    {
        var c = p.Character;
        return new PlayerInfo(c.CharId, p.AccountId, c.Name, c.Class, c.BaseLevel, c.JobLevel, c.BaseExp, c.JobExp,
            c.Zeny, c.Hp, c.MaxHp, c.Sp, c.MaxSp,
            new MapPosition((p.Map ?? p.PendingMap)?.Name ?? c.LastMap, p.X, p.Y),
            new MapPosition(c.SaveMap, c.SaveX, c.SaveY), p.GroupId,
            groups?.Level(p.GroupId) ?? p.GroupId, groups?.Get(p.GroupId)?.Name ?? "", Battle.Pvp.IsInvisible(p));
    }
}
