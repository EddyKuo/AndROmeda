// A monster on a map (rathena mob_data). Ported from rathena (commit 1c33058), GPL-3.0:
//  - mob_spawn_dataset (src/map/mob.cpp:465-498): one Mob per spawned monster, reused on respawn.
//  - status_calc_mob_ normal path (src/map/status.cpp:2775-2819): the status is a copy of the database status.
//  - mob_setstate (src/map/mob.cpp:1820-1836), mob_add_spotted / mob_is_spotted (mob.cpp:111-148),
//    mob_log_damage for players (mob.cpp:2672-2772), get_bosstype (mob.cpp:387-395).
//  - clif_set_unit_idle / clif_spawn_unit / clif_set_unit_walking for BL_MOB (src/map/clif.cpp:1040-1210, 1368), with
//    clif_bl_type's BL_MOB case (clif.cpp:350-363: PC_TYPE for a job sprite, NPC_ABR_TYPE / NPC_BIONIC_TYPE) and the
//    view data md->vd (mob_get_viewdata, mob_set_dynamic_viewdata / mob_free_dynamic_viewdata, mob.cpp:367-433).
// Left out: guardians (master_id and special_state.ai: Units/MobSummons.cs; skills, their delays and loot items: Units/MobSkills.cs), the damage log flags
// other than MDLF_NORMAL (homunculus, pet, self), mobs_level_up (status_calc_mob_ flag 1: its stat changes and its second status_calc_misc).
// Slave speed / mode inheritance and the summon HP are applied after the spawn (Units/MobSummons.cs); the second status_calc_misc
// that flags 2, 4, 8, 16 and 32 cause runs in CalcFirst (status.cpp:2796-2811, 2893).
using System.Text;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

/// <summary>mob.hpp MobSkillState.</summary>
public enum MobSkillState { Idle = 0, Walk, Loot, Dead, Berserk, Angry, Rush, Follow, AnyTarget }

/// <summary>One entry of mob_data::dmglog (MDLF_NORMAL, or MDLF_HOMUN for a homunculus's damage).</summary>
public sealed class MobDamageLogEntry(int charId, long damage, int flag = 0)
{
    /// <summary>mob.hpp e_mob_damagelog_flag MDLF_HOMUN.</summary>
    public const int FlagHomun = 1;
    public int CharId { get; } = charId;
    public long Damage { get; internal set; } = damage;
    /// <summary>s_dmglog::dmg_tanked: damage this player took from the monster's normal attacks (status.cpp:1669-1672).</summary>
    public long DamageTanked { get; internal set; }
    /// <summary>MDLF_NORMAL 0 (the player or the mercenary), MDLF_HOMUN 1.</summary>
    public int Flag { get; } = flag;
}

public sealed class Mob : Unit
{
    public const int DamageLogSize = 20; // map.hpp DAMAGELOG_SIZE

    /// <summary>x, y: where a one-time monster (no spawn line) appears.</summary>
    public Mob(int id, MobData data, SpawnData? spawn, string name, int level, int x = 0, int y = 0)
    {
        Id = id;
        X = x;
        Y = y;
        Data = data;
        Spawn = spawn;
        Name = name;
        SpawnLevel = level;
        Level = data.Level;
        Status = Copy(data.Status);
        Speed = Status.Speed;
        Hp = Status.MaxHp;
        if (spawn is not null)
        {
            CenterX = spawn.X;
            CenterY = spawn.Y;
            // mob_spawn_dataset (mob.cpp:482-483) with npc_parse_mob's size (npc.cpp:5315-5316: SZ_MEDIUM or SZ_BIG)
            if (spawn.Size is SizeSmall or SizeBig) SpecialSize = spawn.Size;
        }
    }

    /// <summary>md->special_state.size: SZ_MEDIUM (1) is a small monster, SZ_BIG (2) a big one (size.hpp e_size).</summary>
    public const int SizeSmall = 1, SizeBig = 2;

    /// <summary>
    /// md->special_state.size (@monstersmall / @monsterbig, the size of a spawn line or of monster(), a summoner's for its
    /// summons). It is drawn with EF_BABYBODY2 / EF_GIANTBODY2 and, with mob_size_influence, changes the stats, exp and
    /// drops. status->size (size_fix) stays the mob_db size.
    /// </summary>
    public int SpecialSize { get; set; }

