// A pet out of its egg (rathena pet_data) and its saved data (s_pet). Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/common/mmo.hpp struct s_pet; src/map/pet.hpp pet_data, e_pet_intimate_level, e_pet_hungry,
//    pet_data::get_pet_walk_speed.
//  - clif_set_unit_idle / clif_set_unit_walking for BL_PET (src/map/clif.cpp:376-377 NPC_PET_TYPE, 1028-1034 no
//    level, 1085-1185 the fields), status_set_viewdata BL_PET (src/map/status.cpp:9475-9491: hair style and the
//    accessory's view id on LOOK_HEAD_BOTTOM).
// Left out: loot, autobonus, support skills and recovery (pet_status_support is off by default), pet attacks.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

/// <summary>s_pet: what is saved in the pet table. A plain copyable record (snapshots for saving).</summary>
public sealed class PetRecord
{
    public int PetId { get; set; }
    public int AccountId { get; set; }
    public int CharId { get; set; }
    /// <summary>class_: the monster id.</summary>
    public int Class { get; set; }
    public string Name { get; set; } = "";
    public int Level { get; set; }
    public int EggId { get; set; }
    /// <summary>The accessory item id, 0 for none.</summary>
    public int Equip { get; set; }
    public int Intimate { get; set; }
    public int Hungry { get; set; }
    public bool RenameFlag { get; set; }
    /// <summary>true while the pet is in its egg.</summary>
    public bool Incubate { get; set; }
    public bool Autofeed { get; set; }
    /// <summary>
    /// The write version (pet.version, written for ro_server): <see cref="ForWrite"/> raises it, and the store only
    /// applies a copy newer than what it has.
    /// </summary>
    public long Version { get; set; }

    public PetRecord Clone() => (PetRecord)MemberwiseClone();

    /// <summary>
    /// A copy to write, with the next version. Call on the owner's map queue, at the moment the state is taken:
    /// the versions then follow the order of the changes, whatever order the writes reach the database in.
    /// </summary>
    public PetRecord ForWrite()
    {
        Version++;
        return Clone();
    }
}

/// <summary>e_pet_intimate_level / e_pet_hungry (pet.hpp).</summary>
public static class PetLevels
{
    public const int IntimateNone = 0, IntimateAwkward = 1, IntimateShy = 100, IntimateNeutral = 250,
        IntimateCordial = 750, IntimateLoyal = 910, IntimateMax = 1000;
    public const int HungryNone = 0, HungryVeryHungry = 10, HungryHungry = 25, HungryNeutral = 75,
        HungrySatisfied = 90, HungryStuffed = 100;
}

/// <summary>pet_data: the pet unit that follows its owner.</summary>
public sealed class Pet : Unit
{
    public Pet(int id, Player master, PetRecord record, MobData mob, PetData db)
    {
        Id = id;
        Master = master;
        Record = record;
        Mob = mob;
        Db = db;
    }

    public Player Master { get; }
    /// <summary>pd->pet.</summary>
    public PetRecord Record { get; }
    /// <summary>pd->db (the monster).</summary>
    public MobData Mob { get; internal set; }
    /// <summary>pd->get_pet_db().</summary>
    public PetData Db { get; internal set; }
    public StatusData Status { get; internal set; } = new();
    /// <summary>rate_fix: support rate modified by intimacy (1000 = 100%).</summary>
    public int RateFix { get; internal set; }
    public override string DisplayName => Record.Name;

    // timers and AI state (pet_hungry_timer, target_id, move_fail_count, next_walktime, last_thinktime)
    internal TimerHandle? HungryTimer;
    /// <summary>When pet_hungry runs next (kept across map changes, rathena's timer is global).</summary>
    public long HungryDue { get; internal set; }
    internal TimerHandle? AiTimer;
    public int TargetId { get; internal set; }
    public int MoveFailCount { get; internal set; }
    public long NextWalkTime { get; internal set; }
    public long LastThinkTime { get; internal set; }

    /// <summary>battle_config.pet_hair_style (default 100), set when the pet is created.</summary>
    public int HairStyle { get; internal set; } = 100;
    /// <summary>vd.look[LOOK_HEAD_BOTTOM]: the accessory's view id, else its item id, 0 without one.</summary>
    public int AccessoryLook { get; internal set; }

    /// <summary>e_mob_bosstype of the monster (pd->db->get_bosstype()).</summary>
    public byte BossType => Mob.IsMvp ? (byte)2 : Mob.Class == MobClass.Boss ? (byte)1 : (byte)0;

    private ZcNotifyStandentry Idle() => new()
    {
        Objecttype = 7, // NPC_PET_TYPE (clif_bl_type: the view is a monster, not a job)
        Aid = (uint)Id,
        Gid = 0,
        Speed = (short)Speed,
        Job = (short)Record.Class,
        Head = (ushort)HairStyle,
        Accessory = (ushort)AccessoryLook,
        PosDir = new Pos((ushort)X, (ushort)Y, (byte)Dir),
        XSize = 0,
        YSize = 0,
        Clevel = 0, // clif_setlevel: pets have no level
        MaxHp = -1,
        Hp = -1,
        IsBoss = BossType,
        UnitName = Encoding.Latin1.GetBytes(Record.Name.Length > 23 ? Record.Name[..23] : Record.Name),
    };

    public override IPacket AppearPacket(long now, bool spawned)
    {
        var i = Idle();
        if (IsWalking)
            return new ZcNotifyMoveentry
            {
                Objecttype = i.Objecttype, Aid = i.Aid, Gid = i.Gid, Speed = i.Speed, Job = i.Job, Head = i.Head, Accessory = i.Accessory,
                MoveStartTime = (uint)now, MoveData = new Pos2((ushort)X, (ushort)Y, (ushort)ToX, (ushort)ToY, 8, 8),
                Clevel = i.Clevel, MaxHp = i.MaxHp, Hp = i.Hp, IsBoss = i.IsBoss, UnitName = i.UnitName,
            };
        if (spawned)
            return new ZcNotifyNewentry
            {
                Objecttype = i.Objecttype, Aid = i.Aid, Gid = i.Gid, Speed = i.Speed, Job = i.Job, Head = i.Head, Accessory = i.Accessory,
                PosDir = i.PosDir, Clevel = i.Clevel, MaxHp = i.MaxHp, Hp = i.Hp, IsBoss = i.IsBoss, UnitName = i.UnitName,
            };
        return i;
    }
}
