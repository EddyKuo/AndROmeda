// A player's homunculus: what rathena keeps in s_homunculus (src/common/mmo.hpp:494-526) and the
// runtime part of homun_data (src/map/homunculus.hpp:87-100). The rules are in Units/HomunculusPort.cs.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.World;

namespace RoServer.Core.Units;

/// <summary>e_hom_state (homunculus.hpp:75-79).</summary>
public enum HomState : byte { Active = 0, Rest = 1, Morph = 2 }

public sealed class Homunculus : Companion
{
    public Homunculus(int id, Player owner, HomunculusData db) : base(id, owner) => Db = db;

    /// <summary>homunculusDB: the entry of the base class (homun_search also finds it by its evolution class).</summary>
    public HomunculusData Db { get; internal set; }

    // ---- s_homunculus (saved) ----
    /// <summary>hom_id; 0 until the first save gives it a row.</summary>
    public int HomunId { get; set; }
    public int Class { get; set; }
    public int PrevClass { get; set; }
    public string HomName { get; set; } = "";
    public int HomLevel { get; set; } = 1;
    public long Exp { get; set; }
    /// <summary>0..100000 (the client shows intimacy / 100).</summary>
    public int Intimacy { get; set; }
    public int Hunger { get; set; }
    /// <summary>Stats times 10, as rathena stores them.</summary>
    public int Str10 { get; set; }
    public int Agi10 { get; set; }
    public int Vit10 { get; set; }
    public int Int10 { get; set; }
    public int Dex10 { get; set; }
    public int Luk10 { get; set; }
    /// <summary>hom.max_hp / hom.max_sp before skill bonuses.</summary>
    public int BaseMaxHp { get; set; }
    public int BaseMaxSp { get; set; }
    public int SkillPoints { get; set; }
    public bool RenameFlag { get; set; }
    public HomState Vaporize { get; set; }
    public bool Autofeed { get; set; }
    /// <summary>hskill: skill id to level. A skill the tree unlocked but no point went into yet has level 0.</summary>
    public Dictionary<int, int> Skills { get; } = new();

    /// <summary>str_value .. luk_value (APPLY_HOMUN_LEVEL_STATWEIGHT: level / 10 in Renewal, the same for every stat).</summary>
    public int StatWeight { get; set; }

    // ---- runtime ----
    private int _hp, _sp;
    public override int Hp { get => _hp; internal set => _hp = value; }
    public override int Sp { get => _sp; internal set => _sp = value; }
    /// <summary>HP and SP as loaded from the database (before the status calculation caps them).</summary>
    public void SetVitals(int hp, int sp) => (_hp, _sp) = (hp, sp);
    /// <summary>exp_next: exp to the next level from exp_homun.yml (0 past the table).</summary>
    public long ExpNext { get; internal set; }
    /// <summary>regen.tick (natural heal); 0 until the first heal tick sees the homunculus.</summary>
    internal long RegenHpTick, RegenSpTick;
    internal TimerHandle? HungryTimer;
    /// <summary>hd->scd: skill id to the tick its cooldown ends (skill_blockhomun_start; Units/HomunSkillTree.cs).</summary>
    public Dictionary<int, long> SkillCooldowns { get; } = new();
    /// <summary>The game data hom_alloc ran with; the skill tree and the skill list read it (homunculusDB, skill_db).</summary>
    internal GameData? Data;
    /// <summary>When the hunger timer fires; kept while the owner changes maps so the timer can move with it.</summary>
    internal long? HungryDue;
    /// <summary>homunculus.spiritball (homun S spheres, mmo.hpp:524); not saved by the char server.</summary>
    public int SpiritBall { get; internal set; }
    /// <summary>hskill[].flag SKILL_FLAG_TMP_COMBO: shown as a self skill in the list while a combo is open (skill.cpp:2357-2371).</summary>
    internal HashSet<int> ComboSkills { get; } = new();
    /// <summary>base_status.speed: copied from the master on SCO_FIRST (status_calc_homunculus_).</summary>
    internal int BaseSpeed { get; set; } = 150;

    public override int Level => HomLevel;
    public override int ClassId => Class;
    public override BlType BlType => BlType.Hom;
    protected override byte ObjectType => 0x8; // HOMUN_TYPE
    public override string Name => HomName;

    /// <summary>hom_is_active: not vaporized and alive.</summary>
    public bool IsActive => Vaporize == HomState.Active && Hp > 0;

    /// <summary>A copy of the saved part (for the save snapshot).</summary>
    public Homunculus CloneForSave()
    {
        var c = new Homunculus(Id, Owner, Db)
        {
            HomunId = HomunId, Class = Class, PrevClass = PrevClass, HomName = HomName, HomLevel = HomLevel, Exp = Exp,
            Intimacy = Intimacy, Hunger = Hunger, Str10 = Str10, Agi10 = Agi10, Vit10 = Vit10, Int10 = Int10, Dex10 = Dex10,
            Luk10 = Luk10, BaseMaxHp = BaseMaxHp, BaseMaxSp = BaseMaxSp, SkillPoints = SkillPoints, RenameFlag = RenameFlag,
            Vaporize = Vaporize, Autofeed = Autofeed, StatWeight = StatWeight,
        };
        c._hp = _hp;
        c._sp = _sp;
        foreach (var (k, v) in Skills) c.Skills[k] = v;
        return c;
    }
}
