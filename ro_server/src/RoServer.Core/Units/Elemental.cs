// A Sorcerer's elemental spirit: the runtime part of rathena s_elemental (src/common/mmo.hpp) and s_elemental_data
// (src/map/elemental.hpp:76-95), commit 1c33058, GPL-3.0. The rules are in Units/ElementalPort.cs.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.World;

namespace RoServer.Core.Units;

public sealed class Elemental : Companion
{
    // elemental.hpp EL_MODE_*, mmo.hpp e_mode: MD_CANMOVE 0x1, MD_AGGRESSIVE 0x4, MD_ASSIST 0x8, MD_CANATTACK 0x80
    public const int ModePassive = 0x1, ModeAssist = 0x1 | 0x8, ModeAggressive = 0x1 | 0x4 | 0x80;

    public Elemental(int id, Player owner, ElementalData db) : base(id, owner) => Db = db;

    public ElementalData Db { get; }

    // ---- s_elemental (the values elemental_create rolled from the master) ----
    public int Mode { get; set; } = ModePassive;
    public int BaseMaxHp { get; set; }
    public int BaseMaxSp { get; set; }
    public int Atk { get; set; }
    public int Atk2 { get; set; }
    public int MatkBonus { get; set; }
    public int DefBonus { get; set; }
    public int MdefBonus { get; set; }
    public int Flee { get; set; }
    public int Hit { get; set; }
    public int AmotionBase { get; set; }
    /// <summary>life_time: milliseconds left when it was last off a map.</summary>
    public long LifeTime { get; set; }
    /// <summary>elemental_id: the row in the elemental table, 0 until the first save.</summary>
    public int EleId { get; set; }

    // ---- runtime ----
    private int _hp, _sp;
    public override int Hp { get => _hp; internal set => _hp = value; }
    public override int Sp { get => _sp; internal set => _sp = value; }
    /// <summary>summon_timer and the tick it fires at.</summary>
    internal TimerHandle? SummonTimer;
    internal long? SummonDue;
    internal long LastSpDrain, LastThink;
    /// <summary>target_id (the AI's current target) and min_chase.</summary>
    internal int TargetId;
    internal int MinChase;

    public override int Level => Db.Level;
    public override int ClassId => Db.Id;
    public override BlType BlType => BlType.Elem;
    protected override byte ObjectType => 0xa; // NPC_ELEMENTAL_TYPE (clif.cpp:380)
    public override string Name => Db.Name;

    /// <summary>The last natural regen ticks (ed->regen.tick.hp / sp).</summary>
    internal long RegenHpTick, RegenSpTick;

    /// <summary>elemental_get_lifetime.</summary>
    public long Lifetime(long now) => SummonDue is { } due ? Math.Max(0, due - now) : LifeTime;
}
