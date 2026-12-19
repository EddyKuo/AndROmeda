// What every *ApiService of the Game API shares (PRD §5): the world, the random source, the dialog sessions and event
// bus of the facade, the permission check (P8) and the helpers that run work on a player's or a map's queue (P3).
// The helpers moved here unchanged from the GameApiImpl partial files when that class was split into one service per
// IGameApi group (Wave 4, docs/9-archive/91-plans/918-code-review-and-refactor-plan.md). The group properties make a call from one
// group into another (Player.Get, Monster.Find, ...) bind to the same implementation it reached inside GameApiImpl.
using System.Collections.Concurrent;
using RoServer.Core.Achievements;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Economy;
using RoServer.Core.Items;
using RoServer.Core.Primitives;
using RoServer.Core.Quests;
using RoServer.Core.Social;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;
using NpcUnit = RoServer.Core.Units.Npc;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Api;

internal abstract class ApiServiceBase
{
    protected ApiServiceBase(GameApiFacade api)
    {
        Api = api;
        _world = api.GameWorld;
        _random = api.Random;
    }

    protected GameApiFacade Api { get; }
    protected readonly GameWorld _world;
    protected readonly IRandom _random;
    protected DialogSessions Dialogs => Api.Dialogs;
    protected EventBus Bus => Api.Bus;
    protected IGameEvents Events => Api.Bus;

    // The groups, as GameApiImpl exposed them to its own partial files.
    protected IDialogApi Dialog => Api.Dialog;
    protected IPlayerApi Player => Api.Player;
    protected IMovementApi Movement => Api.Movement;
    protected IInventoryApi Inventory => Api.Inventory;
    protected IAdminApi Admin => Api.Admin;
    protected IMonsterApi Monster => Api.Monster;
    protected IWorldApi World => Api.World;
    protected IStatusApi Status => Api.Status;
    protected ISkillApi Skill => Api.Skill;
    protected INpcApi Npc => Api.Npc;
    protected IBroadcastApi Broadcast => Api.Broadcast;
    protected IAchievementApi Achievement => Api.Achievement;
    protected ICashShopApi CashShop => Api.Economy;
    protected IBankApi Bank => Api.Economy;
    protected IClanApi Clan => Api.Clan;
    protected IFamilyApi Family => Api.Family;
    protected IQuestApi Quest => Api.Quest;
    protected IStorageApi Storage => Api.Storage;
    protected IInstanceApi Instance => Api.Instance;
    protected IPetApi Pet => Api.Pet;
    protected IItemUiApi ItemUi => Api.ItemUi;
    protected IGuildApi Guild => Api.Guild;
    protected ICastleApi Castle => Api.Castle;
    protected IHomunculusApi Homunculus => Api.Homunculus;
    protected IMercenaryApi Mercenary => Api.Mercenary;
    protected IPartyApi Party => Api.Social;
    protected IFriendApi Friend => Api.Social;
    protected IMarketApi Market => Api.Market;
    protected IVariablesApi Variables => Api.Variables;
    protected IUnitApi Unit => Api.Unit;
    protected IDuelApi Duel => Api.Duel;
    protected IBattlegroundApi Battleground => Api.Battleground;
    protected IWaitingRoomApi WaitingRoom => Api.WaitingRoom;

    /// <summary>
    /// clif_displaymessage(fd, text) of an @command run by a GM in chat: the line goes to the GM's own character (the fd
    /// that typed it, also for a #command on someone else), in the middle of the command where rAthena sends it. Null for
    /// no text or a caller without a character online (MCP, scripts): GmCommands then returns the line at the end.
    /// </summary>
    protected Action? CallerNotice(CallContext ctx, string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        // clif_displaymessage(sd->fd): the GM's own character, or the player a script runs atcommand for (atcommand_sub,
        // script.cpp:15739-15744; a script without one uses dummy_sd, whose fd sends nothing)
        var to = ctx.Caller.Kind switch
        {
            CallerKind.Gm => _world.OnlineByAccount(ctx.Caller.AccountId),
            CallerKind.Plugin when ctx.Caller.AccountId != 0 => _world.OnlineByAccount(ctx.Caller.AccountId), // a plugin command's GM (0.55)
            // a script's "#command <name>": the attached player (its account rides on the caller), not the named one
            CallerKind.NpcScript when ctx.Caller.AccountId != 0 => _world.OnlineByAccount(ctx.Caller.AccountId),
            CallerKind.NpcScript when ctx.Subject != 0 => _world.OnlineByChar(ctx.Subject),
            _ => null,
        };
        if (to is null) return null;
        return () => to.Send(new ZcNotifyPlayerchat { Message = System.Text.Encoding.Latin1.GetBytes(text) });
    }

    /// <summary>A GM's call: a GM caller, or a plugin command a GM typed (Caller.Plugin with the GM's account and level, 0.55).</summary>
    protected static bool ByGm(Caller c) => c.Kind == CallerKind.Gm || (c.Kind == CallerKind.Plugin && c.GmLevel > 0);

    /// <summary>Runs job on the map's queue: at once when already there, else as a request nobody waits on.</summary>
    protected static ValueTask<T> OnMapAsync<T>(MapInstance map, Func<T> job) =>
        map.Actor.IsCurrent ? new ValueTask<T>(job()) : new ValueTask<T>(map.Actor.Request(job));

    protected static async ValueTask<ApiResult<T>> Succeed<T>(ValueTask<T> value) => ApiResult<T>.Success(await value.ConfigureAwait(false));

