// What the unit script commands do to players, monsters and NPCs. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp getexp 11142-11183, setpcblock / getpcblock 18964-18988, getunitdata 19065-19393 (the BL_MOB
//    and BL_NPC parts), setunitdata 19398-19861 (BL_MOB and BL_NPC), unitkill 20061-20069, unittalk 20216-20244,
//    setcell 20631-20651, progressbar / progressbar_npc 22520-22602, pushpc 22604-22641, npcskill 23286-23344,
//    makeitem / makeitem2 8165-8344, playBGM / playBGMall 15226-15276, navigateto 24491-24521,
//    rentalcountitem 7427-7471 with script_countitem_sub 7290-7330 (the rental branch)
//  - src/map/clif.cpp clif_progressbar 11294-11305, clif_progressbar_abort 11308-11318, clif_parse_progressbar
//    11322-11350, clif_progressbar_npc 11355-11373, clif_disp_overhead_ (unittalk), clif_playBGM 9652-9668,
//    clif_navigateTo 21462-21496; the PCBLOCK_* checks in clif_parse_* (MapServer) and battle_check_target
//  - src/map/status.cpp status_calc_npc_ (npcskill), status_set_hp; src/map/npc.cpp npc_setclass;
//    src/map/itemdb.cpp itemdb_isidentified
//
// Left out: getunitdata / setunitdata for homunculi, pets, mercenaries and elementals; the monster fields no script in
// npc/ uses (setunitdata UMOB_MAXHP, UMOB_MAPID, UMOB_AI, UMOB_SCOPTION, stats, look values; getunitdata UMOB_MASTERAID,
// UMOB_MAPID, UMOB_AI, UMOB_SCOPTION and the look values); NPC walking for UNPC_X / UNPC_Y (the NPC is moved at once);
// the progress bar shown again to players who come into sight; the close button for an open message window when a
// progress bar is cancelled; the SQL npclog table (logmes goes to NpcLog); makeitem3 / makeitem4 random options.
using System.Runtime.CompilerServices;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.GameConstants;

namespace RoServer.Core.Units;

public static partial class ScriptUnits
{
    // e_pcblock_action_flag (script.hpp:2220-2234)
    public const int PcBlockMove = 0x001, PcBlockAttack = 0x002, PcBlockSkill = 0x004, PcBlockUseItem = 0x008, PcBlockChat = 0x010,
        PcBlockImmune = 0x020, PcBlockSitStand = 0x040, PcBlockCommands = 0x080, PcBlockNpcClick = 0x100, PcBlockEmotion = 0x200,
        PcBlockEquip = 0x400, PcBlockAll = 0x7FF;

    /// <summary>MAX_REFINE (mmo.hpp).</summary>

    /// <summary>The player state these commands keep: sd->state.block_action, sd->progressbar, sd->state.workinprogress.</summary>
    private sealed class State
    {
        public int Block;
        public int ProgressNpc;
        public long ProgressTimeout;
        public bool WorkInProgress;
        public TaskCompletionSource<bool>? Wait;
        /// <summary>sd->npc_item_flag set by enable_items / disable_items (null: the battle config default).</summary>
        public bool? ItemUse;
    }

    private static readonly ConditionalWeakTable<Player, State> States = new();

    private static State Of(Player p) => States.GetValue(p, _ => new State());

    /// <summary>sd->state.block_action.</summary>
    public static int BlockOf(Player p) => States.TryGetValue(p, out var s) ? s.Block : 0;

    /// <summary>setpcblock: set or clear bits.</summary>
    public static void SetBlock(Player p, int flags, bool on)
    {
        var s = Of(p);
        lock (s) s.Block = on ? s.Block | flags : s.Block & ~flags;
    }

    /// <summary>pc_hasprogress: a progress bar (or progressbar_npc) keeps the player busy.</summary>
    public static bool HasProgress(Player p) => States.TryGetValue(p, out var s) && (s.ProgressNpc != 0 || s.WorkInProgress);

    /// <summary>sd->state.workinprogress for a skill menu: WIP_DISABLE_ALL while the Warp Portal list is open
    /// (clif_skill_warppoint, clif.cpp:6275-6279), WIP_DISABLE_NONE on its answer or a warp (clif.cpp:13159, pc.cpp:6953).</summary>
    public static void SetWorkInProgress(Player p, bool on)
    {
        if (!on && !States.TryGetValue(p, out _)) return;
        var s = Of(p);
        lock (s) s.WorkInProgress = on;
    }

