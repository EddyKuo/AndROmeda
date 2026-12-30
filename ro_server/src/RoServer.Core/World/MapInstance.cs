// One map's live state, owned by its MapActor (914-ro-server-plan.md §5.3 rule 2).
// Visibility is rathena's square area of AREA_SIZE cells (battle_config.area_size 14,
// upstream/rathena/conf/battle/client.conf; no CIRCULAR_AREA). Units are kept in rathena's map blocks and found in
// their order (MapInstance.Blocks.cs).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.World;

/// <summary>clif_clearunit vanish types (upstream/rathena/src/map/clif.hpp CLR_*).</summary>
public enum VanishType : byte { OutOfSight = 0, Dead = 1, Retired = 2, Teleport = 3 }

public sealed partial class MapInstance
{
    public const int AreaSize = 14;
    private readonly Dictionary<int, Unit> _units = new();

    public MapInstance(MapCells cells, IGameClock clock)
    {
        Cells = cells;
        Actor = new MapActor(cells.Name, clock);
        InitBlocks();
    }

    public string Name => Cells.Name;
    public MapCells Cells { get; }
    public MapActor Actor { get; }
    public long Now => Actor.Clock.NowMs;
    /// <summary>Game data for combat and rewards; set by GameWorld (tests set it themselves).</summary>
    public GameData? Data { get; set; }
    /// <summary>rnd() for this map's spawns, AI and battle rolls; tests replace it with a seeded one.</summary>
    public IRandom Random { get; set; } = new SeededRandom(Environment.TickCount);
    /// <summary>Raises a Game API event on this map's queue (PRD §5.5); GameWorld points it at the API's event bus.</summary>
    public Action<RoServer.GameApi.GameEvent> RaiseEvent { get; set; } = static _ => { };
    /// <summary>
    /// How many monster event labels went to the NPC event actor from this map (no player to run them for, Combat's
    /// mob_dead part). The kill loops compare it before and after a kill (MonsterApiService.KillInTurn).
    /// </summary>
    public int MonsterEventsWithoutPlayer { get; set; }
    /// <summary>The monsters of spawn lines made on this map, alive or waiting to respawn (Spawner; map actor only).</summary>
    public IReadOnlyList<Mob> LineMobs => LineMobList;
    internal List<Mob> LineMobList { get; } = [];

    /// <summary>The fixed enter / leave steps and the plugin listeners of this map's world (World/UnitMapLifecycle.cs).</summary>
    private UnitMapLifecycle Lifecycle => World?.MapLifecycle ?? UnitMapLifecycle.NoPlugins;

    /// <summary>The monster hard AI timer and whether it stopped for want of players (Units/MobAi.cs).</summary>
    internal MobAi.MobHardAiTimer MobHardAi { get; } = new();

    /// <summary>
    /// Every unit on the map in map_foreachinmap's order (non-monsters block by block, then monsters), copied first like
    /// rathena's bl_list, so the caller may add, remove or move units while going through it.
    /// </summary>
    public IEnumerable<Unit> Units { get { Actor.CheckAccess(); return CollectMap(true, true); } }
    /// <summary>The players on the map, in map_foreachinmap(BL_PC)'s order (a copy).</summary>
    public IEnumerable<Player> Players
    {
        get
        {
            Actor.CheckAccess();
            var into = new List<Player>();
            if (_units.Count == 0) return into;
            foreach (var head in _block)
                for (var u = head; u is not null; u = u.BlockNext)
                    if (u.Listed && u is Player p) into.Add(p);
            return into;
        }
    }
    public Unit? Find(int id) { Actor.CheckAccess(); return _units.GetValueOrDefault(id); }

    /// <summary>The units of this map that have a target: the ones TargetedCount has to look at.</summary>
    private readonly HashSet<Unit> _aiming = [];

    /// <summary>After unit.Target was set, or the unit came to this map with one (Combat.SetTarget, Place).</summary>
    internal void TargetChanged(Unit unit)
    {
        Actor.CheckAccess();
        lock (_aiming)
        {
            if (unit.Target != 0 && unit.Map == this) _aiming.Add(unit);
            else _aiming.Remove(unit);
        }
    }

    /// <summary>
    /// unit_counttargeted: the units on this map whose target is id, at most 255 (unsigned char target_count). Counted afresh:
    /// a kept number was one too high for good whenever a target or an attacker went away in a way nobody had thought of.
    /// From any thread, as the number was: Combat.Side(unit) is.
    /// </summary>
    internal int TargetedCount(int id)
    {
        var n = 0;
        lock (_aiming)
            foreach (var unit in _aiming)
                if (unit.Target == id) n++;
        return Math.Min(n, 255);
    }

    /// <summary>The char ids of Players, kept by Add and Remove (how many players with each id are on the map).</summary>
    private readonly Dictionary<int, int> _pcChars = new();
    /// <summary>Whether a player with this char id is on the map (Players has one), without walking the blocks.</summary>
    internal bool HasPlayerChar(int charId) { Actor.CheckAccess(); return _pcChars.ContainsKey(charId); }

    public static bool InArea(int x0, int y0, int x1, int y1, int range = AreaSize) =>
        Math.Abs(x0 - x1) <= range && Math.Abs(y0 - y1) <= range;

    /// <summary>
    /// The units that see (x, y), but one, in map_foreachinallarea's order (map.cpp:868-894): every unit but monsters
    /// first, then the monsters; each pass walks the blocks of BLOCK_SIZE cells row by row (y, then x) and a block's units
    /// newest first (map_addblock puts a unit at the head of its block's list, map.cpp:442-451). A copy (bl_list).
    /// </summary>
    public IEnumerable<Unit> InSight(int x, int y, Unit? except = null)
    {
        var list = UnitsInRange(x, y, AreaSize);
        if (except is not null) list.Remove(except);
        return list;
    }