    /// <summary>EF_BABYBODY2 (421) / EF_GIANTBODY2 (423), script.hpp e_effect: what clif_spawn, clif_move and
    /// clif_getareachar_unit send for a sized monster (clif.cpp:1731-1734, 2104-2107, 5112-5115); 0 for a normal one.</summary>
    public int SizeEffect => SpecialSize == SizeBig ? 423 : SpecialSize == SizeSmall ? 421 : 0;

    /// <summary>md->db: changes with mob_class_change (Units/MobSkills.cs) and back on respawn.</summary>
    public MobData Data { get; internal set; }
    /// <summary>The spawn line this mob comes from; null for one-time mobs (no respawn).</summary>
    public SpawnData? Spawn { get; }
    /// <summary>
    /// The map whose LineMobs list holds this spawn-line monster (md->spawn->m). It respawns there even after a warp
    /// took it to another map (Units/MobWarp.cs, World/Spawner.cs SetDelaySpawn).
    /// </summary>
    public World.MapInstance? SpawnMap { get; internal set; }
    /// <summary>spawn_data.state.dynamic: the line is in its map's moblist (dynamic_mobs, World/MapInstance.DynamicMobs.cs).</summary>
    internal bool DynamicLine { get; init; }
    /// <summary>Set when @reloadnpcfile freed the spawn line while the monster was on another map or between maps.</summary>
    internal volatile bool LineFreed;
    /// <summary>md->areanpc_id: the NPC whose OnTouchNPC ran for this monster's current stay in its area (mob.hpp:374).</summary>
    public int AreaNpcId { get; set; }
    /// <summary>md->npc_event: "NPC::OnLabel" run when it dies (script monster / areamonster); "" for none.</summary>
    public string NpcEvent { get; set; } = "";
    /// <summary>md->guardian_data: set for castle guardians and the castle's Emperium (Social/GuildService.Guardians.cs).</summary>
    public Social.GuardianData? Guardian { get; set; }
    /// <summary>md->state.npc_killmonster: killed by killmonster, so its event does not run.</summary>
    public bool NpcKillMonster { get; set; }
    /// <summary>md->master_id: the unit that summoned it (0 for none). Units/MobSummons.cs.</summary>
    public int MasterId { get; internal set; }
    /// <summary>md->special_state.ai (map.hpp e_mob_ai): the AI of summoned monsters.</summary>
    public MobAiType SpecialAi { get; internal set; }
    /// <summary>MobSummons.Summon: the ABR / bionic HP bar waits until the master's stats are applied.</summary>
    internal bool SummonHpPending { get; set; }
    /// <summary>md->deletetimer: mob_timer_delete for summons with a lifetime.</summary>
    internal TimerHandle? DeleteTimer;

    private MobView? _ownView;
    /// <summary>md->vd: the database view (MobData.View) unless setunitdata changed this monster's own copy.</summary>
    public MobView View => _ownView ?? Data.View;
    /// <summary>mob_set_dynamic_viewdata: from now on this monster has its own copy of the view.</summary>
    internal MobView OwnView() => _ownView ??= Data.View.Copy();
    /// <summary>mob_free_dynamic_viewdata (status_set_viewdata on a class change): back to the database view.</summary>
    internal void FreeOwnView() => _ownView = null;

    /// <summary>md->name: the name written on the spawn line.</summary>
    public string Name { get; internal set; }
    /// <summary>The level written on the spawn line, or -1 (spawn_data::level).</summary>
    public int SpawnLevel { get; }
    public int Level { get; internal set; }
    public StatusData Status { get; private set; }
    public int Hp { get; internal set; }
    public int MaxHp => Status.MaxHp;
    public MobMode Mode => ModeChange(ModeOverride ?? Data.Mode);
    /// <summary>setunitdata UMOB_MODE (md->base_status->mode); null keeps the mob_db mode.</summary>
    public MobMode? ModeOverride { get; set; }
    /// <summary>unit_data.state.ignore_cell_stack_limit (setunitdata UMOB_IGNORE_CELL_STACK_LIMIT).</summary>
    public bool IgnoreCellStackLimit { get; set; }
    public int CenterX { get; internal set; }
    public int CenterY { get; internal set; }
    public override string DisplayName => Name;