    protected static T OnMapSync<T>(Units.Player p, Func<T> job) => OnMap(p, job).GetAwaiter().GetResult();

    /// <summary>Runs job on a map's queue and waits; inline when already there.</summary>
    protected static T RunOn<T>(MapInstance map, Func<T> job) => map.Actor.IsCurrent ? job() : map.Actor.Ask(job).GetAwaiter().GetResult();

    protected MapInstance? Loaded(string name)
    {
        name = GameWorld.MapName(name);
        return _world.LoadedMaps.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    // ---------------------------------------------------------------- Achievement

    protected AchievementSystem Ach => _world.Achievements;

    protected static T OnMapOf<T>(MapInstance map, Func<T> job) =>
        map.Actor.IsCurrent ? job() : map.Actor.Ask(job).GetAwaiter().GetResult();

    // ---------------------------------------------------------------- Battleground

    /// <summary>ShowWarning / ShowError of the battleground and waiting room commands (Battlegrounds.Warn).</summary>
    protected void Warn(string message) => _world.Battlegrounds.Warn?.Invoke(message);

    /// <summary>mapindex_name2id: "" for an unknown map.</summary>
    protected string MapIndex(string map) => _world.HasMap(map) ? GameWorld.MapName(map) : "";

    /// <summary>
    /// bg_monster ids handed out before their posted spawn ran, with the map it was posted to. A setunitdata right after
    /// bg_monster (Flavius: UMOB_DMGIMMUNE on the crystals) posts its change behind the spawn instead of failing.
    /// </summary>
    protected System.Collections.Concurrent.ConcurrentDictionary<int, MapInstance> _pendingSpawns => Api.PendingSpawns;

    /// <summary>The NPC and its loaded map (the waiting room lives there).</summary>
    protected (Npc Nd, MapInstance Map)? NpcAndMap(int npcId) =>
        _world.Npcs.Get(npcId) is { } nd && _world.Map(nd.MapName) is { } m ? (nd, m) : null;

    protected ApiResult<T> WithSubject<T>(CallContext ctx, string op, Func<Units.Player, ApiResult<T>> job)
    {
        if (Denied(ctx, op)) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMap(p, () => job(p)).GetAwaiter().GetResult();
    }

    protected ApiResult WithSubject(CallContext ctx, string op, Func<Units.Player, ApiResult> job)
    {
        if (Denied(ctx, op)) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMap(p, () => job(p)).GetAwaiter().GetResult();
    }

    protected ConcurrentDictionary<(string Map, int Flag), int> _mapFlags => _world.MapFlags.Values; // World/MapFlags.cs

    /// <summary>
    /// A change on another map's actor: run at once on that actor, posted when called from a different actor (map
    /// actors never wait for each other, review fd9ec6c I1; the result is then Success), else waited for.
    /// </summary>
    protected static ApiResult Apply(MapInstance map, Func<ApiResult> job)
    {
        if (map.Actor.IsCurrent) return job();
        if (MapActor.InAnyActor)
        {
            map.Actor.Post(() => job());
            return ApiResult.Success;
        }
        return map.Actor.Ask(job).GetAwaiter().GetResult();
    }

    /// <summary>
    /// A change on the unit's map: at once on that actor, posted when called from another actor (map actors never wait
    /// for each other, review I1; the value is then <paramref name="posted"/>), else waited for.
    /// </summary>
    protected static ApiResult<T> AskOrPost<T>(MapInstance map, Func<ApiResult<T>> job, T posted)
    {
        if (map.Actor.IsCurrent) return job();
        if (!MayWait(map))
        {
            map.Actor.Post(() => job());
            return ApiResult<T>.Success(posted);
        }
        return map.Actor.Ask(job).GetAwaiter().GetResult();
    }

    /// <summary>
    /// RunOn for a change whose answer the caller can do without: at once on that actor, posted when this thread may not
    /// wait for it (a player's script on another map's actor; review I1, perf48), the value is then
    /// <paramref name="posted"/>, else waited for.
    /// </summary>
    protected static T RunOrPost<T>(MapInstance map, Func<T> job, T posted)
    {
        if (map.Actor.IsCurrent) return job();
        if (!MayWait(map))
        {
            map.Actor.Post(() => job());
            return posted;
        }
        return map.Actor.Ask(job).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Whether this thread may wait for <paramref name="map"/>'s actor: outside any actor, or on the NPC event actor
    /// (MapActor.WaitsOnMaps: no actor waits on it, so its waits cannot close a cycle). Map actors never wait.
    /// </summary>
    protected static bool MayWait(MapInstance map) =>
        !MapActor.InAnyActor || MapActor.Current is { WaitsOnMaps: true } && !map.Actor.WaitsOnMaps;

    protected static bool Denied(CallContext ctx, string op)
    {
        PermissionTrace.Checked(op); // test hook, PermissionSyncTests
        return !Permissions.Allowed(ctx.Caller, op);
    }

    /// <summary>Runs job on the player's map queue; inline when already there.</summary>
    protected static Task<T> OnMap<T>(Units.Player p, Func<T> job)
    {
        var map = p.Map ?? p.PendingMap;
        if (map is null || map.Actor.IsCurrent) return Task.FromResult(job());
        return map.Actor.Ask(job);
    }

    protected Units.Player? Subject(CallContext ctx) => ctx.Subject == 0 ? null : _world.OnlineByChar(ctx.Subject);

    protected PlayerInfo SnapshotOf(Units.Player p) => GameApiFacade.Snapshot(p, _world.Data.Groups);
}