    /// <summary>
    /// Sends to every player that sees (x,y), except one (clif AREA / AREA_WOS). When except is a dynamic NPC (an NPC is
    /// never a receiver, so callers pass the NPC whose packet it is), only its owner gets it: clif_send_sub sends nothing
    /// from a dynamic NPC to anyone else (clif.cpp:445-448).
    /// </summary>
    public void SendArea(int x, int y, IPacket packet, Unit? except = null)
    {
        var owner = except is Npc { OwnerCharId: not 0 } dnd ? dnd.OwnerCharId : 0;
        byte[]? encoded = null; // encoded once for every receiver (2026-12-18 load run)
        // clif_send AREA: map_foreachinallarea(clif_send_sub, ..., BL_PC) over the blocks (no copy: sending moves nothing)
        int x0 = Math.Max(x - AreaSize, 0), y0 = Math.Max(y - AreaSize, 0);
        int x1 = Math.Min(x + AreaSize, Cells.Width - 1), y1 = Math.Min(y + AreaSize, Cells.Height - 1);
        for (var by = y0 / Unit.BlockSize; by <= y1 / Unit.BlockSize; by++)
            for (var bx = x0 / Unit.BlockSize; bx <= x1 / Unit.BlockSize; bx++)
                for (var u = _block[bx + by * _bxs]; u is not null; u = u.BlockNext)
                    if (u is Player p && u.Listed && u != except && u.X >= x0 && u.X <= x1 && u.Y >= y0 && u.Y <= y1
                        && p.OnMap && (owner == 0 || p.CharId == owner))
                        p.Send(packet, ref encoded);
    }

    /// <summary>
    /// clif_getareachar_unit leaves the unit out for this viewer: a @hide player (GmHidden) or another character's dynamic
    /// NPC (npc_is_hidden_dynamicnpc, clif.cpp:5047-5050).
    /// </summary>
    public static bool HiddenFrom(Unit unit, Player viewer) => GmHidden(unit) || (unit is Npc nd && nd.HiddenFor(viewer));

    /// <summary>
    /// A player hidden with @hide (OPTION_INVISIBLE): rathena gives it the view JT_INVISIBLE (atcommand.cpp:1148-1149), so
    /// clif_spawn, clif_move, clif_getareachar_unit and clif_outsight leave it out (clif.cpp:1685, 2074, 5039, 5617, 5651).
    /// A player disguised as JT_INVISIBLE has that view too (npc_get_viewdata gives npc_viewdb[0], npc.cpp:898-900, 6328).
    /// </summary>
    public static bool GmHidden(Unit unit) => unit is Player p && ((p.Character.Option & 0x40) != 0 || p.Disguise == Disguise.JtInvisible);

    /// <summary>clif_specialeffect of a small or big monster (EF_BABYBODY2 / EF_GIANTBODY2, md->special_state.size).</summary>
    internal static ZcNotifyEffect2 SizeEffectPacket(Mob md) => new() { Aid = (uint)md.Id, EffectId = (uint)md.SizeEffect };

    /// <summary>Places a unit and shows it to everyone around (map_addblock + clif_spawn / clif_getareachar).</summary>
    public void Add(Unit unit, bool spawned = true)
    {
        Actor.CheckAccess();
        if (!Cells.InBounds(unit.X, unit.Y)) throw new ArgumentOutOfRangeException(nameof(unit), $"{unit.X},{unit.Y} outside {Name}");
        if (unit is Player ep && !_units.ContainsKey(unit.Id))
        {
            PlayerEntered(); // mapdata->users++ before map_addblock(sd) (MapInstance.DynamicMobs.cs)
            _pcChars[ep.CharId] = _pcChars.GetValueOrDefault(ep.CharId) + 1;
        }
        Place(unit);
        Lifecycle.OnAdded(this, unit, spawned);
        BossMarksAdded(unit); // not rathena: map-wide boss marks (MapInstance.BossMarks.cs)
        if (unit is Player) MobAi.Wake(this); // a player on the map: the hard AI runs again (mob_ai_hard, map_foreachpc)
    }

    /// <summary>map_addblock (+ map_addiddb): on the map and in its block, so map_id2bl and clif_getareachar find it.</summary>
    private void Place(Unit unit)
    {
        unit.Map = this;
        _units[unit.Id] = unit;
        if (unit.Target != 0) TargetChanged(unit);
        unit.Listed = true;
        AddBlock(unit); // map_addblock: the head of its block's list (a disabled NPC coming back keeps its place)
        World?.UnitPlaced(unit, this); // map_id2bl from any thread (GameWorld.UnitAt)
    }

    /// <summary>
    /// map_addblock without clif_spawn: players who come into sight see the unit (clif_getareachar_unit), the ones around
    /// are told later with <see cref="ShowSpawned"/>. For a unit that is not a player (MvP tombs, mob.cpp:224-229).
    /// </summary>
    internal void AddUnshown(Unit unit)
    {
        Actor.CheckAccess();
        if (unit is Player) throw new ArgumentException("players are added with Add", nameof(unit));
        if (!Cells.InBounds(unit.X, unit.Y)) throw new ArgumentOutOfRangeException(nameof(unit), $"{unit.X},{unit.Y} outside {Name}");
        Place(unit);
    }

    /// <summary>clif_spawn for a unit placed with <see cref="AddUnshown"/> (the plugin listeners are told now).</summary>
    internal void ShowSpawned(Unit unit)
    {
        Actor.CheckAccess();
        if (unit.Map != this || !_units.ContainsKey(unit.Id)) return;
        Lifecycle.OnAdded(this, unit, spawned: true);
        BossMarksAdded(unit);
    }

    /// <summary>clif_clearunit_single / clif_clearflooritem: floor items leave sight with ZC_ITEM_DISAPPEAR.</summary>
    public static IPacket VanishPacket(Unit unit, VanishType how) => unit is Items.FloorItem
        ? new ZcItemDisappear { ItemAid = (uint)unit.Id }
        : new ZcNotifyVanish { Gid = (uint)unit.Id, Type = (byte)how };

    /// <summary>mapdata->hpmeter_visible: players with view_hpmeter who loaded this map with a map change.</summary>
    internal int HpMeterVisible { get; set; }