    // AI state (mob_data target_id / attacked_id / norm_attacked_id / state / next_walktime ...).
    public int TargetId { get; internal set; }
    public int AttackedId { get; internal set; }
    public int NormAttackedId { get; internal set; }
    public MobSkillState SkillState { get; internal set; }
    /// <summary>md->state.aggressive: angry-mode monsters that were not attacked yet.</summary>
    public bool Aggressive { get; internal set; }
    /// <summary>md->state.provoke_flag: the unit whose Provoke this monster keeps attacking (mob_can_changetarget, MobAi.Target).</summary>
    public int ProvokeFlag { get; internal set; }
    public int AttackedCount { get; internal set; }
    public long NextWalkTime { get; internal set; }
    public long NextThinkTime { get; internal set; }
    public long LastCanMove { get; internal set; }
    public long LastPcNearTime { get; internal set; }
    /// <summary>mob_data::last_skillcheck: set on spawn (mob.cpp:1194); the lazy AI waits MOB_SKILL_INTERVAL after it.</summary>
    public long LastSkillCheck { get; internal set; }
    public long LastLinkTime { get; internal set; }
    /// <summary>When the slave asked its master's actor (another map) for the master's target; null when no answer is
    /// out (Units/MobSummons.cs LinkFarMasterTarget).</summary>
    internal long? FarLinkPostedAt { get; set; }
    public int MoveFailCount { get; internal set; }
    internal TimerHandle? SpawnTimer;
    /// <summary>md-&gt;tomb_nid: the MvP tomb this monster left where it last died (Units/MvpTomb.cs); map actor of the tomb.</summary>
    internal Npc? TombNpc;
    public bool SpawnPending => SpawnTimer is { IsCancelled: false };

    public List<MobDamageLogEntry> DamageLog { get; } = [];

    // Monster skills (Units/MobSkills.cs).
    /// <summary>md->skill_idx: the mob_skill_db row being cast, -1 for none (a script or another skill).</summary>
    public int SkillIdx { get; set; } = -1;
    /// <summary>md->skilldelay[MAX_MOBSKILL]: when each row may be used again.</summary>
    internal readonly long[] SkillDelay = new long[MobSkillDb.MaxMobSkill];
    /// <summary>md->trickcasting: until when NPC_RANDOMMOVE's fake cast lasts.</summary>
    public long TrickCasting { get; internal set; }
    /// <summary>md->can_summon: it summoned once, so its slaves die with it.</summary>
    /// <summary>md->state.can_escape: NPC_RUN / NPC_RANDOMMOVE walks that damage does not stop (unit.cpp:2019-2024).</summary>
    public bool CanEscape { get; internal set; }
    internal bool CanSummon;
    /// <summary>
    /// ud->skill_id as MSC_AFTERSKILL reads it: rathena keeps a monster's skill id after the cast (skill.cpp:5181-5185) and
    /// after a cast cancel, and clears it when the cast fails; kept apart here so Cast.SkillId still means "casting".
    /// </summary>
    public int AfterSkillId { get; internal set; }
    /// <summary>md->lootitems: what a looter picked up (LOOTITEM_SIZE), dropped when it dies.</summary>
    public List<(Items.InventoryItem Item, int MobId)> LootItems { get; } = [];

    /// <summary>SC_MODECHANGE (status_calc_mode, status.cpp:8874-8887): NPC_EMOTION sets, adds and removes mode bits.</summary>
    private MobMode ModeChange(MobMode mode)
    {
        if (Sc.Empty || Sc.Get(MobSkills.ScModeChange) is not { } sce) return mode;
        const int MdMask = 0x000FFFF; // mmo.hpp:274
        var m = (int)mode;
        if (sce.Val2 != 0) m = (m & ~MdMask) | sce.Val2; // Set mode
        if (sce.Val3 != 0) m |= sce.Val3; // Add mode
        if (sce.Val4 != 0) m &= ~sce.Val4; // Del mode
        return (MobMode)Math.Max(m, 0);
    }
    public HashSet<int> Spotted { get; } = [];

