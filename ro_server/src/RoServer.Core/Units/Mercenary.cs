// A player's mercenary: what rathena keeps in s_mercenary (src/common/mmo.hpp:528-536) and the runtime
// part of s_mercenary_data (src/map/mercenary.hpp:60-75). The rules are in Units/MercenaryPort.cs.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.World;

namespace RoServer.Core.Units;

/// <summary>e_MercGuildType (mercenary.hpp:30-35).</summary>
public enum MercGuild { None, Archer, Spear, Sword }

/// <summary>The mercenary guild counters rathena keeps on the character (mercenary_owner table).</summary>
public sealed class MercenaryOwner
{
    public int ArchCalls { get; set; }
    public int ArchFaith { get; set; }
    public int SpearCalls { get; set; }
    public int SpearFaith { get; set; }
    public int SwordCalls { get; set; }
    public int SwordFaith { get; set; }

    public MercenaryOwner Clone() => (MercenaryOwner)MemberwiseClone();
}

public sealed class Mercenary : Companion
{
    public Mercenary(int id, Player owner, MercenaryData db) : base(id, owner) => Db = db;

    public MercenaryData Db { get; }

    // ---- s_mercenary (saved) ----
    /// <summary>mercenary_id; 0 until the first save gives it a row.</summary>
    public int MercId { get; set; }
    public int KillCount { get; set; }
    /// <summary>life_time: milliseconds left on the contract when it was last stopped (saved, loaded).</summary>
    public long LifeTime { get; set; }

    // ---- runtime ----
    private int _hp, _sp;
    public override int Hp { get => _hp; internal set => _hp = value; }
    public override int Sp { get => _sp; internal set => _sp = value; }
    /// <summary>HP and SP as loaded from the database (before the status calculation caps them).</summary>
    public void SetVitals(int hp, int sp) => (_hp, _sp) = (hp, sp);
    /// <summary>contract_timer and the tick it fires at (moves with the owner between maps).</summary>
    internal TimerHandle? ContractTimer;
    internal long? ContractDue;
    /// <summary>scd: skill id -> when its cooldown ends (map clock), skill_blockmerc_start / _end (Skills/MercenarySkills.cs).</summary>
    public Dictionary<int, long> SkillCooldowns { get; } = new();
    /// <summary>mercenary.scd: (skill, ms left) as mercenary_save keeps them, and as a load hands them to the spawn
    /// (mercenary_recv_data -> skill_blockmerc_start, mercenary.cpp:416-419).</summary>
    public List<(int Skill, long Tick)> SavedCooldowns { get; } = new();
    /// <summary>devotion_flag: the mercenary has ML_DEVOTION on its master.</summary>
    public bool DevotionFlag { get; set; }
    /// <summary>The speed status_calc_mercenary took from the master (b_status speed), before status changes.</summary>
    internal int BaseSpeed;

    /// <summary>regen.tick.hp / .sp (status_natural_heal).</summary>
    internal long RegenHpTick, RegenSpTick;

    public override int Level => Db.Level;
    public override int ClassId => Db.Id;
    public override BlType BlType => BlType.Mer;
    protected override byte ObjectType => 0x9; // MERSOL_TYPE
    public override string Name => Db.Name;

    /// <summary>mercenary_get_guild.</summary>
    public MercGuild Guild => Db.Id switch
    {
        >= MercenaryDb.Archer01 and <= MercenaryDb.Archer10 => MercGuild.Archer,
        >= MercenaryDb.Lancer01 and <= MercenaryDb.Lancer10 => MercGuild.Spear,
        >= MercenaryDb.Swordman01 and <= MercenaryDb.Swordman10 => MercGuild.Sword,
        _ => MercGuild.None,
    };

    /// <summary>mercenary_get_lifetime: milliseconds left on the running contract (the saved value when it is not running).</summary>
    public long Lifetime(long now) => ContractDue is { } due ? Math.Clamp(due - now, 0, LifeTime) : LifeTime;

    /// <summary>A copy of the saved part (for the save snapshot); LifeTime is the time left at now.</summary>
    public Mercenary CloneForSave(long now)
    {
        var c = new Mercenary(Id, Owner, Db) { MercId = MercId, KillCount = KillCount, LifeTime = Lifetime(now) };
        c._hp = _hp;
        c._sp = _sp;
        // mercenary_save: the cooldowns still running, as the time left (mercenary.cpp:239-256)
        foreach (var (skill, until) in SkillCooldowns)
            if (until - now > 0) c.SavedCooldowns.Add((skill, until - now));
        c.SavedCooldowns.AddRange(SavedCooldowns); // loaded but not on a map yet
        return c;
    }
}