    /// <summary>
    /// map_delblock + clif_clearunit_area; notify=false leaves the vanish packet to the caller (dead monsters). keepBlock:
    /// a disabled NPC, which stays in its block (npc_enable_target only hides it, npc.cpp:1035-1116).
    /// </summary>
    public void Remove(Unit unit, VanishType how, bool notify = true, bool keepBlock = false)
    {
        Actor.CheckAccess();
        StopWalking(unit);
        if (!_units.ContainsKey(unit.Id)) return;
        if (!keepBlock) // npc_enable_target does not call unit_remove_map
        {
            // unit_remove_map (unit.cpp:3601-3607): "Clear target even if there is no timer", "Clear stepaction even if ..."
            Battle.Combat.StopAttack(this, unit);
            if (unit.StepAction || unit.StepTimer is not null) Skills.UnitSkill.StopStepAction(unit);
        }
        Lifecycle.OnRemoving(this, unit);
        if (!_units.Remove(unit.Id)) return;
        if (unit is Player lp)
        {
            PlayerLeft(); // unit_remove_map: --mapdata->users (MapInstance.DynamicMobs.cs)
            if (_pcChars.GetValueOrDefault(lp.CharId) <= 1) _pcChars.Remove(lp.CharId);
            else _pcChars[lp.CharId]--;
        }
        unit.Listed = false;
        if (!keepBlock) DelBlock(unit);
        World?.UnitRemoved(unit, this);
        Lifecycle.OnRemoved(this, unit, how, notify);
        BossMarksRemoved(unit); // not rathena: map-wide boss marks (MapInstance.BossMarks.cs)
        unit.Map = null;
        if (unit is Player { PendingMap: { } next } && next != this) MobAi.Wake(next); // now loading the map it points at
    }

    /// <summary>
    /// unit_walktoxy: find a path, tell the walker (ZC_NOTIFY_PLAYERMOVE) and onlookers
    /// (ZC_NOTIFY_MOVEENTRY), then step on a timer. While walking, a new target is taken
    /// at the next cell (ud->state.change_walk_target).
    /// </summary>
    public bool WalkTo(Unit unit, int x, int y)
    {
        Actor.CheckAccess();
        // clif_parse_WalkToXY: the Cloaking wall check is updated when a walk is requested, not on each cell
        if (unit is Player && unit.Sc.Get(Status.Sc.Cloaking) is { } cloak) Skills.AssassinSkills.CheckCloaking(this, unit, cloak);
        if (unit is Player vp && Items.Market.BlocksMove(vp)) return false; // unit_can_move: vending, buying store, mail
        if (unit is Player sp && global::RoServer.Core.Units.Sitting.IsSitting(sp)) return false; // unit_can_move: pc_issit (unit.cpp:1819)
        if (unit is Player bp && (global::RoServer.Core.Units.ScriptUnits.BlockOf(bp) & global::RoServer.Core.Units.ScriptUnits.PcBlockMove) != 0) return false; // unit_can_move: PCBLOCK_MOVE (unit.cpp:1819)
        if (Skills.SageSkills.CastBlocksWalk(unit) || unit.Sc.CantMove > 0 || Battle.Combat.HidingBlocksMove(unit)) return false; // unit_can_move: casting (not with SA_FREECAST), sc.cant.move
        Battle.Combat.StopAttack(this, unit); // unit_walktoxy: unit_stop_attack
        if (unit.IsWalking)
        {
            if (!Cells.Walkable(x, y)) return false;
            unit.ChangeTarget = (x, y);
            return true;
        }
        return StartWalk(unit, unit.X, unit.Y, x, y);
    }

    /// <summary>
    /// A player's walk request (clif_parse_WalkToXY: unit_walktoxy flag 4). The path must exist and fit
    /// max_walk_path / OFFICIAL_WALKPATH; the attack stops; inside a walk delay shorter than 2 s the walk waits for
    /// canmove_tick (unit_delay_walktoxy_timer, then unit_walktoxy flag 0), a longer one drops it (unit_can_move).
    /// So a skill sent right after a delayed walk finds the player standing and gets the plain range check.
    /// </summary>
    // Ported from rathena src/map/unit.cpp:841-905 and 794-803 (commit 1c33058), GPL-3.0
    public bool RequestWalk(Player p, int x, int y)
    {
        Actor.CheckAccess();
        var path = PathSearchPort.Search(Cells, p.X, p.Y, x, y); // path_search(..., flag&1 = 0, CELL_CHKNOPASS)
        if (path is null || path.Count == 0) return false;
        if (path.Count > (Data?.Battle.Get("max_walk_path", 17) ?? 17)) return false;
        // OFFICIAL_WALKPATH (src/config/core.hpp:26): over 14 cells only on a straight line without obstacles
        if (path.Count > 14 && !Battle.Combat.PathSearchLong(Cells, p.X, p.Y, x, y, wallOnly: false)) return false;
        Battle.Combat.Unattackable(this, p);
        Battle.Combat.StopAttack(this, p);
        var wait = p.CanMoveTick - Now;
        if (wait > 0 && wait < 2000)
        {
            // Delay walking command. [Skotlex]
            Actor.AddTimer(p.CanMoveTick + 1, _ =>
            {
                if (p.Map == this && p.OnMap && Battle.Combat.CanMove(p, Now)) WalkTo(p, x, y);
            });
            return true;
        }
        if (wait > 0) return false; // unit_can_move: canmove_tick
        return WalkTo(p, x, y);
    }

    private bool StartWalk(Unit unit, int fromX, int fromY, int x, int y)
    {
        var path = PathSearchPort.Search(Cells, fromX, fromY, x, y);
        if (path is null || path.Count == 0) return false;
        var now = Now;
        unit.Path = path;
        unit.PathPos = 0;
        unit.ToX = x;
        unit.ToY = y;
        unit.WalkStartTick = now;
        ScheduleStep(unit, now, path[0]);
        // unit_walktoxy_nextcell (unit.cpp:240-245): clif_move, then clif_walkok; a disguised walker gets its copy's
        // walk before its own ZC_NOTIFY_PLAYERMOVE (live batch 48)
        if (!GmHidden(unit)) SendMove(unit, now); // clif_move: not for JT_INVISIBLE
        if (unit is Mob zm && zm.SizeEffect != 0) SendArea(zm.X, zm.Y, SizeEffectPacket(zm)); // clif_move: tiny/big mobs (clif.cpp:2104-2107)
        if (unit is Player p) WalkOk(p);
        return true;
    }