    /// <summary>e_mob_bosstype: 2 MVP, 1 mini boss, 0 none.</summary>
    public byte BossType => Data.IsMvp ? (byte)2 : Data.Class == MobClass.Boss ? (byte)1 : (byte)0;

    private static readonly Func<StatusData, object> Clone =
        typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .CreateDelegate<Func<StatusData, object>>();

    /// <summary>memcpy(&amp;md-&gt;status, &amp;md-&gt;db-&gt;status): a field-by-field copy.</summary>
    internal static StatusData Copy(StatusData s)
    {
        var c = (StatusData)Clone(s);
        c.Rhw = new WeaponStatus { Atk = s.Rhw.Atk, Atk2 = s.Rhw.Atk2, Matk = s.Rhw.Matk, Range = s.Rhw.Range, WeaponLevel = s.Rhw.WeaponLevel };
        c.Lhw = new WeaponStatus { Atk = s.Lhw.Atk, Atk2 = s.Lhw.Atk2, Matk = s.Lhw.Matk, Range = s.Lhw.Range, WeaponLevel = s.Lhw.WeaponLevel };
        return c;
    }

    // Ported from rathena src/map/status.cpp:2775-2819, 2859-2893 (commit 1c33058), GPL-3.0
    /// <summary>
    /// status_calc_mob(md, SCO_FIRST): level and a fresh status copy. When status_calc_mob_ needs a custom base status
    /// (CustomStatusFlags: size, guardian, a slave or summon), the size changes apply and status_calc_misc runs again
    /// (SizeInfluence). bc is the map's battle config (null: a plain copy, as in unit tests without one).
    /// </summary>
    internal void CalcFirst(BattleConfig? bc = null)
    {
        Level = SpawnLevel > 0 && SpawnLevel <= JobInfo.MaxLevel ? SpawnLevel : Data.Level;
        Status = Copy(Data.Status);
        if (bc is not null && CustomStatusFlags(bc) != 0) SizeInfluence(Status, SpecialSize, Level, bc);
        Speed = Status.Speed;
        Hp = Status.MaxHp;
        Social.GuardianData.ApplyStatus(this); // status_calc_mob flag&4 (guardians, Emperium)
    }

    // Ported from rathena src/map/status.cpp:2792-2811 (commit 1c33058), GPL-3.0
    /// <summary>
    /// The flags of status_calc_mob_ that make it build a custom base status, and so run status_calc_misc a second time
    /// (status.cpp:2893): 2 size, 4 a guardian with guardup_lv or the Emperium, 8 a slave with slaves_inherit_speed,
    /// 16 a summon with a special AI past AI_ATTACK, 32 a slave with slaves_inherit_mode. Flag 1 (mobs_level_up) is not
    /// ported. Needs MasterId, SpecialAi and Guardian set before the spawn, as mob_spawn has them.
    /// </summary>
    public int CustomStatusFlags(BattleConfig bc)
    {
        var flag = 0;
        if (SpecialSize != 0) flag |= 2;
        if (Guardian is { GuardupLv: > 0 } || Data.Id == Social.GuardianData.EmperiumId) flag |= 4;
        if (bc.Get("slaves_inherit_speed", 3) != 0 && MasterId != 0) flag |= 8;
        if (MasterId != 0 && SpecialAi > MobAiType.Attack) flag |= 16;
        if (MasterId != 0 && bc.Get("slaves_inherit_mode", 4) != 0) flag |= 32;
        return flag;
    }

