// What homunculi and mercenaries share: a unit that belongs to a player, fights with a status block of
// its own and is shown with an NPC-style appear packet (rathena homun_data / s_mercenary_data, both
// with a master and a battle_status).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - clif.cpp:1040-1210 clif_set_unit_idle / clif_set_unit_walking / clif_spawn_unit for BL_HOM and BL_MER
//    (objecttype from clif_bl_type 2026-2070, level from clif_setlevel 1024-1035, no HP bar, no size)
//  - clif.cpp:9984-10022 clif_name (ZC_ACK_REQNAMEALL_NPC with the homunculus or mercenary name)
using System.Text;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public abstract class Companion : Unit
{
    /// <summary>MD_CANMOVE | MD_CANATTACK: the mode status_calc_homunculus_ / status_calc_mercenary_ set.</summary>
    public const uint CompanionMode = 0x1 | 0x80;

    protected Companion(int id, Player owner)
    {
        Id = id;
        Owner = owner;
    }

    /// <summary>hd->master / md->master.</summary>
    public Player Owner { get; }
    /// <summary>battle_status after the last status calculation.</summary>
    public StatusData Status { get; internal set; } = new();
    public abstract int Hp { get; internal set; }
    public abstract int Sp { get; internal set; }
    public int MaxHp => Status.MaxHp;
    public int MaxSp => Status.MaxSp;
    public abstract int Level { get; }
    /// <summary>The class shown to clients (view data look[LOOK_BASE]).</summary>
    public abstract int ClassId { get; }
    public abstract BlType BlType { get; }
    /// <summary>clif_bl_type: HOMUN_TYPE 0x8, MERSOL_TYPE 0x9.</summary>
    protected abstract byte ObjectType { get; }
    public abstract string Name { get; }
    public override string DisplayName => Name;

    /// <summary>
    /// The owner's client sent a move or attack order for this unit (CZ_REQUEST_MOVENPC / ACTNPC / MOVETOOWNER).
    /// From then on the client's AI drives it and the server-side fallback AI (Units/CompanionAi.cs) stays out.
    /// </summary>
    public bool ClientControlled { get; internal set; }

    /// <summary>ud->masterteleport_timer (unit_check_start_teleport_timer).</summary>
    internal TimerHandle? MasterTeleportTimer;
    /// <summary>The fallback AI timer while the unit is on a map.</summary>
    internal TimerHandle? AiTimer;

    public byte[] NameBytes => NameField(Name);

    internal static byte[] NameField(string name)
    {
        var b = Encoding.Latin1.GetBytes(name);
        return b.Length > 23 ? b[..23] : b;
    }

    private ZcNotifyStandentry Idle() => new()
    {
        Objecttype = ObjectType,
        Aid = (uint)Id,
        Gid = 0,
        Speed = (short)Speed,
        Job = (short)ClassId,
        PosDir = new Pos((ushort)X, (ushort)Y, (byte)Dir),
        XSize = 0,
        YSize = 0,
        State = (byte)(IsDead ? 1 : 0),
        Clevel = (short)Level,
        MaxHp = -1, // monster_hp_bars_info is for BL_MOB only
        Hp = -1,
        UnitName = NameBytes,
    };

    public override IPacket AppearPacket(long now, bool spawned)
    {
        var i = Idle();
        if (IsWalking)
            return new ZcNotifyMoveentry
            {
                Objecttype = i.Objecttype, Aid = i.Aid, Gid = i.Gid, Speed = i.Speed, Job = i.Job, MoveStartTime = (uint)now,
                MoveData = new Pos2((ushort)X, (ushort)Y, (ushort)ToX, (ushort)ToY, 8, 8),
                Clevel = i.Clevel, MaxHp = -1, Hp = -1, UnitName = i.UnitName,
            };
        if (spawned)
            return new ZcNotifyNewentry
            {
                Objecttype = i.Objecttype, Aid = i.Aid, Gid = i.Gid, Speed = i.Speed, Job = i.Job, PosDir = i.PosDir,
                Clevel = i.Clevel, MaxHp = -1, Hp = -1, UnitName = i.UnitName,
            };
        return i;
    }

    /// <summary>clif_name for BL_HOM / BL_MER.</summary>
    public ZcAckReqnameallNpc NamePacket() => new() { Gid = Id, GroupId = UnitGroupId, UnitName = NameBytes, Title = Title }; // ud->group_id, ud->title
}

public static class CompanionBattleUnit
{
    extension(BattleUnit)
    {
        /// <summary>The homunculus or mercenary side of a battle formula (status_get_* for BL_HOM / BL_MER).</summary>
        public static BattleUnit Of(Companion c) =>
            new(c, c.BlType, c.Status, c.Level, c.Status.Race, c.Status.DefEle, c.Status.EleLv, c.Status.Size, c.TargetCount)
            {
                Mode = Companion.CompanionMode,
            };
    }
}