    /// <summary>
    /// unit_walktoxy_timer at the end of a path (unit.cpp:765-779): a unit other than an NPC (and a monster without
    /// ignore_cell_stack_limit) that stopped on a cell holding more than official_cell_stack_limit (default 1)
    /// standing characters and NPCs walks on to a free neighbour (unit_walktoxy flag 8 -> map_nearby_freecell).
    /// </summary>
    // Ported from rathena src/map/unit.cpp:765-779, 841-905 and src/map/map.cpp map_nearby_freecell, map_count_oncell
    // (commit 1c33058), GPL-3.0
    private bool CellStackWalk(Unit unit)
    {
        var limit = Data?.Battle.Get("official_cell_stack_limit", 1) ?? 1;
        if (limit <= 0 || unit is Npc || unit is Mob { IgnoreCellStackLimit: true }) return false;
        if (CountOnCell(unit.X, unit.Y, standingOnly: true) <= limit) return false;
        int x = unit.X, y = unit.Y;
        if (!NearbyFreeCell(ref x, ref y)) return false;
        if (!Battle.Combat.CanMove(unit, Now)) return false; // unit_walktoxy without flag 2: unit_can_move
        return StartWalk(unit, unit.X, unit.Y, x, y);
    }

    /// <summary>clif_parse_WalkToXY (clif.cpp:11401-11404): "A move command one cell west is only valid if the target
    /// cell is free" while official_cell_stack_limit is on.</summary>
    public bool WestStepBlocked(Player p, int x, int y) =>
        (Data?.Battle.Get("official_cell_stack_limit", 1) ?? 1) > 0 && p.X == x + 1 && p.Y == y && CountOnCell(x, y, standingOnly: true) > 0;

    /// <summary>map_count_oncell(m, x, y, BL_CHAR|BL_NPC, flag): hidden NPCs (OPTION_HIDE) and dynamic NPCs are not
    /// counted; with <paramref name="standingOnly"/> (flag 1) neither is a unit that is walking.</summary>
    public int CountOnCell(int x, int y, bool standingOnly)
    {
        var n = 0;
        foreach (var u in UnitsInRange(x, y, 0))
        {
            if (u.X != x || u.Y != y || u is Items.FloorItem) continue;
            if (u is Npc nd && ((nd.Option & Primitives.UnitOption.OptionHide) != 0 || nd.OwnerCharId != 0)) continue;
            if (standingOnly && u.IsWalking) continue;
            n++;
        }
        return n;
    }

    /// <summary>map_nearby_freecell(m, x, y, BL_CHAR|BL_NPC, 1): the cell itself when free, otherwise the first free
    /// walkable neighbour in one of two direction orders picked at random.</summary>
    public bool NearbyFreeCell(ref int x, ref int y)
    {
        if (CountOnCell(x, y, standingOnly: true) == 0) return true;
        var order = Random.Next(2) == 0 ? FreeCellOrder0 : FreeCellOrder1;
        foreach (var d in order)
        {
            int tx = x + PathSearchPort.DirX[(int)d], ty = y + PathSearchPort.DirY[(int)d];
            if (CountOnCell(tx, ty, standingOnly: true) == 0 && Cells.Walkable(tx, ty))
            {
                (x, y) = (tx, ty);
                return true;
            }
        }
        return false;
    }

    private static readonly Dir[] FreeCellOrder0 = [Dir.NorthEast, Dir.East, Dir.SouthEast, Dir.South, Dir.North, Dir.SouthWest, Dir.West, Dir.NorthWest];
    private static readonly Dir[] FreeCellOrder1 = [Dir.SouthWest, Dir.West, Dir.NorthWest, Dir.North, Dir.South, Dir.NorthEast, Dir.East, Dir.SouthEast];

    private const int MoveRefreshTime = 1000; // unit.cpp:61-63 MOVE_REFRESH_TIME = MAX_WALK_SPEED

    /// <summary>clif_move: the walk to the area without the walker, then a disguise's copy to it (clif.cpp:1452-1464).</summary>
    private void SendMove(Unit unit, long now)
    {
        var move = unit.AppearPacket(now, false);
        SendArea(unit.X, unit.Y, move, unit);
        Disguise.SendSelfCopy(unit, move);
    }

    /// <summary>clif_walkok: ZC_NOTIFY_PLAYERMOVE from the player's cell to its walk target, to the player only.</summary>
    public void WalkOk(Player p) =>
        p.Send(new ZcNotifyPlayermove { MoveStartTime = (uint)Now, MoveData = new Pos2((ushort)p.X, (ushort)p.Y, (ushort)p.ToX, (ushort)p.ToY, 8, 8) });

    private void ScheduleStep(Unit unit, long now, Dir d)
    {
        unit.StepSpeed = StepTime(unit, d);
        unit.StepDue = now + unit.StepSpeed;
        unit.WalkTimer = Actor.AddTimer(unit.StepDue, tick => Step(unit, tick));
    }

    private static int StepTime(Unit unit, Dir d) =>
        PathSearchPort.IsDiagonal(d) ? unit.Speed * PathSearchPort.MoveDiagonalCost / PathSearchPort.MoveCost : unit.Speed;

    /// <summary>unit_walktoxy_timer: move one cell and update who sees whom.</summary>
    /// <summary>CLIF_WALK_TIMER (unit.hpp): a placeholder walk timer that only makes the clif code send walking packets.</summary>
    private static readonly TimerHandle ClifWalkTimer = new() { Cancelled = true };