    // Ported from rathena src/map/status.cpp:2796-2797, 2859-2893 (commit 1c33058), GPL-3.0
    /// <summary>
    /// status_calc_mob_ flag&amp;2 (md->special_state.size set): with mob_size_influence a small monster (SZ_MEDIUM) has half
    /// the HP, SP and base stats (at least 1 each), a big one (SZ_BIG) twice as much. Either way the flag makes
    /// status_calc_mob_ run status_calc_misc again on the copy of the database status (status.cpp:2893), so HIT, FLEE,
    /// DEF2, MDEF2, CRI and the ATK range come from the changed stats, and the ATK range is taken from the database's
    /// already reduced ATK (80% again; rAthena does the same, status_base_atk_min / max read status-&gt;rhw.atk).
    /// </summary>
    internal static void SizeInfluence(StatusData s, int size, int level, BattleConfig bc)
    {
        if (bc.Get("mob_size_influence", 0) != 0)
        {
            if (size == SizeSmall)
            {
                s.MaxHp = Math.Max(s.MaxHp / 2, 1);
                s.MaxSp = Math.Max(s.MaxSp / 2, 1);
                s.Str = Math.Max(s.Str / 2, 1);
                s.Agi = Math.Max(s.Agi / 2, 1);
                s.Vit = Math.Max(s.Vit / 2, 1);
                s.Int = Math.Max(s.Int / 2, 1);
                s.Dex = Math.Max(s.Dex / 2, 1);
                s.Luk = Math.Max(s.Luk / 2, 1);
            }
            else if (size == SizeBig)
            {
                s.MaxHp = (int)Math.Min(s.MaxHp * 2L, int.MaxValue); // uint32 in rAthena; ro_server keeps HP in an int
                s.MaxSp *= 2;
                s.Str *= 2;
                s.Agi *= 2;
                s.Vit *= 2;
                s.Int *= 2;
                s.Dex *= 2;
                s.Luk *= 2;
            }
        }
        MobDb.CalcMisc(s, level, bc); // status_calc_misc(md, status, md->level)
    }

    // Ported from rathena src/map/mob.cpp:1820-1836 (commit 1c33058), GPL-3.0
    /// <summary>mob_setstate.</summary>
    public void SetState(MobSkillState state)
    {
        switch (state)
        {
            case MobSkillState.Berserk:
            case MobSkillState.Angry:
                SkillState = Aggressive ? MobSkillState.Angry : MobSkillState.Berserk;
                break;
            case MobSkillState.Rush:
            case MobSkillState.Follow:
                SkillState = Aggressive ? MobSkillState.Follow : MobSkillState.Rush;
                break;
            default:
                Aggressive = (Mode & MobMode.Angry) != 0;
                SkillState = state;
                break;
        }
    }

    // Ported from rathena src/map/mob.cpp:2672-2772 (commit 1c33058), GPL-3.0
    /// <summary>mob_log_damage for a player source (MDLF_NORMAL).</summary>
    public void LogDamage(int charId, long damage, int flag = 0, long tanked = 0)
    {
        if (damage < 0 || tanked < 0 || charId == 0) return;
        static long Add(long a, long b) => b > long.MaxValue - a ? long.MaxValue : a + b; // util::safe_addition_cap
        foreach (var e in DamageLog)
            if (e.CharId == charId && e.Flag == flag)
            {
                e.Damage = Add(e.Damage, damage);
                e.DamageTanked = Add(e.DamageTanked, tanked);
                return;
            }
        if (DamageLog.Count == DamageLogSize) DamageLog.RemoveAt(0); // drop the oldest
        DamageLog.Add(new MobDamageLogEntry(charId, damage, flag) { DamageTanked = tanked });
    }

    // Ported from rathena src/map/clif.cpp:350-363 (commit 1c33058), GPL-3.0
    /// <summary>clif_bl_type for BL_MOB.</summary>
    private byte ObjectType => View.PcSprite ? (byte)0x0 // PC_TYPE
        : SpecialAi == MobAiType.Abr ? (byte)0xd // NPC_ABR_TYPE
        : SpecialAi == MobAiType.Bionic ? (byte)0xe // NPC_BIONIC_TYPE
        : (byte)0x5; // NPC_MOB_TYPE

