// Anything with a position on a map (rathena block_list + unit_data).
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public abstract class Unit
{
    /// <summary>bl.id: the account id for players, generated ids for NPCs and monsters.</summary>
    public int Id { get; init; }
    public MapInstance? Map { get; internal set; }
    public int X
    {
        get => _x;
        internal set
        {
            if (value == _x) return;
            _x = value;
            BlockMap?.UnitMoved(this); // map_moveblock: another block puts it at the head of that block's list
        }
    }
    public int Y
    {
        get => _y;
        internal set
        {
            if (value == _y) return;
            _y = value;
            BlockMap?.UnitMoved(this);
        }
    }
    private int _x, _y;

    /// <summary>BLOCK_SIZE (map.cpp:120): the side of a map block in cells.</summary>
    public const int BlockSize = 8;
    // map_data.block / block_mob links (block_list prev / next, map.cpp:407-512): set by MapInstance.Blocks.cs only.
    internal MapInstance? BlockMap;
    internal Unit? BlockPrev, BlockNext;
    internal int BlockIndex;
    /// <summary>In MapInstance._units (shown, found by Find); a disabled NPC stays in its block without it.</summary>
    internal bool Listed;
    /// <summary>ud->hatEffects: the HAT_EF_* ids the hateffect script command turned on (Units/HatEffects.cs).</summary>
    public List<int> HatEffects { get; } = [];
    public Dir Dir { get; internal set; } = Dir.South;
    public int HeadDir { get; internal set; }
    /// <summary>Milliseconds per cell (DEFAULT_WALK_SPEED 150, upstream/rathena/src/common/mmo.hpp:93).</summary>
    public int Speed { get; set; } = 150;

    // Walking state (rathena unit_data walkpath / walktimer / to_x, to_y).
    internal List<Dir>? Path;
    internal int PathPos;
    internal TimerHandle? WalkTimer;
    internal (int X, int Y)? ChangeTarget;
    public int ToX { get; internal set; }
    public int ToY { get; internal set; }
    public long WalkStartTick { get; internal set; }
    public bool IsWalking => WalkTimer is not null;
    // When the current step ends and how long it takes (for USW_MOVE_FULL_CELL).
    internal long StepDue;
    internal int StepSpeed;

    // Combat and chase state (rathena unit_data target, target_to, chaserange, attacktimer,
    // attackabletime, canact_tick, canmove_tick, dmg_tick, target_count, state.attack_continue,
    // state.step_attack, stepaction). Managed by Battle/Combat.cs.
    public int Target { get; internal set; }
    public int TargetTo { get; internal set; }
    public int ChaseRange { get; internal set; }
    public bool AttackContinue { get; internal set; }
    public bool StepAttack { get; internal set; }
    internal bool StepAction;
    internal bool StepActionTried; // the request was there when the current step began: rathena's steptimer is running (or has just run)
    internal TimerHandle? StepTimer; // ud->steptimer, only for a walk that was stopped on its way
    internal int StepSkillId, StepSkillLv; // ud->stepskill_id / stepskill_lv: the skill of a remembered request (0: an attack)
    internal bool WalkEasy;
    internal TimerHandle? AttackTimer;
    public bool IsAttacking => AttackTimer is not null;
    public long AttackableTime { get; internal set; }
    public long CanActTick { get; internal set; }
    public long CanMoveTick { get; internal set; }
    public long DmgTick { get; internal set; }
    /// <summary>unit_data.endure_tick: until then damage does not stop the unit (unit.hpp:46).</summary>
    public long EndureTick { get; internal set; }
    /// <summary>
    /// unit_counttargeted: how many units have this one as their target, asked of the map it is on (0 on none). rathena keeps
    /// a number that unit_set_target counts up and down (unit.cpp:2782-2800); here it cannot be kept so, as a monster left behind
    /// on another map's actor cannot reach it (MapInstance.TargetedCount).
    /// </summary>
    public int TargetCount => Map?.TargetedCount(Id) ?? 0;
    /// <summary>status_isdead: HP reached 0 (players stay on the map until they respawn).</summary>
    public bool IsDead { get; internal set; }
    /// <summary>unit_data.immune_attack (setunitdata *_DMGIMMUNE): battle_check_target never treats it as an enemy.</summary>
    public bool ImmuneAttack { get; set; }
    /// <summary>unit_data.group_id (setunitdata *_GROUP_ID): sent in ZC_ACK_REQNAMEALL.</summary>
    public int UnitGroupId { get; set; }
    /// <summary>unit_data.title (setunittitle, at most NAME_LENGTH-1 bytes): sent in ZC_ACK_REQNAMEALL_NPC.</summary>
    public byte[] Title { get; set; } = [];
    /// <summary>ud->state.force_walk: unitwalk made it walk and it has not arrived yet.</summary>
    public bool ForceWalk { get; set; }
    /// <summary>ud->walk_done_event: the NPC event unitwalk runs when the walk ends ("" for none).</summary>
    public string WalkDoneEvent { get; set; } = "";

    /// <summary>status_change of the unit (Status/StatusChange.cs).</summary>
    public Status.StatusChanges Sc { get; private set; } = new();

    /// <summary>
    /// Runs f with no status changes on the unit (the options kept), then puts them back: the base_status a status
    /// calculation gives without SCs (mob_clone_spawn copies sd->base_status). Only on the unit's own map actor.
    /// </summary>
    internal T WithoutStatusChanges<T>(Func<T> f)
    {
        var saved = Sc;
        Sc = new Status.StatusChanges { Option = saved.Option, Opt1 = saved.Opt1, Opt2 = saved.Opt2, Opt3 = saved.Opt3 };
        try { return f(); }
        finally { Sc = saved; }
    }
    /// <summary>unit_data skilltimer / skill_id / skill_lv / skilltarget / skillx / skilly (Skills/UnitSkill.cs).</summary>
    public Skills.CastState Cast { get; } = new();

    public abstract string DisplayName { get; }

    /// <summary>The packet that shows this unit to someone who starts seeing it.</summary>
    public abstract IPacket AppearPacket(long now, bool spawned);

    /// <summary>The same as one player is to see it: an NPC may be cloaked for everybody else (clif.cpp:1112-1127).</summary>
    public virtual IPacket AppearPacketFor(Player viewer, long now, bool spawned) => AppearPacket(now, spawned);
}