    private void Step(Unit unit, long tick)
    {
        unit.WalkTimer = null;
        if (unit.Map != this || unit.Path is null) return;
        var d = unit.Path[unit.PathPos];
        var nx = unit.X + PathSearchPort.DirX[(int)d];
        var ny = unit.Y + PathSearchPort.DirY[(int)d];
        if (!Cells.Walkable(nx, ny)) { StopWalking(unit, sendStop: true); return; }
        // unit_walktoxy_timer (unit.cpp:630-632): ud->walktimer = CLIF_WALK_TIMER around clif_insight, so whoever
        // gains sight gets the walking packet (MOVEENTRY to the destination), not a standing one at a cell the
        // unit leaves at once.
        unit.WalkTimer = ClifWalkTimer;
        MoveCell(unit, nx, ny);
        if (unit.WalkTimer == ClifWalkTimer) unit.WalkTimer = null;
        unit.Dir = d;
        unit.PathPos++;
        if (unit is Player tp && NpcTouchAfterStep(tp)) return; // npc_touch_area_allnpc: a warp ended the walk
        // unit.cpp:694-699: a monster on an NPC cell runs npc_touch_areanpc2 (mob_warp&1 warps it, OnTouchNPC runs;
        // Units/MobWarp.cs); off NPC cells md->areanpc_id = 0
        if (unit is Mob tmd)
        {
            if (!IsNpcCell(tmd.X, tmd.Y)) tmd.AreaNpcId = 0;
            else if (MobWarp.TouchArea(this, tmd)) return; // Warped
        }

        // A request remembered while walking (ud->stepaction): tried once the next step is under way or the walk is over
        // (unit_step_timer runs half a step later). An attack too: between two steps the unit counts as standing, so it
        // struck, told the client to stop here (clif_fixpos) and then walked on unseen.
        var stepAction = TakeStepAction(unit);

        if (unit.ChangeTarget is { } t)
        {
            unit.ChangeTarget = null;
            unit.Path = null;
            // unit_walktoxy_timer change_walk_target (unit.cpp:738-744): path_search to the cell it stands on succeeds
            // with path_len 0 (path.cpp:378-380), so unit_walktoxy_sub ends the walk without clif_fixpos (live batch 49:
            // a looter on its item's cell)
            if (t.X == unit.X && t.Y == unit.Y && Cells.Walkable(t.X, t.Y))
            {
                unit.ToX = unit.X;
                unit.ToY = unit.Y;
            }
            else if (!StartWalk(unit, unit.X, unit.Y, t.X, t.Y)) StopWalking(unit, sendStop: true);
            if (stepAction is { } asked) RunStepAction(unit, asked); // unit.cpp:723-744: its timer is set before the new walk
            return;
        }
        if (unit.PathPos >= unit.Path.Count)
        {
            unit.Path = null;
            unit.ToX = unit.X;
            unit.ToY = unit.Y;
            if (unit is Mob escaped) escaped.CanEscape = false; // unit.cpp:643-646: escape states end once it stopped moving
            if (Skills.RangerSkills.KeepRunning(this, unit)) return; // unit.cpp:751-753: keep trying to run (SC_WUGDASH)
            if (Skills.TaekwonSkills.KeepRunning(this, unit)) return; // unit.cpp:751-753 (SC_RUN)
            // unit_walktoxy_timer: the chase path ended, update it (unit_update_chase full check).
            if (unit.TargetTo != 0) Battle.Combat.UpdateChase(this, unit, true);
            RoServer.Core.Units.ScriptUnits.WalkEnded(this, unit); // unit_walktoxy_timer: force_walk off, walk_done_event
            if (unit.Path is null && CellStackWalk(unit))
            {
                // "Execute step timer on next step instead" (unit.cpp:770-776): the request stays. It was dropped here, and
                // whoever went up to a monster and asked for a skill or a blow on the way got neither (LESSONS 2026-12-29).
                if (stepAction is { } kept)
                    (unit.StepAction, unit.TargetTo, unit.StepSkillId, unit.StepSkillLv) = (true, kept.Target, kept.Skill, kept.Lv);
                return;
            }
            if (stepAction is { } last) RunStepAction(unit, last); // the walk is over: the plain range check
            return;
        }
        // unit_walktoxy_nextcell (unit.cpp:194-215): a walking monster checks its skills about once a second; a skill
        // that is not a walk skill stops it (Units/MobSkills.cs WalkStep)
        if (unit is Mob wsm && (RoServer.Core.Units.MobSkills.WalkStep(this, wsm, Now, out _) || unit.Path is null || unit.Map != this || unit.IsWalking))
            return;
        // unit_walktoxy_nextcell: monsters check their chase target before every cell and
        // re-plan one cell before the end of the path.
        if (unit is Mob && unit.TargetTo != 0 && Battle.Combat.UpdateChase(this, unit, unit.PathPos == unit.Path.Count - 1))
            return;
        if (unit.Path is null || unit.IsWalking) return;
        // From the tick this step was due at, not from when it ran (unit_walktoxy_timer: unit_walktoxy_nextcell(*bl, false,
        // tick)): a busy server is late now and then, and a walk that keeps each delay falls cells behind its client.
        ScheduleStep(unit, tick, unit.Path[unit.PathPos]);
        // unit.cpp:240-245: a unit hit less than MOVE_REFRESH_TIME (MAX_WALK_SPEED, 1000 ms) ago resends its move
        // (clif_move, and clif_walkok to a player) at every cell
        if (unit.DmgTick != 0 && Now - unit.DmgTick < MoveRefreshTime)
        {
            if (!GmHidden(unit)) SendMove(unit, Now);
            if (unit is Player rp) WalkOk(rp);
        }
        // unit_step_timer runs half a step into the next cell, with the walk timer set: a target still out of
        // range - 1 is remembered again, one in range is cast at (and the walk stops)
        if (stepAction is { } next) RunStepAction(unit, next);
    }

    /// <summary>The remembered request, no longer remembered (unit_step_timer, unit.cpp:461-472).</summary>
    private static (int Target, int Skill, int Lv)? TakeStepAction(Unit unit)
    {
        if (!unit.StepAction || unit.TargetTo == 0) return null;
        var r = (unit.TargetTo, unit.StepSkillId, unit.StepSkillLv);
        Skills.UnitSkill.StopStepAction(unit);
        return r;
    }