    private ZcNotifyStandentry Idle()
    {
        var vd = View;
        var look = vd.Look;
        return new()
        {
            Objecttype = ObjectType,
            Aid = (uint)Id,
            Gid = 0,
            Speed = (short)Speed,
            BodyState = (short)Sc.Opt1,
            HealthState = (short)Sc.Opt2,
            EffectState = Sc.Option,
            Job = (short)look[MobView.LookBase],
            Head = (ushort)look[MobView.LookHair],
            Weapon = (uint)look[MobView.LookWeapon],
            Shield = (uint)look[MobView.LookShield],
            Accessory = (ushort)look[MobView.LookHeadBottom],
            Accessory2 = (ushort)look[MobView.LookHeadTop],
            Accessory3 = (ushort)look[MobView.LookHeadMid],
            Headpalette = (short)look[MobView.LookHairColor],
            Bodypalette = (short)look[MobView.LookClothesColor],
            Robe = (ushort)look[MobView.LookRobe],
            Virtue = Sc.Opt3,
            Sex = (byte)vd.Sex,
            PosDir = new Pos((ushort)X, (ushort)Y, (byte)Dir),
            XSize = 0,
            YSize = 0,
            State = (byte)(IsDead ? 1 : 0),
            Clevel = (short)Level, // client_limit_unit_lv 0: the real level
            MaxHp = ShowHp ? MaxHp : -1,
            Hp = ShowHp ? Hp : -1,
            IsBoss = BossType,
            Body = (ushort)look[MobView.LookBody2], // PACKETVER >= 20231220
            UnitName = Encoding.Latin1.GetBytes(Name.Length > 23 ? Name[..23] : Name),
            Guid = (uint)(Guardian?.GuildId ?? 0), // status_get_guild_id: guardian_data->guild_id
            GEmblemVer = (short)(Guardian?.EmblemId ?? 0), // status_get_emblem_id
        };
    }

    /// <summary>monster_hp_bars_info: damaged monsters send their HP (clif.cpp:1164-1171).</summary>
    private bool ShowHp => HpBars && Hp < MaxHp;
    /// <summary>battle_config.monster_hp_bars_info (default yes); set by the spawner from the battle config.</summary>
    public bool HpBars { get; set; } = true;

    public override IPacket AppearPacket(long now, bool spawned)
    {
        var i = Idle();
        if (IsWalking)
            return new ZcNotifyMoveentry
            {
                Objecttype = i.Objecttype, Aid = i.Aid, Gid = i.Gid, Speed = i.Speed, BodyState = i.BodyState, HealthState = i.HealthState,
                EffectState = i.EffectState, Job = i.Job, Head = i.Head, Weapon = i.Weapon, Shield = i.Shield, Accessory = i.Accessory,
                MoveStartTime = (uint)now, Accessory2 = i.Accessory2, Accessory3 = i.Accessory3, Headpalette = i.Headpalette,
                Bodypalette = i.Bodypalette, Robe = i.Robe, Virtue = i.Virtue, Sex = i.Sex,
                MoveData = new Pos2((ushort)X, (ushort)Y, (ushort)ToX, (ushort)ToY, 8, 8), Body = i.Body,
                Clevel = i.Clevel, MaxHp = i.MaxHp, Hp = i.Hp, IsBoss = i.IsBoss, UnitName = i.UnitName, Guid = i.Guid, GEmblemVer = i.GEmblemVer,
            };
        if (spawned)
            return new ZcNotifyNewentry
            {
                Objecttype = i.Objecttype, Aid = i.Aid, Gid = i.Gid, Speed = i.Speed, BodyState = i.BodyState, HealthState = i.HealthState,
                EffectState = i.EffectState, Job = i.Job, Head = i.Head, Weapon = i.Weapon, Shield = i.Shield, Accessory = i.Accessory,
                Accessory2 = i.Accessory2, Accessory3 = i.Accessory3, Headpalette = i.Headpalette, Bodypalette = i.Bodypalette,
                Robe = i.Robe, Virtue = i.Virtue, Sex = i.Sex, PosDir = i.PosDir, Body = (short)i.Body,
                Clevel = i.Clevel, MaxHp = i.MaxHp, Hp = i.Hp, IsBoss = i.IsBoss, UnitName = i.UnitName, Guid = i.Guid, GEmblemVer = i.GEmblemVer,
            };
        return i;
    }
}

public static class MobBattleUnit
{
    extension(BattleUnit)
    {
        /// <summary>The monster side of a battle formula (status_get_* for BL_MOB).</summary>
        public static BattleUnit Of(Mob m) =>
            new(m, BlType.Mob, m.Status, m.Level, m.Data.Race, m.Status.DefEle, m.Status.EleLv, m.Status.Size, m.TargetCount) // status_get_element: status->def_ele / ele_lv (SC_FREEZE, SC_STONE, ...)
            {
                Mode = (uint)m.Mode,
                DamageTaken = m.Data.DamageTaken,
            };
    }
}