    /// <summary>Where logmes lines go (rathena log_npc; the SQL table is not kept).</summary>
    public static Action<string> NpcLog { get; set; } = line => Console.WriteLine($"npclog: {line}");

    // ---- progressbar

    /// <summary>progressbar: sd->progressbar, WIP_DISABLE_ALL and ZC_PROGRESS; the task ends on CZ_PROGRESS (true when the time was up).</summary>
    public static Task<bool> StartProgress(Player p, int npcId, int color, int seconds, long now)
    {
        var s = Of(p);
        TaskCompletionSource<bool> wait;
        lock (s)
        {
            s.Wait?.TrySetResult(false);
            s.ProgressNpc = npcId;
            s.ProgressTimeout = now + seconds * 1000L;
            s.WorkInProgress = true;
            s.Wait = wait = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        p.Send(new ZcProgress { Color = (uint)color, Time = (uint)seconds });
        return wait.Task;
    }

    /// <summary>clif_parse_progressbar: the client says the bar is full (or was cancelled before its time).</summary>
    public static void ProgressDone(Player p, long now)
    {
        if (!States.TryGetValue(p, out var s)) return;
        TaskCompletionSource<bool>? wait;
        bool closing;
        lock (s)
        {
            if (s.ProgressNpc == 0) return; // No progressbar active, ignore it
            closing = now < s.ProgressTimeout; // Check if the progress was canceled
            s.ProgressNpc = 0;
            s.ProgressTimeout = 0;
            s.WorkInProgress = false;
            wait = s.Wait;
            s.Wait = null;
        }
        PlayerIdle.Touch(p, PlayerIdle.NpcProgress); // clif.cpp:11346-11348
        wait?.TrySetResult(!closing); // npc_scriptcont(sd, npc_id, closing)
    }

    /// <summary>clif_progressbar_abort (walking, using an item, being hit): the client then answers with CZ_PROGRESS.</summary>
    public static bool AbortProgress(Player p)
    {
        if (!States.TryGetValue(p, out var s) || s.ProgressNpc == 0) return false;
        p.Send(new ZcProgressCancel());
        return true;
    }

    /// <summary>The player logs out: a waiting progressbar ends as cancelled.</summary>
    public static void Forget(Player p)
    {
        if (States.TryGetValue(p, out var s)) lock (s) { s.Wait?.TrySetResult(false); s.Wait = null; }
    }

    /// <summary>progressbar_npc, first call: the attached player is blocked, the bar is shown over the NPC to the area.</summary>
    public static void StartNpcProgress(MapInstance map, Npc nd, Player? sd, int color, int seconds)
    {
        if (sd is not null)
        {
            var s = Of(sd);
            lock (s)
            {
                s.WorkInProgress = true;
                s.Block |= PcBlockMove | PcBlockAttack | PcBlockSkill;
            }
        }
        nd.ProgressTimeout = map.Now + seconds * 1000L;
        nd.ProgressColor = color;
        // clif_progressbar_npc_area: client_tick((timeout - now) / 1000)
        map.SendArea(nd.X, nd.Y, new ZcProgressActor { Gid = (uint)nd.Id, Color = (uint)color, Time = (uint)seconds }, nd);
    }

    /// <summary>progressbar_npc, second call (after the sleep): the player's restrictions are removed.</summary>
    public static void EndNpcProgress(Npc nd, Player? sd)
    {
        if (sd is not null)
        {
            var s = Of(sd);
            lock (s)
            {
                s.WorkInProgress = false;
                s.Block &= ~(PcBlockMove | PcBlockAttack | PcBlockSkill);
            }
        }
        nd.ProgressTimeout = 0;
        nd.ProgressColor = 0;
    }

    // ---- getexp

    /// <summary>getexp: quest_exp_rate bonus, pc_gainexp(sd, nullptr, base, job, 1), and the RENEWAL homunculus share.</summary>
    public static void GainExp(MapInstance map, Player sd, GameData data, long baseExp, long jobExp)
    {
        var bonus = data.Battle.Get("quest_exp_rate", 100) / 100.0; // bonus for npc-given exp
        if (baseExp != 0) baseExp = (long)Math.Clamp(baseExp * bonus, 0, Experience.MaxExp);
        if (jobExp != 0) jobExp = (long)Math.Clamp(jobExp * bonus, 0, Experience.MaxExp);
        Experience.Gain(sd, data, baseExp, jobExp, Experience.GainFlag.Quest);
        if (baseExp != 0 && sd.Homun is { } hd) // Homunculus only receive 10% of EXP
            HomunculusPort.GainExp(map, hd, baseExp * data.Battle.Get("homunculus_exp_gain", 10) / 100, data, map.Random);
    }

    // ---- unittalk, unitkill

    private const int ChatBufMax = 248; // sizeof(buf) - 8 in clif_disp_overhead_, the NUL included

    /// <summary>clif_disp_overhead_: ZC_NOTIFY_CHAT to the area (AREA_CHAT_WOC) unless selfOnly; a player also gets ZC_NOTIFY_PLAYERCHAT.</summary>
    public static void Talk(MapInstance map, Unit bl, byte[] message, bool selfOnly)
    {
        var text = message.Length > ChatBufMax - 1 ? message[..(ChatBufMax - 1)] : message;
        if (!selfOnly) map.SendArea(bl.X, bl.Y, new ZcNotifyChat { Gid = (uint)bl.Id, Message = text }, bl);
        if (bl is Player p) p.Send(new ZcNotifyPlayerchat { Message = text });
    }

    /// <summary>status_kill: all HP as damage with no source (no rewards for monsters).</summary>
    public static void Kill(MapInstance map, Unit bl)
    {
        switch (bl)
        {
            case Player p: PlayerCommands.Kill(map, p); break;
            case Mob md when !md.IsDead: Combat.StatusDamage(map, null, md, md.Hp, 0, 3); break;
            case Companion c when !c.IsDead: Combat.StatusDamage(map, null, c, c.Hp, 0); break;
        }
    }

    // ---- getunitdata / setunitdata

    // unitdata_mobtypes (script.hpp:446-504)
    public const int UmobSize = 0, UmobLevel = 1, UmobHp = 2, UmobMaxHp = 3, UmobX = 6, UmobY = 7, UmobSpeed = 8, UmobMode = 9,
        UmobScOption = 11, UmobSex = 12, UmobClass = 13, UmobHairStyle = 14, UmobHairColor = 15, UmobHeadBottom = 16, UmobHeadMiddle = 17,
        UmobHeadTop = 18, UmobClothColor = 19, UmobShield = 20, UmobWeapon = 21, UmobRobe = 50, UmobBody2 = 51, UmobLookDir = 22, UmobCanMoveTick = 23, UmobStr = 24, UmobDmgImmune = 31, UmobAtkRange = 32,
        UmobRace = 43, UmobEleType = 44, UmobEleLevel = 45, UmobTargetId = 49, UmobGroupId = 52, UmobIgnoreCellStackLimit = 53,
        UmobRes = 54, UmobMres = 55, UmobDamageTaken = 56;

    // unitdata_npctypes (script.hpp:675-722)
    public const int UnpcLevel = 0, UnpcHp = 1, UnpcMaxHp = 2, UnpcMapId = 3, UnpcX = 4, UnpcY = 5, UnpcLookDir = 6, UnpcStr = 7,
        UnpcPlusAllStat = 13, UnpcDmgImmune = 14, UnpcAtkRange = 15, UnpcSex = 32, UnpcClass = 33, UnpcHairStyle = 34,
        UnpcHairColor = 35, UnpcHeadBottom = 36, UnpcHeadMiddle = 37, UnpcHeadTop = 38, UnpcClothColor = 39, UnpcShield = 40,
        UnpcWeapon = 41, UnpcRobe = 42, UnpcBody2 = 43, UnpcDeadSit = 44, UnpcGroupId = 45;

    // look_type (pc.hpp / clif.hpp)
    private const int LookHair = 1, LookWeapon = 2, LookHeadBottom = 3, LookHeadTop = 4, LookHeadMid = 5, LookHairColor = 6,
        LookClothesColor = 7, LookShield = 8, LookRobe = 12, LookBody2 = 13;

    /// <summary>getunitdata for a monster (the fields of script.cpp:19096-19152 this server keeps).</summary>
    public static List<(int Index, int Value)> MobData(Mob md)
    {
        var s = md.Status;
        return
        [
            (UmobSize, s.Size), (UmobLevel, md.Level), (UmobHp, md.Hp), (UmobMaxHp, md.MaxHp), (UmobX, md.X), (UmobY, md.Y),
            (UmobSpeed, s.Speed), (UmobMode, (int)md.Mode), (UmobScOption, md.Sc.Option), (UmobSex, md.View.Sex),
            (UmobClass, md.View.Look[MobView.LookBase]), (UmobHairStyle, md.View.Look[MobView.LookHair]),
            (UmobHairColor, md.View.Look[MobView.LookHairColor]), (UmobHeadBottom, md.View.Look[MobView.LookHeadBottom]),
            (UmobHeadMiddle, md.View.Look[MobView.LookHeadMid]), (UmobHeadTop, md.View.Look[MobView.LookHeadTop]),
            (UmobClothColor, md.View.Look[MobView.LookClothesColor]), (UmobShield, md.View.Look[MobView.LookShield]),
            (UmobWeapon, md.View.Look[MobView.LookWeapon]), (UmobRobe, md.View.Look[MobView.LookRobe]),
            (UmobBody2, md.View.Look[MobView.LookBody2]), (UmobLookDir, (int)md.Dir),
            (UmobCanMoveTick, (int)md.CanMoveTick),
            (UmobStr, s.Str), (UmobStr + 1, s.Agi), (UmobStr + 2, s.Vit), (UmobStr + 3, s.Int), (UmobStr + 4, s.Dex), (UmobStr + 5, s.Luk),
            (UmobDmgImmune, md.ImmuneAttack ? 1 : 0), (UmobAtkRange, s.Rhw.Range), (UmobAtkRange + 1, s.Rhw.Atk), (UmobAtkRange + 2, s.Rhw.Atk2),
            (UmobAtkRange + 3, s.MatkMin), (UmobAtkRange + 4, s.MatkMax), (UmobAtkRange + 5, s.Def), (UmobAtkRange + 6, s.Mdef),
            (UmobAtkRange + 7, s.Hit), (UmobAtkRange + 8, s.Flee), (UmobAtkRange + 9, s.Flee2), (UmobAtkRange + 10, s.Cri),
            (UmobRace, md.Data.Race), (UmobEleType, md.Data.Element), (UmobEleLevel, md.Data.ElementLevel),
            (UmobEleLevel + 1, s.Amotion), (UmobEleLevel + 2, s.Adelay), (UmobEleLevel + 3, s.Dmotion),
            (UmobTargetId, md.TargetId), (UmobGroupId, md.UnitGroupId), (UmobIgnoreCellStackLimit, md.IgnoreCellStackLimit ? 1 : 0),
            (UmobRes, s.Res), (UmobMres, s.Mres), (UmobDamageTaken, md.Data.DamageTaken),
        ];
    }

    /// <summary>
    /// getunitdata for an NPC (script.cpp:19335-19383). rathena reads nd->status as it is (no recalculation); before
    /// the first status_calc_npc this server shows what SCO_FIRST would give without storing it, so a read never
    /// changes the NPC (it may run from another actor).
    /// </summary>
    public static List<(int Index, int Value)> NpcData(Npc nd, GameData data)
    {
        var stored = nd.NpcStatus;
        var s = stored ?? FirstNpcStatus(nd, data);
        return
        [
            (UnpcLevel, nd.NpcLevel), (UnpcHp, stored is null ? 1 : nd.NpcHp), (UnpcMaxHp, s.MaxHp), (UnpcX, nd.X), (UnpcY, nd.Y),
            (UnpcLookDir, (int)nd.Dir),
            (UnpcStr, s.Str), (UnpcStr + 1, s.Agi), (UnpcStr + 2, s.Vit), (UnpcStr + 3, s.Int), (UnpcStr + 4, s.Dex), (UnpcStr + 5, s.Luk),
            (UnpcPlusAllStat, nd.StatPoint), (UnpcDmgImmune, nd.ImmuneAttack ? 1 : 0), (UnpcAtkRange, s.Rhw.Range),
            (UnpcAtkRange + 1, s.Rhw.Atk), (UnpcAtkRange + 2, s.Rhw.Atk2), (UnpcAtkRange + 3, s.MatkMin), (UnpcAtkRange + 4, s.MatkMax),
            (UnpcAtkRange + 5, s.Def), (UnpcAtkRange + 6, s.Mdef), (UnpcAtkRange + 7, s.Hit), (UnpcAtkRange + 8, s.Flee),
            (UnpcAtkRange + 9, s.Flee2), (UnpcAtkRange + 10, s.Cri), (UnpcAtkRange + 11, s.Race), (UnpcAtkRange + 12, s.DefEle),
            (UnpcAtkRange + 13, s.EleLv), (UnpcAtkRange + 14, s.Amotion), (UnpcAtkRange + 15, s.Adelay), (UnpcAtkRange + 16, s.Dmotion),
            (UnpcSex, nd.Sex), (UnpcClass, nd.Class), (UnpcHairStyle, nd.LookOf(LookHair)), (UnpcHairColor, nd.LookOf(LookHairColor)),
            (UnpcHeadBottom, nd.LookOf(LookHeadBottom)), (UnpcHeadMiddle, nd.LookOf(LookHeadMid)), (UnpcHeadTop, nd.LookOf(LookHeadTop)),
            (UnpcClothColor, nd.LookOf(LookClothesColor)), (UnpcShield, nd.LookOf(LookShield)), (UnpcWeapon, nd.LookOf(LookWeapon)),
            (UnpcRobe, nd.LookOf(LookRobe)), (UnpcBody2, nd.LookOf(LookBody2)), (UnpcDeadSit, nd.DeadSit), (UnpcGroupId, nd.UnitGroupId),
        ];
    }

    /// <summary>
    /// status_calc_npc_ (status.cpp): SCO_FIRST the first time (hp 1, DEMIHUMAN, neutral 1, range 1 + size, can move
    /// and attack), then the stats from stat_point and status_calc_misc for the NPC's level.
    /// </summary>
    public static StatusData CalcNpc(Npc nd, GameData data)
    {
        var s = nd.NpcStatus;
        if (s is null)
        {
            s = NewNpcStatus(nd);
            nd.NpcHp = 1;
            nd.NpcStatus = s;
        }
        s.Str = s.Agi = s.Vit = s.Int = s.Dex = s.Luk = nd.StatPoint;
        MobDb.CalcMisc(s, nd.NpcLevel, data.Battle); // status_calc_misc: the generic (non-player) branch
        return s;
    }

    private static StatusData NewNpcStatus(Npc nd)
    {
        var s = new StatusData { MaxHp = 1, MaxSp = 1, DefEle = 0, EleLv = 1, Race = 7, Size = 0, Speed = nd.Speed };
        s.Rhw.Range = 1 + s.Size;
        return s;
    }

    /// <summary>CalcNpc's SCO_FIRST result for an NPC not yet calculated, not stored on the NPC.</summary>
    private static StatusData FirstNpcStatus(Npc nd, GameData data)
    {
        var s = NewNpcStatus(nd);
        s.Str = s.Agi = s.Vit = s.Int = s.Dex = s.Luk = nd.StatPoint;
        MobDb.CalcMisc(s, nd.NpcLevel, data.Battle);
        return s;
    }

    /// <summary>The NPC as a skill caster (npcskill): status_get_lv = nd->level, MD_CANMOVE | MD_CANATTACK.</summary>
    public static BattleUnit BattleUnitOf(Npc nd)
    {
        var s = nd.NpcStatus ?? new StatusData();
        return new BattleUnit(nd, BlType.Npc, s, nd.NpcLevel, s.Race, s.DefEle, s.EleLv, s.Size) { Mode = (uint)(MobMode.CanMove | MobMode.CanAttack) };
    }

    /// <summary>unit_refresh / npc_setclass: the unit leaves the area's sight and comes back with its new look.</summary>
    public static void Refresh(MapInstance map, Unit bl)
    {
        if (bl.Map != map) return;
        map.SendArea(bl.X, bl.Y, new ZcNotifyVanish { Gid = (uint)bl.Id, Type = (byte)VanishType.OutOfSight }, bl);
        if (bl is Npc { Visible: false } or Npc { IsInvisible: true }) return;
        map.SendArea(bl.X, bl.Y, bl.AppearPacket(map.Now, true), bl);
    }

    /// <summary>clif_changelook for a unit that is not a player: ZC_SPRITE_CHANGE2 to the area.</summary>
    private static void ChangeLook(MapInstance map, Unit bl, int type, int value) =>
        map.SendArea(bl.X, bl.Y, new ZcSpriteChange2 { Aid = (uint)bl.Id, Type = (byte)type, Val = (uint)value, Val2 = 0 }, bl as Npc);

    /// <summary>setunitdata for a monster. False for a field this server does not keep (rathena: unknown identifier).</summary>
    public static bool SetMob(MapInstance map, Mob md, int type, int value)
    {
        switch (type)
        {
            case UmobLevel:
                md.Level = value;
                return true;
            case UmobHp:
            {
                // status_set_hp(bl, value, 0): heal up to it or zap down to it; then clif_name_area
                var hp = Math.Min((long)(uint)value, md.MaxHp);
                if (md.IsDead) return true;
                if (hp > md.Hp) { NoviceHeal(map, md, (int)(hp - md.Hp)); }
                else if (hp < md.Hp) Combat.StatusDamage(map, null, md, md.Hp - hp, 0);
                return true;
            }
            case UmobX:
            case UmobY:
            {
                var x = type == UmobX ? value : md.X;
                var y = type == UmobY ? value : md.Y;
                if (!map.WalkTo(md, x, y)) map.Relocate(md, x, y); // unit_walktoxy, else unit_movepos
                return true;
            }
            case UmobSpeed:
                md.Status.Speed = value;
                md.Speed = value;
                return true;
            case UmobMode:
                md.ModeOverride = (MobMode)value; // status_calc_bl_ (SCB_BATTLE) and unit_refresh
                Refresh(map, md);
                return true;
            case UmobLookDir:
                SetDir(map, md, value);
                return true;
            case UmobScOption:
                md.Sc.Option = (ushort)value;
                return true;
            case UmobSex: // mob_set_dynamic_viewdata, vd->sex, unit_refresh
                md.OwnView().Sex = (sbyte)value;
                Refresh(map, md);
                return true;
            case UmobHairStyle: MobLook(map, md, MobView.LookHair, value); return true;
            case UmobHairColor: MobLook(map, md, MobView.LookHairColor, value); return true;
            case UmobHeadBottom: MobLook(map, md, MobView.LookHeadBottom, value); return true;
            case UmobHeadMiddle: MobLook(map, md, MobView.LookHeadMid, value); return true;
            case UmobHeadTop: MobLook(map, md, MobView.LookHeadTop, value); return true;
            case UmobClothColor: MobLook(map, md, MobView.LookClothesColor, value); return true;
            case UmobShield: MobLook(map, md, MobView.LookShield, value); return true;
            case UmobWeapon: MobLook(map, md, MobView.LookWeapon, value); return true;
            case UmobRobe: MobLook(map, md, MobView.LookRobe, value); return true;
            case UmobBody2: MobLook(map, md, MobView.LookBody2, value); return true;
            case UmobDmgImmune:
                md.ImmuneAttack = value > 0;
                return true;
            case UmobTargetId:
                return false;
            case UmobGroupId:
                md.UnitGroupId = value;
                Refresh(map, md);
                return true;
            case UmobIgnoreCellStackLimit:
                md.IgnoreCellStackLimit = value > 0;
                return true;
            default:
                return false;
        }
    }

    // Ported from rathena src/map/script.cpp:19425-19440 and clif.cpp:3964-4110 (clif_changelook) (commit 1c33058), GPL-3.0
    /// <summary>
    /// setunitdata of a monster's look: its own view copy (mob_set_dynamic_viewdata) takes the value, then
    /// ZC_SPRITE_CHANGE2 to the area (weapon and shield go together as LOOK_WEAPON).
    /// </summary>
    private static void MobLook(MapInstance map, Mob md, int type, int value)
    {
        var vd = md.OwnView();
        var val = (ushort)value;
        if (type == MobView.LookClothesColor && val != 0 && map.Data is { } data && PlayerLook.IgnoresPalette(data, md.Sc.Option)) val = 0;
        vd.Look[type] = val;
        if ((md.Sc.Option & 0x40) != 0) return; // OPTION_INVISIBLE: SELF, and a monster has no session
        int sendType = type, val2 = 0, sendVal = val;
        if (type is MobView.LookWeapon or MobView.LookShield)
        {
            sendType = MobView.LookWeapon;
            sendVal = vd.Look[MobView.LookWeapon];
            val2 = vd.Look[MobView.LookShield];
        }
        map.SendArea(md.X, md.Y, new ZcSpriteChange2 { Aid = (uint)md.Id, Type = (byte)sendType, Val = (uint)sendVal, Val2 = (uint)val2 });
    }

    private static void NoviceHeal(MapInstance map, Mob md, int hp)
    {
        Skills.SkillHelpers.Heal(map, md, hp, 0);
        Combat.MobDamage(map, md, null, 0); // mob_heal: the HP bar for everyone in the damage log
    }

    /// <summary>setunitdata for an NPC (script.cpp:19794-19852). False for a field this server does not keep.
    /// map is null for an NPC whose map is not loaded yet (or a floating one): the fields change, nothing is sent,
    /// as rathena's clif sends reach nobody there.</summary>
    public static bool SetNpc(MapInstance? map, Npc nd, GameData data, int type, int value)
    {
        CalcNpc(nd, data);
        var s = nd.NpcStatus!;
        switch (type)
        {
            case UnpcLevel: nd.NpcLevel = value; return true;
            case UnpcHp: nd.NpcHp = Math.Min(value, s.MaxHp); return true;
            case UnpcMaxHp: nd.NpcHp = s.MaxHp = value; return true;
            case UnpcX:
            case UnpcY:
                if (map is null) (nd.X, nd.Y) = (type == UnpcX ? value : nd.X, type == UnpcY ? value : nd.Y); // placed there when the map loads
                else map.Relocate(nd, type == UnpcX ? value : nd.X, type == UnpcY ? value : nd.Y); // NPCs here do not walk
                return true;
            case UnpcLookDir: if (map is null) nd.Dir = (Dir)(value & 7); else SetDir(map, nd, value); return true;
            case UnpcPlusAllStat: nd.StatPoint = value; CalcNpc(nd, data); return true;
            case UnpcDmgImmune: nd.ImmuneAttack = value > 0; return true;
            case UnpcAtkRange: s.Rhw.Range = value; return true;
            case UnpcSex: nd.Sex = value; if (map is not null) Refresh(map, nd); return true;
            case UnpcClass:
                if (nd.Class == value) return true;
                nd.ClassOverride = value; // npc_setclass: fade out, new view data, fade in
                if (map is not null) Refresh(map, nd);
                return true;
            case UnpcHairStyle: return Look(map, nd, LookHair, value);
            case UnpcHairColor: return Look(map, nd, LookHairColor, value);
            case UnpcHeadBottom: return Look(map, nd, LookHeadBottom, value);
            case UnpcHeadMiddle: return Look(map, nd, LookHeadMid, value);
            case UnpcHeadTop: return Look(map, nd, LookHeadTop, value);
            case UnpcClothColor: return Look(map, nd, LookClothesColor, value);
            case UnpcShield: return Look(map, nd, LookShield, value);
            case UnpcWeapon: return Look(map, nd, LookWeapon, value);
            case UnpcRobe: return Look(map, nd, LookRobe, value);
            case UnpcBody2: return Look(map, nd, LookBody2, value);
            case UnpcDeadSit: nd.DeadSit = value; if (map is not null) Refresh(map, nd); return true;
            case UnpcGroupId: nd.UnitGroupId = value; if (map is not null) Refresh(map, nd); return true;
            default: return false;
        }
    }

    /// <summary>unit_setdir: the new direction to the area (ZC_CHANGE_DIRECTION).</summary>
    private static void SetDir(MapInstance map, Unit bl, int dir)
    {
        bl.Dir = (Dir)(dir & 7);
        map.SendArea(bl.X, bl.Y, new ZcChangeDirection { SrcId = (uint)bl.Id, HeadDir = (ushort)bl.HeadDir, Dir = (byte)bl.Dir }, bl as Npc);
    }

    private static bool Look(MapInstance? map, Npc nd, int type, int value)
    {
        nd.Look[type] = value;
        if (map is not null && nd.Map == map) ChangeLook(map, nd, type, value);
        return true;
    }

    // ---- BGM, navigation, push, cells

    /// <summary>clif_playBGM (PACKETVER_MAIN_NUM &gt;= 20220504): ZC_PLAY_NPC_BGM, playType 0 (loop).</summary>
    public static ZcPlayNpcBgm BgmPacket(byte[] name) => new() { PlayType = 0, Bgm = name };

    /// <summary>clif_navigateTo.</summary>
    public static void NavigateTo(Player sd, byte[] map, int x, int y, int flag, bool hideWindow, int mobId)
    {
        byte type;
        if (mobId > 0) { x = y = 0; type = 3; } // monster with destination field
        else if (x > 0 && y > 0) type = 0; // with coordinates
        else { x = y = 0; type = 1; } // without coordinates(will fail if you are already on the map)
        var name = map.Length > 15 ? map[..15] : map; // MAP_NAME_LENGTH_EXT
        sd.Send(new ZcNavigationActive
        {
            Type = type, Flag = (byte)flag, HideWindow = (byte)(hideWindow ? 1 : 0), MapName = name, X = (ushort)x, Y = (ushort)y, MobId = (ushort)mobId,
        });
    }

    /// <summary>pushpc: direction (wrapped), backwards for negative cells, unit_blown(sd, dx, dy, cells, BLOWN_NONE).</summary>
    public static void Push(MapInstance map, Player sd, int dir, int cells)
    {
        dir %= 8; // trim spin-over
        if (dir < 0) dir += 8;
        if (cells == 0) return; // zero distance
        if (cells < 0) { dir = (dir + 4) % 8; cells = -cells; } // pushing backwards: turn around
        Skills.Knockback.UnitBlown(map, sd, PathSearchPort.DirX[dir], PathSearchPort.DirY[dir], cells, Skills.BlownFlag.None);
    }

    /// <summary>setcell: map_setcell on every cell of the rectangle (corners in any order).</summary>
    public static void SetCell(MapCells cells, int x1, int y1, int x2, int y2, int type, bool flag)
    {
        if (x1 > x2) (x1, x2) = (x2, x1);
        if (y1 > y2) (y1, y2) = (y2, y1);
        for (var y = y1; y <= y2; y++)
            for (var x = x1; x <= x2; x++)
                cells.SetCell(x, y, type, flag);
    }

    // ---- npcskill

    /// <summary>
    /// npcskill: the NPC gets the level and stat points, status_calc_npc, and casts the skill on the player (or on the
    /// player's cell for a ground skill) with no cast cancel. False when the skill is unknown.
    /// </summary>
    public static bool NpcSkill(MapInstance map, Npc nd, Player sd, GameData data, int skillId, int level, int statPoint, int npcLevel)
    {
        if (data.Skills.Get(skillId) is not { } skill) return false;
        nd.NpcLevel = npcLevel;
        nd.StatPoint = statPoint;
        CalcNpc(nd, data);
        if ((skill.Inf & 0x02) != 0) // INF_GROUND_SKILL
            Skills.UnitSkill.UsePos(map, nd, sd.X, sd.Y, skillId, level, 0, false);
        else
            Skills.UnitSkill.UseId(map, nd, sd.Id, skillId, level, 0, false);
        return true;
    }

    // ---- makeitem, rentalcountitem

    /// <summary>itemdb_isidentified: weapons, armour, pet armour and shadow gear need appraising.</summary>
    public static bool IsIdentified(ItemData d) => d.Type is not (ItemType.Weapon or ItemType.Armor or ItemType.PetArmor or ItemType.ShadowGear);

    /// <summary>The item makeitem / makeitem2 puts on the floor (identify / refine / attribute by item type).</summary>
    public static InventoryItem MakeItem(ItemData d, bool appraiseByType, GameApi.ItemDetails? details)
    {
        var it = new InventoryItem { NameId = d.Id, Amount = 1 };
        if (details is null)
        {
            it.Identify = !appraiseByType || IsIdentified(d);
            return it;
        }
        int iden = (sbyte)details.Identify, refine = (sbyte)details.Refine, attr = (sbyte)details.Attribute;
        if (d.Type is ItemType.Weapon or ItemType.Armor or ItemType.ShadowGear)
        {
            if (refine > MaxRefine) refine = MaxRefine;
        }
        else if (d.Type == ItemType.PetEgg)
        {
            iden = 1;
            refine = 0;
        }
        else
        {
            iden = 1;
            refine = attr = 0;
        }
        it.Identify = iden != 0;
        it.Refine = (byte)refine;
        it.Attribute = (byte)attr;
        it.Cards = [details.Card0, details.Card1, details.Card2, details.Card3];
        return it;
    }

    /// <summary>map_addflooritem(&amp;item, amount, m, x, y, 0, 0, 0, 4, 0, canShowEffect).</summary>
    public static bool DropItem(MapInstance map, GameData data, InventoryItem item, int amount, int x, int y, bool canShowEffect) =>
        FloorItems.Add(map, data, item, amount, x, y, 0, 0, 0, 4, null, canShowEffect, null, 0) is not null;

    /// <summary>script_countitem_sub with rental: the amount of the item that has an expiry time.</summary>
    public static int CountRental(Player sd, int itemId)
    {
        var count = 0;
        foreach (var it in sd.Inventory)
            if (it.NameId == itemId && it.Amount >= 1 && it.ExpireTime is not null) count += it.Amount;
        return count;
    }
}