    /// <summary>
    /// A walk that a blow stops does not take the request with it: unit_stop_walking finishes a step that is half done
    /// with unit_walktoxy_timer, which sets the step timer (unit.cpp:1724-1729, 723-736), and leaves one that is running
    /// from the last cell alone. One made in the first half of this step has no timer yet and is not run.
    /// </summary>
    private void StepActionAfterStop(Unit unit, bool fullCell)
    {
        if (!unit.StepAction || unit.TargetTo == 0 || (!fullCell && !unit.StepActionTried)) return;
        unit.StepTimer?.Cancel();
        unit.StepTimer = Actor.AddTimer(Now + unit.StepSpeed / 2, _ =>
        {
            unit.StepTimer = null;
            if (unit.Map == this && !unit.IsDead && TakeStepAction(unit) is { } r) RunStepAction(unit, r);
        });
    }

    /// <summary>unit_step_timer for a remembered skill or attack (unit.cpp:474-492).</summary>
    private void RunStepAction(Unit unit, (int Target, int Skill, int Lv) r)
    {
        if (unit.Map != this) return;
        RunRequest(unit, r);
        unit.StepActionTried = unit.StepAction; // still out of reach: remembered again
    }

    private void RunRequest(Unit unit, (int Target, int Skill, int Lv) r)
    {
        if (Data?.Skills.Get(r.Skill) is { } sk && (sk.Inf & 0x02) != 0) // INF_GROUND_SKILL: target_to is a cell
            Skills.UnitSkill.UsePos(this, unit, r.Target % Cells.Width, r.Target / Cells.Width, r.Skill, r.Lv);
        else if (Find(r.Target) is { } tbl && Battle.Combat.CheckVisibility(unit, tbl))
        {
            if (r.Skill == 0) Battle.Combat.UnitAttack(this, unit, tbl.Id, (unit.AttackContinue ? 1 : 0) + 2);
            else Skills.UnitSkill.UseId(this, unit, tbl.Id, r.Skill, r.Lv);
        }
    }

    /// <summary>
    /// Moves a unit and sends vanish / appear to whoever loses or gains sight: map_foreachinmovearea(clif_outsight) from
    /// the old cell, map_moveblock, then map_foreachinmovearea(clif_insight) from the new one (unit_walktoxy_timer
    /// unit.cpp:620-632, unit_movepos 1199-1205, unit_blown 1327-1338). Everyone that loses sight goes first, in block
    /// order, then everyone that gains it. A player's BL_ALL takes the skill units in the same walk (clif.cpp:5633-5635,
    /// 5664-5666), so their ZC_SKILL_DISAPPEAR / ZC_SKILL_ENTRY sit among the other units' packets.
    /// </summary>
    private void MoveCell(Unit unit, int nx, int ny)
    {
        int ox = unit.X, oy = unit.Y;
        int dx = nx - ox, dy = ny - oy;
        var all = unit is Player; // sd ? BL_ALL : BL_PC
        foreach (var other in MoveArea(unit, ox, oy, AreaSize, dx, dy, all))
        {
            if (other is Skills.SkillUnitBl osu) // clif_outsight BL_SKILL: clif_clearchar_skillunit, no guild aura check
            {
                if (osu.BlockMap == this && osu.Group is { } og && unit is Player { OnMap: true } sup) Skills.SkillUnits.HideFrom(this, og, osu.Cell, sup);
                continue;
            }
            if (!other.Listed) continue; // bl_list: skipped once taken off the map
            // clif_outsight: no CLR_OUTSIGHT for a JT_INVISIBLE unit
            if (other is Player op && op.OnMap && !GmHidden(unit)) op.Send(new ZcNotifyVanish { Gid = (uint)unit.Id, Type = (byte)VanishType.OutOfSight });
            if (unit is Player up)
            {
                if (!GmHidden(other)) up.Send(VanishPacket(other, VanishType.OutOfSight));
                RoServer.Core.Social.ChatRooms.OwnerSeen(other); // clif_outsight
            }
        }
        unit.X = nx; // map_moveblock
        unit.Y = ny;
        if (unit is Player sfTarget) Skills.ShadowChaserSkills.TargetMoved(this, sfTarget); // map_moveblock: Shadow Form Target Moving (map.cpp:573-580)
        if (!unit.Sc.Empty) Skills.CasterUnits.OnMoved(this, unit, ox, oy); // map_moveblock: following groups, Cloaking, Property Walk (map.cpp:582-613)
        if (!unit.Sc.Empty) Skills.HomunSSkills.OnMoved(this, unit); // map_moveblock: SC_TINDER_BREAKER(2) (map.cpp:541-542)
        if (unit is Player gm && gm.GuildState.MasterFlag) Skills.GuildActiveSkills.MoveWithMaster(this, gm, dx, dy); // map_moveblock: Guild Aura Moving (map.cpp:618-627)
        var now = Now;
        foreach (var other in MoveArea(unit, nx, ny, AreaSize, -dx, -dy, all))
        {
            if (other is Skills.SkillUnitBl isu) // clif_insight BL_SKILL: skill_getareachar_skillunit_visibilty_single
            {
                if (isu.BlockMap == this && isu.Group is { } ig && unit is Player { OnMap: true } sup) Skills.SkillUnits.ShowTo(this, ig, isu.Cell, sup);
                continue;
            }
            if (!other.Listed) continue;
            if (other is Player op && op.OnMap && !HiddenFrom(unit, op))
            {
                var appear = unit.AppearPacketFor(op, now, false);
                op.Send(appear); // clif_insight -> clif_getareachar_unit(tsd, bl)
                Disguise.SendSelfCopy(unit, appear); // the disguise's copy goes to it each time (clif.cpp:1196-1208)
                if (unit is Mob zi && zi.SizeEffect != 0) op.Send(SizeEffectPacket(zi)); // clif_specialeffect_single (clif.cpp:5112-5115)
                if (unit is Mob im) MobName.SendArea(this, im); // BL_MOB: clif_name_area (clif.cpp:5126)
                EnterSequence.HpMeterSeen(op, unit); // clif_getareachar_pc: party mates' HP, view_hpmeter
                if (unit is Player scu) Skills.SpiritCounters.Seen(op, scu); // clif_getareachar_pc (clif.cpp:4998-5009)
            }
            if (other is Player bop && bop.OnMap && !GmHidden(unit) && unit is Player bgm && World?.Battlegrounds.EmblemPacket(bgm) is { } bgx) bop.Send(bgx); // clif_sendbgemblem_single
            if (other is Player eop && eop.OnMap && !HiddenFrom(unit, eop))
            {
                Status.ScDisplay.Seen(this, eop, unit); // clif_getareachar_unit: clif_efst_status_change_sub (clif.cpp:5082, 5105)
                HatEffects.Seen(this, eop, unit); // clif_getareachar_unit: clif_hat_effects last (clif.cpp:5138)
            }
            if (unit is Player up && !HiddenFrom(other, up)) // clif_getareachar_unit: JT_INVISIBLE and others' dynamic NPCs are not shown
            {
                var otherAppear = other.AppearPacketFor(up, now, false);
                up.Send(otherAppear);
                Disguise.SendSelfCopy(other, otherAppear); // a disguised player gets its copy too (clif.cpp:1196-1208)
                if (other is Mob zs && zs.SizeEffect != 0) up.Send(SizeEffectPacket(zs)); // clif_specialeffect_single (clif.cpp:5112-5115)
                if (other is Mob sm) MobName.SendArea(this, sm); // clif_getareachar_unit BL_MOB: clif_name_area (clif.cpp:5126)
                RoServer.Core.Social.ChatRooms.OwnerSeen(other); // clif_getareachar_pc
                if (other is Player bgp && World?.Battlegrounds.EmblemPacket(bgp) is { } bge) up.Send(bge); // clif_sendbgemblem_single
                Items.Market.Seen(up, other); // clif_getareachar_pc: shop boards
                EnterSequence.HpMeterSeen(up, other); // clif_getareachar_pc: party mates' HP, view_hpmeter
                if (other is Player sco) Skills.SpiritCounters.Seen(up, sco); // clif_getareachar_pc (clif.cpp:4998-5009)
                Status.ScDisplay.Seen(this, up, other); // clif_getareachar_unit: clif_efst_status_change_sub (clif.cpp:5082, 5105)
                HatEffects.Seen(this, up, other); // clif_getareachar_unit: clif_hat_effects last (clif.cpp:5138)
            }
        }
    }

    /// <summary>
    /// unit_stop_walking. moveFullCell (USW_MOVE_FULL_CELL) first finishes a step that is at least half done.
    /// </summary>
    public void StopWalking(Unit unit, bool sendStop = false, bool moveFullCell = false)
    {
        var fullCell = false;
        if (moveFullCell && unit.WalkTimer is { IsCancelled: false } && unit.Path is { } path && unit.PathPos < path.Count
            && unit.StepDue - Now <= unit.StepSpeed / 2 && unit.Map == this)
        {
            var d = path[unit.PathPos];
            var nx = unit.X + PathSearchPort.DirX[(int)d];
            var ny = unit.Y + PathSearchPort.DirY[(int)d];
            if (Cells.Walkable(nx, ny))
            {
                MoveCell(unit, nx, ny);
                unit.Dir = d;
                fullCell = true;
            }
        }
        unit.WalkTimer?.Cancel();
        unit.WalkTimer = null;
        unit.Path = null;
        unit.ChangeTarget = null;
        unit.ToX = unit.X;
        unit.ToY = unit.Y;
        if (sendStop && unit.Map == this)
            Battle.Combat.FixPos(this, unit); // clif_fixpos: a disguised player's copy too
        StepActionAfterStop(unit, fullCell);
    }

    // Ported from rathena src/map/unit.cpp:1536-1587 and 1636-1687 (commit 1c33058), GPL-3.0
    /// <summary>
    /// unit_stop_walking_soon: the walk ends after 0.5 to 1.5 cells, and whoever sees it is told the shorter walk, from the
    /// exact place (cell and sixteenth of it) where the unit is now. No packet if it is on its last cell anyway.
    /// </summary>
    public void StopWalkingSoon(Unit unit)
    {
        Actor.CheckAccess();
        if (unit.Path is not { } path || unit.WalkTimer is null || unit.PathPos >= path.Count) return;
        int px = unit.X, py = unit.Y, sx = 8, sy = 8; // unit_data::update_pos
        var remain = 1;
        var shortened = false;
        if (unit.PathPos + 1 < path.Count)
        {
            var d = (int)path[unit.PathPos];
            var part = 1.0 - (double)(unit.StepDue - Now) / unit.StepSpeed;
            if (part is > 0.0 and < 1.0)
            {
                // 16-31 is the cell it is on, below and above the cells beside it
                sx = (byte)(24.0 + PathSearchPort.DirX[d] * 16.0 * part);
                sy = (byte)(24.0 + PathSearchPort.DirY[d] * 16.0 * part);
                px += sx < 16 ? -1 : sx > 31 ? 1 : 0;
                py += sy < 16 ? -1 : sy > 31 ? 1 : 0;
                sx %= 16;
                sy %= 16;
            }
            else if (part >= 1.0)
            {
                px += PathSearchPort.DirX[d];
                py += PathSearchPort.DirY[d];
            }
            if (px != unit.X || py != unit.Y) remain = 2; // more than half of this cell is done: one more
            if (unit.PathPos + remain < path.Count)
            {
                path.RemoveRange(unit.PathPos + remain, path.Count - unit.PathPos - remain);
                shortened = true;
            }
        }
        (unit.ToX, unit.ToY) = (unit.X, unit.Y);
        for (var i = unit.PathPos; i < path.Count; i++)
        {
            unit.ToX += PathSearchPort.DirX[(int)path[i]];
            unit.ToY += PathSearchPort.DirY[(int)path[i]];
        }
        unit.ChangeTarget = null;
        if (!shortened || GmHidden(unit)) return;
        var move = unit.AppearPacket(Now, false); // clif_move, with bl.x, bl.y, ud->sx and ud->sy at the exact place
        if (move is ZcNotifyMoveentry walk) walk.MoveData = new Pos2((ushort)px, (ushort)py, (ushort)unit.ToX, (ushort)unit.ToY, (byte)sx, (byte)sy);
        SendArea(px, py, move, unit);
        Disguise.SendSelfCopy(unit, move);
        if (unit is Mob zm && zm.SizeEffect != 0) SendArea(px, py, SizeEffectPacket(zm)); // clif_move: tiny/big mobs (clif.cpp:2104-2107)
    }

    // Ported from rathena src/map/unit.cpp:3044-3095 (commit 1c33058), GPL-3.0
    /// <summary>
    /// unit_can_reach_bl: can unit walk next to target within range cells (0 = any)? Gives the
    /// adjacent cell it would walk to (the free cell on the near side, else the first free one around).
    /// </summary>
    public bool CanReachBl(Unit unit, Unit target, int range, bool easy, out int x, out int y)
    {
        x = unit.X;
        y = unit.Y;
        if (unit.Map != this || Battle.Combat.MapOf(target) != this) return false; // bl->m != tbl->m (a player still loading this map counts)
        return CanReachCell(unit, target.X, target.Y, range, easy, out x, out y);
    }

    /// <summary>unit_can_reach_bl with a cell as the target (the BL_NUL block of a ground skill, unit.cpp:2684-2685).</summary>
    public bool CanReachCell(Unit unit, int tx, int ty, int range, bool easy, out int x, out int y)
    {
        x = unit.X;
        y = unit.Y;
        if (unit.Map != this) return false;
        if (unit.X == tx && unit.Y == ty) return true;
        if (range > 0 && Battle.Combat.Distance(unit.X - tx, unit.Y - ty) > range) return false;
        var dx = Math.Sign(tx - unit.X);
        var dy = Math.Sign(ty - unit.Y);
        if (!Cells.Walkable(tx - dx, ty - dy))
        {
            int i;
            for (i = 0; i < 8 && !Cells.Walkable(tx - PathSearchPort.DirX[i], ty - PathSearchPort.DirY[i]); i++) { }
            if (i == 8) return false;
            dx = PathSearchPort.DirX[i];
            dy = PathSearchPort.DirY[i];
        }
        x = tx - dx;
        y = ty - dy;
        // CELL_CHKNOREACH: like CELL_CHKNOPASS but ignoring other units, which this map does not stack-check
        var path = PathSearchPort.Search(Cells, unit.X, unit.Y, x, y, easy);
        if (path is null) return false;
        // OFFICIAL_WALKPATH (src/config/core.hpp:26)
        return path.Count <= 14 || Battle.Combat.PathSearchLong(Cells, unit.X, unit.Y, x, y, wallOnly: false);
    }

    // Ported from rathena src/map/unit.cpp:950-1011 and unit_walktoxy_sub (unit.cpp:263-327) (commit 1c33058), GPL-3.0
    /// <summary>
    /// unit_walktobl: chase target. flag&amp;1 easy path, flag&amp;2 attack once in range (state.attack_continue).
    /// Monsters always walk to an adjacent cell; the walk timer re-checks the target on every cell.
    /// </summary>
    public bool WalkToBl(Unit unit, Unit target, int range, int flag)
    {
        Actor.CheckAccess();
        if (unit is Mob m0 && (m0.Mode & MobMode.CanMove) == 0) return false;
        if (!CanReachBl(unit, target, Battle.Combat.Distance(unit, target) + 1, (flag & 1) != 0, out var tx, out var ty))
        {
            unit.ToX = unit.X;
            unit.ToY = unit.Y;
            unit.TargetTo = 0;
            return false;
        }
        if (range == 0)
        {
            tx = target.X;
            ty = target.Y;
            flag &= ~1;
        }
        unit.WalkEasy = (flag & 1) != 0;
        unit.TargetTo = target.Id;
        unit.ChaseRange = range;
        unit.AttackContinue = (flag & 2) != 0;
        Battle.Combat.StopAttack(this, unit);
        if (unit.IsWalking)
        {
            unit.ToX = tx;
            unit.ToY = ty;
            unit.ChangeTarget = (tx, ty);
            if (unit is Mob m && unit.AttackContinue) m.SetState(MobSkillState.Rush);
            return true;
        }
        if (unit.CanMoveTick > Now)
        {
            // unit_walktobl_sub: wait for the walk delay, then go.
            var id = target.Id;
            Actor.AddTimer(unit.CanMoveTick + 1, _ =>
            {
                if (!unit.IsWalking && unit.TargetTo == id && unit.Map == this && Find(id) is { } t)
                    WalkToBl(unit, t, unit.ChaseRange, (unit.WalkEasy ? 1 : 0) | (unit.AttackContinue ? 2 : 0));
            });
            unit.ToX = tx;
            unit.ToY = ty;
            return true;
        }
        if (!Battle.Combat.CanMove(unit, Now)) return false;
        var path = PathSearchPort.Search(Cells, unit.X, unit.Y, tx, ty, unit.WalkEasy);
        if (path is null || path.Count == 0 || (path.Count > 14 && !Battle.Combat.PathSearchLong(Cells, unit.X, unit.Y, tx, ty, wallOnly: false)))
            return false;
        if (unit is Mob m2 && unit.AttackContinue) m2.SetState(MobSkillState.Rush);
        return StartWalk(unit, unit.X, unit.Y, tx, ty);
    }

    /// <summary>
    /// map_moveblock with the insight / outsight updates and, for players, npc_touch_area_allnpc (unit_blown's move,
    /// Skills/Knockback.cs). True when an NPC warp moved the player away.
    /// </summary>
    public bool MoveBlock(Unit unit, int x, int y)
    {
        Actor.CheckAccess();
        MoveCell(unit, x, y);
        return unit is Player p && NpcTouchAfterStep(p);
    }

    /// <summary>Puts a unit on another cell of this map at once (unit_movepos / pc_setpos on the same map).</summary>
    public void Relocate(Unit unit, int x, int y)
    {
        Actor.CheckAccess();
        StopWalking(unit);
        SendArea(unit.X, unit.Y, new ZcNotifyVanish { Gid = (uint)unit.Id, Type = (byte)VanishType.Teleport }, unit);
        Disguise.SendSelfVanish(unit, VanishType.Teleport); // clif_clearunit_area: the disguise's copy
        unit.X = x;
        unit.Y = y;
    }
}
