// Ground skill units (a minimal skill_unit layer). Ported from rathena src/map/skill.cpp (commit 1c33058), GPL-3.0:
//   skill_unitsetting 5748-6300 (MG_SAFETYWALL, MG_FIREWALL, AL_PNEUMA), skill_get_unit_layout 1155-1195 and the
//   square / firewall layouts of skill_init_unit_layout 14130-14330, skill_unit_onplace 6357-6710 (UNT_SAFETYWALL,
//   UNT_PNEUMA), skill_unit_onplace_timer 6712-6935 (UNT_FIREWALL), skill_unit_onout 7620-7670, skill_delunit /
// UNT_EPICLESIS: the onplace timer and onout cases live in ArchBishopSkills.cs (skill.cpp:7329-7365, 7634-7638).
//   skill_delunitgroup, skill_unit_timer 12485-12620 (SKILLUNITTIMER_INTERVAL 100);
//   src/map/battle.cpp battle_status_block_damage 1440-1490 (Safety Wall hit count and Renewal HP, Pneuma);
//   src/map/clif.cpp clif_getareachar_skillunit 5428-5503 (ZC_SKILL_ENTRY5), clif_skill_delunit 5509-5520.
// Every live cell has a SkillUnitBl in the map's non-monster blocks (skill_initunit's map_addblock, skill.cpp:11728;
// skill_delunit's map_delblock, 11831; map_moveblock when a group moves, 12721, 12735), so a player loading the map
// (UnitMapLifecycle, clif_getareachar) and a walking player (MapInstance.MoveCell, clif_insight / clif_outsight) get the
// cells in block order among the other units. Simplifications: onplace runs from the 100 ms unit timer instead
// of on every step; no Land Protector / Maelstrom cells, no unit overlap rules (skill_check_unit_range).
// Fire Wall knocks back through skill_attack (Knockback.cs). AL_WARP: UNT_WARP_ACTIVE opens into UNT_WARP_WAITING
// after 2 s (skill_unit_timer 12281-12290) and takes players who walked onto it (skill_unit_onplace 6476-6506).
// PR_SANCTUARY (heals, or hurts undead / demons up to lv+3 times) and PR_MAGNUS: skill_unit_onplace_timer 6919-6970,
// the layouts of skill_init_unit_layout 14151-14178 and the target count expiry of skill_unit_timer 12414-12418.
// Wizard units: WZ_FIREPILLAR (skill_unitsetting 5829-5835, UNT_FIREPILLAR_WAITING / _ACTIVE in skill_unit_onplace_timer
// 6971-6974 and 7082-7125, skill_trap_splash default case), WZ_METEOR (5821-5828 and the delayed fall of
// skill_unit_timer_sub 12363-12470), WZ_STORMGUST / WZ_VERMILION / WZ_HEAVENDRIVE / WZ_WATERBALL cells (UNT_DUMMYSKILL),
// WZ_QUAGMIRE (UNT_QUAGMIRE onplace 6508-6511, skill_unit_onleft 7689-7694 for players), WZ_ICEWALL (the direction
// layout 14335-14364, unit HP 6250-6253, the gap cell of skill_unit_onplace init 11733-11737 / skill_delunit 11795-11799,
// the 50 HP a second of skill_unit_timer_sub 12221-12227); skill_unitgrouptickset_search 12120-12155 (UF_NOOVERLAP
// shares one tickset per skill); UF_PATHCHECK with skill_wall_check (skill_unitsetting 6217-6218).
// Skill unit HP: OnDamaged (skill_unit_ondamaged 7859-7889) lowers val1 of Ice Wall and the traps, a broken trap turns
// into a used trap (skill_unit_timer_sub 12378-12392), Ice Wall goes on its next 1 s tick; CanTargetUnit is
// battle_check_target's BL_SKILL target case (battle.cpp:7940-7988). Normal attacks, skills aimed at a unit and the
// BL_SKILL splash searches reach the cells through SkillUnitBlocks.cs (a block made on demand per cell).
// Ranger traps (UNT_MAGENTATRAP .. UNT_CLUSTERBOMB, skill.cpp:7043-7120) and skill_detonator: RangerSkills.cs.
// ActiveInstance limits: PosMaxCountCheck (skill.cpp:477-506). Left out here:
// Land Protector cells, the multi_trigger_trap option (default no). Trap splash (SplashArea) reaches BL_SKILL for Claymore,
// Firing and Icebound traps alone, however they go off (skill.cpp:7090-7095, 11157-11160, swordman/trample.cpp:28-31).
using System.Runtime.CompilerServices;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Primitives.BattleFlags;
using static RoServer.Core.Primitives.GameConstants;
using static RoServer.Core.Primitives.RaceType;

namespace RoServer.Core.Skills;

public sealed class SkillUnitGroup
{
    public int GroupId { get; init; }
    public int SrcId { get; init; }
    public int SkillId { get; init; }
    public int SkillLv { get; init; }
    public int UnitId { get; internal set; }
    public long Tick { get; init; }
    public long Limit { get; internal set; }
    public int Interval { get; internal set; }
    /// <summary>group->item_id: the trap item a trap gives back when it expires unused.</summary>
    public int ItemId { get; internal set; }
    /// <summary>group->target_flag: skill_get_unit_target, BCT_ALL for traps, Quagmire and Demonstration on versus maps with
    /// gvg_traps_target_all (skill.cpp:5836-5876, 6169).</summary>
    public int Target { get; internal set; } = SkillFlag.BctEnemy;
    public int Val1 { get; internal set; }
    public int Val2 { get; internal set; }
    public int Val3 { get; internal set; }
    public List<SkillUnitCell> Units { get; } = [];
    /// <summary>AL_WARP: the destination (group->val3 map index, val2 x/y).</summary>
    public string? WarpMap { get; internal set; }
    /// <summary>group->valstr: the Talkie Box / Graffiti text (skill.cpp:6181-6188), raw client bytes.</summary>
    public byte[]? ValStr { get; internal set; }
    /// <summary>group->state.ammo_consume: a player's ammo skill (arrow_atk still set when the units went down) takes its
    /// ammo when the group is deleted (skill.cpp:6171-6172, 12062-12063). Not for GS_GROUNDDRIFT or UNIT_NOCONSUME_AMMO.</summary>
    public bool AmmoConsume { get; internal set; }
    internal readonly Dictionary<int, long> TickSet = new();
    /// <summary>False until the unit timer has looked at the group once (see SkillUnits.Elapsed).</summary>
    internal bool TimerSeen { get; set; }
}

public sealed class SkillUnitCell
{
    public int Id { get; init; }
    public int X { get; init; }
    public int Y { get; init; }
    public int Val1 { get; internal set; }
    public int Val2 { get; internal set; }
    /// <summary>skill_unit.range (unit Range in skill_db): the unit also covers cells this far away.</summary>
    public int Range { get; internal set; }
    public bool Covers(int x, int y) => Math.Max(Math.Abs(x - X), Math.Abs(y - Y)) <= Range;
    public bool Alive { get; internal set; } = true;
    /// <summary>The cell's block on the map (TBL_SKILL), in the map's blocks while the cell is alive.</summary>
    internal SkillUnitBl? Block;
    /// <summary>The middle cell of a UF_RANGEDSINGLEUNIT layout (the UF_RANGEDSINGLEUNIT bit of rathena's val2,
    /// skill.cpp:6299-6300): the only cell the client draws; the others go out as UNT_DUMMYSKILL.</summary>
    public bool RangedCentre { get; init; }
    /// <summary>skill_unit.hidden: a UF_HIDDENTRAP trap with traps_setting 2 (or 1 on versus maps) is shown as
    /// UNT_DUMMYSKILL to everyone but its master and the master's party until something reveals it.</summary>
    public bool Hidden { get; internal set; }
}

public static class SkillUnits
{
    public const int UntSafetyWall = 0x7e, UntFireWall = 0x7f, UntWarpWaiting = 0x80, UntWarpActive = 0x81, UntSanctuary = 0x83,
        UntMagnus = 0x84, UntPneuma = 0x85, UntDummySkill = 0x86, UntFirePillarWaiting = 0x87, UntFirePillarActive = 0x88,
        UntUsedTraps = 0x8c, UntIceWall = 0x8d, UntQuagmire = 0x8e, UntBlastMine = 0x8f, UntSkidTrap = 0x90, UntAnkleSnare = 0x91,
        UntLandMine = 0x93, UntShockwave = 0x94, UntSandman = 0x95, UntFlasher = 0x96, UntFreezingTrap = 0x97, UntClaymoreTrap = 0x98,
        UntTalkieBox = 0x99, UntVenomDust = 0x92, UntGraffiti = 0xb0, UntDemonstration = 0xb1;
    /// <summary>The Ranger traps (skill.hpp e_skill_unit_id; RangerSkills.cs).</summary>
    public const int UntMagentaTrap = 0xd2, UntCobaltTrap = 0xd3, UntMaizeTrap = 0xd4, UntVerdureTrap = 0xd5, UntFiringTrap = 0xd6,
        UntIceboundTrap = 0xd7, UntElectricShocker = 0xd8, UntClusterBomb = 0xd9;
    /// <summary>UNIT_NOCONSUME_AMMO (skill.hpp:57): skill_unitsetting's flag for units that never take ammo (the Kunai units).</summary>
    public const int UnitNoConsumeAmmo = 0x40;
    private const int ItemIdTrap = 1065, ItemIdTrapAlloy = 7940;
    private const int TimerInterval = 100; // SKILLUNITTIMER_INTERVAL

    private sealed class Layer
    {
        public readonly List<SkillUnitGroup> Groups = [];
        public TimerHandle? Timer;
    }

    private static readonly ConditionalWeakTable<MapInstance, Layer> Layers = new();
    // ud->skillunittick: the group ticksets of each unit (skill_unitgrouptickset_search)
    private static readonly ConditionalWeakTable<Unit, Dictionary<int, long>> TickSets = new();
    private static int _nextUnitId = 0x5000_0000;
    private static int _nextGroupId;

    public static IReadOnlyList<SkillUnitGroup> Groups(MapInstance map) => Layers.TryGetValue(map, out var l) ? l.Groups : [];

    public static SkillUnitGroup? Group(MapInstance map, int groupId) => Groups(map).FirstOrDefault(g => g.GroupId == groupId);

    /// <summary>skill_get_unit_layout: the cells relative to (x, y).</summary>
    // Ported from rathena src/map/skill.cpp:1155-1195 and 14130-14330 (commit 1c33058), GPL-3.0
    public static List<(int Dx, int Dy)> Layout(Data.SkillData sk, int lv, Unit src, int x, int y)
    {
        var pos = sk.GetUnitLayout(lv);
        if (src is Mob && lv >= 10 && sk.Id == SkillIds.WZ_WATERBALL) pos = 4; // monsters deploy a 9x9 area at level 10
        var cells = new List<(int, int)>();
        if (pos >= 0)
        {
            for (var dy = -pos; dy <= pos; dy++)
                for (var dx = -pos; dx <= pos; dx++)
                    cells.Add((dx, dy));
            return cells;
        }
        var dir = src.X == x && src.Y == y ? 6 : CalcDir(src.X, src.Y, x, y);
        if (ThirdJobExtras.Layout(sk, dir) is { } thirdJob) return thirdJob; // Earth Strain (skill.cpp:1185-1186)
        if (GeneticSkills.Layout(sk) is { } thorns) return thorns; // Wall of Thorn's ring (skill.cpp:14274-14281)
        if (ProfessorSkills.Layout(sk) is { } fog) return fog; // PF_FOGWALL (skill.cpp:14201-14209)
        if (PaladinSkills.Layout(sk) is { } gospel) return gospel; // PA_GOSPEL (skill.cpp:14211-14225)
        if (MonsterUnitSkills.Layout(sk) is { } monster) return monster; // NPC_EVILLAND, NPC_FLAMECROSS (Skills/MonsterUnitSkills.cs)
        if (sk.Id == SkillIds.MG_FIREWALL)
        {
            if ((dir & 1) != 0)
            {
                int[] dxs = (dir & 2) != 0 ? [-1, -1, 0, 0, 1] : [1, 1, 0, 0, -1];
                int[] dys = [1, 0, 0, -1, -1];
                for (var i = 0; i < 5; i++) cells.Add((dxs[i], dys[i]));
            }
            else if (dir % 4 == 0) cells.AddRange([(-1, 0), (0, 0), (1, 0)]);
            else cells.AddRange([(0, -1), (0, 0), (0, 1)]);
            return cells;
        }
        if (sk.Id == SkillIds.WZ_ICEWALL) // skill.cpp:14335-14364
        {
            int[] dxs, dys;
            if ((dir & 1) != 0)
            {
                dxs = (dir & 2) != 0 ? [-2, -1, 0, 1, 2] : [2, 1, 0, -1, -2];
                dys = [2, 1, 0, -1, -2];
            }
            else if (dir % 4 == 0) { dxs = [-2, -1, 0, 1, 2]; dys = [0, 0, 0, 0, 0]; }
            else { dxs = [0, 0, 0, 0, 0]; dys = [-2, -1, 0, 1, 2]; }
            for (var i = 0; i < 5; i++) cells.Add((dxs[i], dys[i]));
            return cells;
        }
        // PR_SANCTUARY (21 cells) and PR_MAGNUS (33 cells): skill_init_unit_layout 14151-14178
        if (sk.Id == SkillIds.PR_SANCTUARY)
        {
            int[] dxs = [-1, 0, 1, -2, -1, 0, 1, 2, -2, -1, 0, 1, 2, -2, -1, 0, 1, 2, -1, 0, 1];
            int[] dys = [-2, -2, -2, -1, -1, -1, -1, -1, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 2, 2, 2];
            for (var i = 0; i < dxs.Length; i++) cells.Add((dxs[i], dys[i]));
            return cells;
        }
        if (sk.Id == SkillIds.AS_VENOMDUST) // skill.cpp:14178-14184
        {
            cells.AddRange([(-1, 0), (0, -1), (0, 0), (0, 1), (1, 0)]);
            return cells;
        }
        if (sk.Id is SkillIds.CR_GRANDCROSS or SkillIds.NPC_GRANDDARKNESS) // skill.cpp:14186-14200 (29 cells)
        {
            int[] dxs = [0, 0, -1, 0, 1, -2, -1, 0, 1, 2, -4, -3, -2, -1, 0, 1, 2, 3, 4, -2, -1, 0, 1, 2, -1, 0, 1, 0, 0];
            int[] dys = [-4, -3, -2, -2, -2, -1, -1, -1, -1, -1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 2, 2, 2, 3, 4];
            for (var i = 0; i < dxs.Length; i++) cells.Add((dxs[i], dys[i]));
            return cells;
        }
        if (sk.Id == SkillIds.PR_MAGNUS)
        {
            int[] dxs = [-1, 0, 1, -1, 0, 1, -3, -2, -1, 0, 1, 2, 3, -3, -2, -1, 0, 1, 2, 3, -3, -2, -1, 0, 1, 2, 3, -1, 0, 1, -1, 0, 1];
            int[] dys = [-3, -3, -3, -2, -2, -2, -1, -1, -1, -1, -1, -1, -1, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 1, 1, 1, 2, 2, 2, 3, 3, 3];
            for (var i = 0; i < dxs.Length; i++) cells.Add((dxs[i], dys[i]));
            return cells;
        }
        cells.Add((0, 0));
        return cells;
    }

    /// <summary>map_calc_dir_xy with the direction to use when both points are the same cell.</summary>
    public static int CalcDirXy(int x0, int y0, int x1, int y1, int sameCell) =>
        x0 == x1 && y0 == y1 ? sameCell : CalcDir(x0, y0, x1, y1);

    /// <summary>map_calc_dir: the direction from (x0, y0) towards (x1, y1), 0 = north, counter-clockwise.</summary>
    // Ported from rathena src/map/map.cpp map_calc_dir_xy (commit 1c33058), GPL-3.0
    public static int CalcDir(int x0, int y0, int x1, int y1)
    {
        int dx = x1 - x0, dy = y1 - y0;
        if (dx == 0 && dy == 0) return 0;
        if (dx >= 0 && dy >= 0)
        {
            if (dx * 2 < dy) return 0;
            if (dx > dy * 2) return 6;
            return 7;
        }
        if (dx >= 0 && dy <= 0)
        {
            if (dx * 2 < -dy) return 4;
            if (dx > -dy * 2) return 6;
            return 5;
        }
        if (dx <= 0 && dy <= 0)
        {
            if (dx * 2 > dy) return 4;
            if (dx < dy * 2) return 2;
            return 3;
        }
        if (-dx * 2 < dy) return 0;
        if (-dx > dy * 2) return 2;
        return 1;
    }

    /// <summary>skill_unitsetting: place the skill's units and show them.</summary>
    // Ported from rathena src/map/skill.cpp:5748-6300 (commit 1c33058), GPL-3.0
    /// <param name="beforeShow">Runs once the group has its units but before they are shown: rathena starts SC_DANCING
    /// (and the ensemble partner's) in skill_unitsetting before the cells are made (skill.cpp:6191-6200), so the client
    /// gets the dance icons before the ZC_SKILL_ENTRY packets.</param>
    public static SkillUnitGroup? Place(MapInstance map, Unit src, int skillId, int lv, int x, int y, long tick, int flag = 0,
        Action<SkillUnitGroup>? beforeShow = null)
    {
        var data = map.Data!;
        if (data.Skills.Get(skillId) is not { } sk) return null;
        var st = Combat.StatusOf(src);
        int val1 = 0, val2 = 0, val3 = 0;
        long limit = sk.GetTime(lv);
        switch (skillId)
        {
            case SkillIds.MG_SAFETYWALL:
                val2 = lv + 1;
                val3 = 300 * lv + 65 * (st.Int + Combat.Side(src).Level) + st.MaxSp; // RENEWAL: the wall's HP
                break;
            case SkillIds.MG_FIREWALL:
                if (src.Sc.Has(SageSc.ViolentGale)) limit = limit * 3 / 2; // skill.cpp:5791-5792
                val2 = 4 + lv;
                break;
            case HomunSSkills.MH_STEINWAND: // skill.cpp:5781-5784
                HomunSSkills.UnitValues(src, lv, ref val2, ref val3);
                break;
            case SkillIds.AL_WARP:
                val1 = lv + 6; // uses
                limit = 2000;  // UNT_WARP_ACTIVE until it opens
                break;
            case SkillIds.PR_SANCTUARY: // skill.cpp:5817-5820
                val1 = lv + 3; // targets it can still hurt
                break;
            case SkillIds.WZ_METEOR: // skill.cpp:5821-5828: the flag is the delay of this meteor
                limit = flag;
                flag = 0;
                break;
            case SkillIds.WZ_FIREPILLAR: // skill.cpp:5829-5835
                if (map.Cells.HasCell(x, y, MapCells.CellLandProtector)) return null;
                if ((flag & 1) != 0) limit = 1000;
                val1 = lv + 2;
                break;
            case SkillIds.HT_SKIDTRAP: // skill.cpp:5838-5841: save the position of the caster
            case MercenarySkills.MA_SKIDTRAP:
                val1 = (src.X << 16) | src.Y;
                break;
            case SkillIds.SA_LANDPROTECTOR: // skill.cpp:5879-5903: one element field per caster
            case SkillIds.SA_VOLCANO:
            case SkillIds.SA_DELUGE:
            case SkillIds.SA_VIOLENTGALE:
                foreach (var old in Groups(map).Where(g => g.SrcId == src.Id && SageSkills.IsElementField(g.SkillId)).ToList())
                {
                    // interchangeable: the time left carries over to the new element
                    if (old.SkillId != SkillIds.SA_LANDPROTECTOR && old.Limit > 0)
                    {
                        limit = old.Limit - (map.Now - old.Tick);
                        if (limit < 0) limit = sk.GetTime(lv);
                    }
                    DelGroup(map, old); // skill_clear_group(src, 1)
                }
                break;
        }
        // third-job cases of the switch (Sorcerer insignias, Cloud Kill / Warmer, walks, Vacuum Extreme: skill.cpp:6066-6119)
        if (!ThirdJobHooks2.BeforePlace(map, src, skillId, lv, x, y, ref limit, ref val1, ref val2, ref flag)) return null;
        NpcAttackSkills.BeforePlace(map, src, skillId, x, y, ref limit, ref flag); // NPC_RAINOFMETEOR, NPC_COMET, NPC_CLOUD_KILL
        if (!ThirdJobExtras.BeforePlace(map, src, skillId, lv, ref val1, ref val2, ref val3)) return null; // Chaos Panic, Poison Smoke (skill.cpp:5883, 6066-6072)
        ExpandedJobHooks.PlaceLimit(map, skillId, lv, ref limit); // NW_GRENADES_DROPPING (skill.cpp:6154-6156)
        var unitRange = ThirdJobExtras.PlaceLimit(src, skillId, ref limit, ref flag) ?? sk.GetUnitRange(lv); // Arch Mage units (skill.cpp:6130-6146)
        // the trap item the skill uses (skill.cpp:5862-5866)
        var itemId = 0;
        if (sk.Inf2.Contains("IsTrap"))
            foreach (var id in sk.Require.ItemId)
                if (id is ItemIdTrap or ItemIdTrapAlloy) { itemId = id; break; }
        var group = new SkillUnitGroup
        {
            GroupId = Interlocked.Increment(ref _nextGroupId), SrcId = src.Id, SkillId = skillId, SkillLv = lv,
            UnitId = (flag & 1) != 0 ? sk.UnitId2 : sk.UnitId, Tick = tick, Limit = limit, Interval = sk.UnitInterval,
            Val1 = val1, Val2 = val2, Val3 = val3, ItemId = itemId, Target = PlaceTarget(map, src, sk),
            // Store if this skill needs to consume ammo (skill.cpp:6171-6172)
            AmmoConsume = src is Player asd && asd.SkillState.ArrowAtk && skillId != GunslingerSkills.GS_GROUNDDRIFT && (flag & UnitNoConsumeAmmo) == 0,
        };
        // Put message for Talkie Box & Graffiti (skill.cpp:6181-6188)
        if (skillId is SkillIds.HT_TALKIEBOX or SkillIds.RG_GRAFFITI)
            group.ValStr = src is Player msd ? msd.SkillState.Message : "Boo!"u8.ToArray();
        var pathCheck = data.Battle.Get("skill_wall_check", 1) != 0 && sk.UnitFlag.Contains("PathCheck");
        var layout = Layout(sk, lv, src, x, y).ToList();
        var rangedSingle = sk.UnitFlag.Contains("RangedSingleUnit");
        // skill.cpp:5778: hidden traps (traps_setting 2 for RENEWAL: everywhere; 1: on versus maps)
        var trapsSetting = data.Battle.Get("traps_setting", 2);
        var hidden = sk.UnitFlag.Contains("HiddenTrap")
            && (trapsSetting == 2 || (trapsSetting == 1 && map.World is { } hw && WoeBattle.FlagVs(hw, map.Name)));
        for (var li = 0; li < layout.Count; li++)
        {
            var (dx, dy) = layout[li];
            int ux = x + dx, uy = y + dy;
            if (ux <= 0 || uy <= 0 || ux >= map.Cells.Width || uy >= map.Cells.Height) continue;
            if (!map.Cells.Walkable(ux, uy)) continue; // skill_unitsetting: units are not put on walls
            if (pathCheck && !Combat.PathSearchLong(map.Cells, ux, uy, src.X, src.Y)) continue; // no path between cell and caster
            // WZ_WATERBALL: a player only turns water cells into waterballs (Deluge / Suiton cells are not ported)
            if (skillId == SkillIds.WZ_WATERBALL && src is Player && !map.Cells.HasCell(ux, uy, MapCells.CellWater)) continue;
            if (ThirdJobExtras.SkipCell(map, src, sk, lv, ux, uy)) continue; // Maelstrom (skill.cpp:6302-6303, 11706-11707)
            if (!CellOverlap(map, sk, ux, uy)) continue; // skill_cell_overlap (skill.cpp:6306)
            var unit = new SkillUnitCell
            {
                Id = Interlocked.Increment(ref _nextUnitId), X = ux, Y = uy, Range = Math.Max(0, unitRange), Val1 = lv,
                RangedCentre = rangedSingle && li == layout.Count / 2, // skill.cpp:6299-6300
                Hidden = hidden,
            };
            if (skillId == SkillIds.MG_FIREWALL) unit.Val2 = group.Val2;
            if (skillId == SkillIds.WZ_ICEWALL)
            {
                unit.Val1 = 200 + 200 * lv; // the wall's HP
                unit.Val2 = CellBits(map.Cells, ux, uy); // the cell type to restore
            }
            if (IsTrapUnit(group.UnitId)) unit.Val1 = 3500; // the trap's HP (skill.cpp:6224-6240)
            GeneticSkills.CellValues(skillId, lv, flag, unit); // Wall of Thorn's HP and hits (skill.cpp:6278-6283)
            if (skillId == MinstrelSkills.NPC_REVERBERATION) unit.Val1 = 1 + lv; // skill.cpp:6272-6273
            if (skillId is SkillIds.CR_GRANDCROSS or SkillIds.NPC_GRANDDARKNESS && group.Interval > 0)
                unit.Val1 = sk.GetTime(lv) / group.Interval; // skill.cpp:6246-6249: hits per cell, default 950/300 = 3
            group.Units.Add(unit);
        }
        if (group.Units.Count == 0) return null;
        var layer = Layers.GetOrCreateValue(map);
        layer.Groups.Add(group);
        if (skillId == SkillIds.SA_LANDPROTECTOR) // skill.cpp:11738-11739
            foreach (var u in group.Units) map.Cells.SetCell(u.X, u.Y, MapCells.CellLandProtector, true);
        if (skillId == SkillIds.WZ_ICEWALL) // skill.cpp:11733-11737: the cell becomes a gap (type 5)
            foreach (var u in group.Units)
            {
                SetGatCell(map.Cells, u.X, u.Y, walkable: false, shootable: true, water: false);
                map.Cells.SetCell(u.X, u.Y, MapCells.CellIceWall, true);
            }
        foreach (var u in group.Units) AddBlock(map, group, u); // skill_initunit: map_addblock (skill.cpp:11728), in layout order
        ThirdJobExtras.AfterPlace(map, group); // Maelstrom's cells (skill.cpp:11746-11747)
        beforeShow?.Invoke(group);
        foreach (var u in group.Units) Show(map, group, u, placed: true);
        layer.Timer ??= map.Actor.AddTimer(tick + TimerInterval, t => OnTimer(map, t), TimerInterval);
        return group;
    }

    /// <summary>
    /// The unit id a cell is shown with (clif_getareachar_skillunit, clif.cpp:5442-5447): the cells of a
    /// UF_RANGEDSINGLEUNIT skill other than its centre are shown as the invisible UNT_DUMMYSKILL.
    /// </summary>
    public static int ShownUnitId(MapInstance? map, SkillUnitGroup g, SkillUnitCell u) =>
        !u.RangedCentre && map?.Data?.Skills.Get(g.SkillId)?.UnitFlag.Contains("RangedSingleUnit") == true ? UntDummySkill : g.UnitId;

    /// <summary>skill_getareachar_skillunit_visibilty (skill.cpp:11648-11658): the area of a placed or moved cell sees it;
    /// a hidden trap shows as UNT_DUMMYSKILL to everyone but its master and the master's party.</summary>
    // Ported from rathena src/map/skill.cpp:11620-11658 (commit 1c33058), GPL-3.0
    /// <remarks>
    /// Ice Wall: skill_initunit sends clif_changemapcell(5, AREA) before the entry (skill.cpp:11733-11735, 11750); the
    /// entry's own clif_changemapcell(5, SELF) is sent to the unit itself, so nobody gets it, unless the unit is hidden and
    /// each viewer gets its own entry (clif.cpp:5505-5506, skill.cpp:11633). Live batch 45, item 206.
    /// </remarks>
    // Ported from rathena src/map/skill.cpp:11730-11751 (commit 1c33058), GPL-3.0
    private static void Show(MapInstance map, SkillUnitGroup g, SkillUnitCell u, bool placed = false)
    {
        var cellFirst = placed && g.SkillId == SkillIds.WZ_ICEWALL;
        foreach (var bl in map.ForRange(u.X, u.Y, MapInstance.AreaSize)) // map_foreachinallarea(..., BL_PC)
            if (bl is Player p && p.OnMap)
            {
                if (cellFirst) p.Send(MapCellPacket(map, u.X, u.Y, 5));
                ShowTo(map, g, u, p, cellAfter: u.Hidden);
            }
    }

    /// <summary>
    /// skill_getareachar_skillunit_visibilty_single (skill.cpp:11666-11681) into clif_getareachar_skillunit
    /// (clif.cpp:5428-5503) for one viewer: visible is false for a hidden trap seen by someone who is neither its master
    /// nor in the master's party, which sends UNT_DUMMYSKILL with the visible byte 0 ("hack to make hidden trap really
    /// hidden"). Guild auras are never shown; Graffiti goes as ZC_GRAFFITI_ENTRY; Ice Wall adds clif_changemapcell(5).
    /// </summary>
    // Ported from rathena src/map/skill.cpp:11666-11681 and src/map/clif.cpp:5428-5503 (commit 1c33058), GPL-3.0
    internal static void ShowTo(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Player viewer, bool cellAfter = true)
    {
        if (GuildActiveSkills.IsAura(g)) return; // clif.cpp:5439-5440
        var visible = true;
        if (u.Hidden)
        {
            var master = map.Find(g.SrcId) is { } src ? WoeBattle.Master(src) : null;
            if (master is null) return; // nullpo_retv(src = battle_get_master(su))
            if (viewer != master)
            {
                int party1 = WoeBattle.PartyOf(master), party2 = WoeBattle.PartyOf(viewer);
                if (party1 == 0 || party2 == 0 || party1 != party2) visible = false;
            }
        }
        var job = visible ? ShownUnitId(map, g, u) : UntDummySkill;
        if (job == UntGraffiti) // clif.cpp:5453-5456: clif_graffiti (ZC_GRAFFITI_ENTRY, clif.cpp:5408-5422)
        {
            var text = g.ValStr ?? [];
            // safestrncpy into 80: at most 79 bytes, not padded (PacketIo.Text pads and refuses 80 or more).
            var msg = text.Length > 79 ? text[..79] : text;
            viewer.Send(new ZcGraffitiEntry
            {
                Aid = (uint)u.Id, CreatorAid = (uint)g.SrcId, X = (short)u.X, Y = (short)u.Y, Job = (byte)g.UnitId,
                IsContens = 1, IsVisible = 1, Msg = msg,
            });
            return;
        }
        viewer.Send(new ZcSkillEntry
        {
            EntryLength = ZcSkillEntry.PacketLength, Aid = (uint)u.Id, CreatorAid = (uint)g.SrcId, X = (short)u.X, Y = (short)u.Y,
            Job = job, RadiusRange = (sbyte)u.Range, IsVisible = (byte)(visible ? 1 : 0), Level = (byte)g.SkillLv,
        });
        if (cellAfter && g.SkillId == SkillIds.WZ_ICEWALL) viewer.Send(MapCellPacket(map, u.X, u.Y, 5)); // clif_changemapcell(5, SELF)
    }

    /// <summary>clif_clearchar_skillunit (clif.cpp:5531-5542): ZC_SKILL_DISAPPEAR to one viewer, and Ice Wall gives that
    /// viewer the cell's own type back.</summary>
    // Ported from rathena src/map/clif.cpp:5531-5542 (commit 1c33058), GPL-3.0
    internal static void HideFrom(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Player viewer)
    {
        viewer.Send(new ZcSkillDisappear { Gid = (uint)u.Id });
        if (g.SkillId == SkillIds.WZ_ICEWALL) viewer.Send(MapCellPacket(map, u.X, u.Y, GatType(u.Val2)));
    }

    /// <summary>skill_initunit's map_addblock (skill.cpp:11728): the cell's block goes in at the head of its map block.</summary>
    private static void AddBlock(MapInstance map, SkillUnitGroup g, SkillUnitCell u)
    {
        var bl = u.Block ??= new SkillUnitBl(u);
        bl.Group = g;
        bl.Map = map;
        bl.X = u.X;
        bl.Y = u.Y;
        bl.IsDead = false;
        map.AddBlock(bl);
    }

    /// <summary>skill_delunit's map_delblock (skill.cpp:11831).</summary>
    private static void DelBlock(MapInstance map, SkillUnitCell u)
    {
        if (u.Block is not { } bl) return;
        bl.IsDead = true;
        map.DelBlock(bl);
    }

    /// <summary>
    /// A cell moved by (nx, ny): a new cell object with the same id takes the old one's place and its block, and
    /// map_moveblock files the block again when it changes map block (map.cpp:518-565).
    /// </summary>
    internal static SkillUnitCell MovedCell(SkillUnitCell u, int nx, int ny, bool alive)
    {
        var moved = new SkillUnitCell { Id = u.Id, X = nx, Y = ny, Range = u.Range, Val1 = u.Val1, Val2 = u.Val2, Alive = alive, RangedCentre = u.RangedCentre };
        if (u.Block is { } bl)
        {
            u.Block = null;
            moved.Block = bl;
            bl.Cell = moved;
            bl.X = nx; // map_moveblock
            bl.Y = ny;
        }
        return moved;
    }

    /// <summary>skill_reveal_trap_inarea (skill.cpp:4078-4108): hidden traps in the area become visible to everyone. Nothing
    /// to do when traps_setting is 0.</summary>
    // Ported from rathena src/map/skill.cpp:4078-4108 (commit 1c33058), GPL-3.0
    public static void RevealTraps(MapInstance map, int range, int x, int y)
    {
        if (map.Data!.Battle.Get("traps_setting", 2) == 0) return;
        if (range < 0) return; // an empty square (map_foreachinallarea would swap the corners)
        // map_foreachinallarea(skill_reveal_trap, ..., BL_SKILL): the cells in block order
        foreach (var bl in map.ForRange(x, y, range, others: false, mobs: false, skills: true))
        {
            if (bl is not SkillUnitBl { Group: { } g } su || su.BlockMap != map) continue; // bl_list: still in its block
            var u = su.Cell;
            if (!u.Alive || !u.Hidden || map.Data.Skills.Get(g.SkillId) is not { } sk || !sk.Inf2.Contains("IsTrap")) continue;
            u.Hidden = false;
            Show(map, g, u);
        }
    }

    /// <summary>
    /// skill_unit_move_unit_group: every live cell of the group moves by (dx, dy), with rathena's m_flag so a cell that
    /// would land on another cell of the same group (1) takes the place of a cell nothing moves into (2) instead, and a
    /// cell another one lands on (2, 3) stays. A moved cell's old viewers that lose sight of it get ZC_SKILL_DISAPPEAR
    /// (clif_outsight), then its area gets ZC_SKILL_ENTRY (skill_getareachar_skillunit_visibilty); cells with flag 2 or 3
    /// are not shown again. Ensembles do not move. Each moved cell runs skill_unit_effect(flag 1) on whoever stands on its
    /// new cell right after ZC_SKILL_ENTRY (skill.cpp:12746-12749, MovedOnPlace; unit48); the onplace_timer side still
    /// comes from the next unit timer. Afterwards skill_unit_onout / onleft runs for everyone (skill_unit_effect flag 4 on
    /// the cells left behind: Safety Wall, Pneuma and the field statuses end off the cells). Left out:
    /// skill_dance_overlap (Dissonance overlap is not modelled).
    /// </summary>
    // Ported from rathena src/map/skill.cpp:12663-12753 (commit 1c33058), GPL-3.0
    public static void MoveGroup(MapInstance map, SkillUnitGroup g, int dx, int dy)
    {
        var n = g.Units.Count;
        if (n == 0) return;
        if (map.Data?.Skills.Get(g.SkillId)?.UnitFlag.Contains("Ensemble") == true) return; // Ensembles may not be moved around.
        // m_flag: 1 the cell moves onto a cell of the group, 2 a cell of the group moves onto this one, 3 both
        var mFlag = new int[n];
        for (var i = 0; i < n; i++)
        {
            var u1 = g.Units[i];
            if (!u1.Alive) continue;
            foreach (var u2 in g.Units)
            {
                if (!u2.Alive) continue;
                if (u1.X + dx == u2.X && u1.Y + dy == u2.Y) mFlag[i] |= 0x1;
                if (u1.X - dx == u2.X && u1.Y - dy == u2.Y) mFlag[i] |= 0x2;
            }
        }
        var j = 0;
        for (var i = 0; i < n; i++)
        {
            var u1 = g.Units[i];
            if (!u1.Alive) continue;
            switch (mFlag[i])
            {
                case 0: // Cell moves independently, safely move it.
                    u1 = MoveCell(map, g, i, u1.X + dx, u1.Y + dy);
                    break;
                case 1: // a replacement cell that won't collide and has no cell moving into it (flag == 2)
                    for (; j < n; j++)
                    {
                        var u2 = g.Units[j];
                        if (mFlag[j] != 2 || !u2.Alive) continue;
                        u1 = MoveCell(map, g, i, u2.X + dx, u2.Y + dy); // Move to where this cell would had moved.
                        j++; // Skip this cell as we have used it.
                        break;
                    }
                    break;
                // 2, 3: Don't move the cell as a cell will end on this tile anyway.
            }
            if ((mFlag[i] & 0x2) != 0) continue; // We only moved the cell in 0-1
            Show(map, g, u1); // skill_getareachar_skillunit_visibilty(unit1, AREA)
            MovedOnPlace(map, g, u1); // map_foreachincell(skill_unit_effect, ..., 1)
        }
        foreach (var bl in map.Units.ToList()) OnOut(map, bl); // skill_unit_effect(..., 4) on the cells left
    }

    /// <summary>
    /// skill_unit_move_unit_group for a group that follows its caster in map_moveblock (map.cpp:582-627): the guild auras,
    /// SC_DANCING's dance, SC_WARM, SC_BANDING and the Neutral Barrier / Stealth Field. The same m_flag rules as MoveGroup;
    /// ensembles stay. For each cell nothing else lands on: skill_unit_effect(flag 4) on whoever stands on the cell left
    /// (FollowOnLeft), clif_outsight's ZC_SKILL_DISAPPEAR to the players that lose sight of the cell, map_moveblock,
    /// skill_getareachar_skillunit_visibilty (ZC_SKILL_ENTRY to the area; never for an aura), then skill_unit_effect(flag 1)
    /// on whoever stands on the new cell (FollowOnPlace).
    /// </summary>
    // Ported from rathena src/map/skill.cpp:12663-12753 (commit 1c33058), GPL-3.0
    internal static void MoveWithCaster(MapInstance map, SkillUnitGroup g, int dx, int dy)
    {
        var n = g.Units.Count;
        if (n == 0 || (dx == 0 && dy == 0)) return;
        if (map.Data?.Skills.Get(g.SkillId)?.UnitFlag.Contains("Ensemble") == true) return; // Ensembles may not be moved around.
        var mFlag = new int[n];
        for (var i = 0; i < n; i++)
        {
            var u1 = g.Units[i];
            if (!u1.Alive) continue;
            foreach (var u2 in g.Units)
            {
                if (!u2.Alive) continue;
                if (u1.X + dx == u2.X && u1.Y + dy == u2.Y) mFlag[i] |= 0x1;
                if (u1.X - dx == u2.X && u1.Y - dy == u2.Y) mFlag[i] |= 0x2;
            }
        }
        var ss = map.Find(g.SrcId);
        var j = 0;
        for (var i = 0; i < n; i++)
        {
            var u1 = g.Units[i];
            if (!u1.Alive) continue;
            if ((mFlag[i] & 0x2) == 0 && ss is not null) // map_foreachincell(skill_unit_effect, ..., 4) on the cell left
                foreach (var bl in CellUnits(map, u1.X, u1.Y)) FollowOnLeft(map, g, ss, bl);
            switch (mFlag[i])
            {
                case 0:
                    u1 = MoveCell(map, g, i, u1.X + dx, u1.Y + dy);
                    break;
                case 1:
                    for (; j < n; j++)
                    {
                        var u2 = g.Units[j];
                        if (mFlag[j] != 2 || !u2.Alive) continue;
                        u1 = MoveCell(map, g, i, u2.X + dx, u2.Y + dy);
                        j++;
                        break;
                    }
                    break;
            }
            if ((mFlag[i] & 0x2) != 0) continue; // We only moved the cell in 0-1
            Show(map, g, u1); // skill_getareachar_skillunit_visibilty(unit1, AREA)
            if (ss is not null) // skill_unit_effect(..., 1) on the new cell
                foreach (var bl in CellUnits(map, u1.X, u1.Y)) FollowOnPlace(map, g, u1, ss, bl);
        }
    }

    /// <summary>
    /// skill_unit_effect(flag 4) of a following group (skill.cpp:7809-7850): skill_unit_onout, then skill_unit_onleft for
    /// a target. Only the guild auras and the Neutral Barrier / Stealth Field do something there (skill.cpp:7743-7746,
    /// 7790-7795); UNT_DUMMYSKILL (Warm), UNT_BANDING and UNT_MOONLIT have no onout / onleft case.
    /// </summary>
    private static void FollowOnLeft(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl)
    {
        if (GuildActiveSkills.IsAura(g)) { GuildActiveSkills.AuraOnLeft(map, g, ss, bl); return; }
        var type = g.SkillId switch { MechanicSkills.NC_NEUTRALBARRIER => MechanicSc.NeutralBarrier, MechanicSkills.NC_STEALTHFIELD => MechanicSc.StealthField, _ => 0 };
        if (type == 0 || !bl.Sc.Has(type) || !IsUnitTarget(map, g, ss, bl)) return;
        StatusChange.End(map, bl, type);
    }

    /// <summary>
    /// skill_unit_effect(flag 1) of a following group: skill_unit_onplace for a target. Of these units only the guild
    /// auras and UNT_NEUTRALBARRIER / UNT_STEALTHFIELD have an onplace case (skill.cpp:6661-6671, 6695-6700); Warm and
    /// Banding act from skill_unit_onplace_timer (6831-6856, 7451-7454), so the next unit timer.
    /// </summary>
    private static void FollowOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit ss, Unit bl)
    {
        if (GuildActiveSkills.IsAura(g)) { GuildActiveSkills.AuraOnPlace(map, g, ss, bl); return; }
        if (g.SkillId is not (MechanicSkills.NC_NEUTRALBARRIER or MechanicSkills.NC_STEALTHFIELD) || !IsUnitTarget(map, g, ss, bl)) return;
        OnPlace(map, g, u, bl, map.Now);
    }

    /// <summary>skill_unit_effect's isTarget: group->bl_flag &amp; bl->type and battle_check_target(unit, bl, target_flag).</summary>
    private static bool IsUnitTarget(MapInstance map, SkillUnitGroup g, Unit ss, Unit bl) =>
        map.Data!.Skills.Get(g.SkillId) is { } sk && UnitCheckTarget(map, g, ss, bl, TargetFlag(sk)) > 0;

    /// <summary>map_foreachincell(..., BL_CHAR): the living characters on one cell, in block order.</summary>
    private static List<Unit> CellUnits(MapInstance map, int x, int y)
    {
        var list = new List<Unit>();
        foreach (var bl in map.ForRange(x, y, 0))
            if (bl is Player or Mob or Companion && bl.X == x && bl.Y == y && !bl.IsDead) list.Add(bl);
        return list;
    }

    /// <summary>
    /// unit_blown's move of one skill unit (unit.cpp:1325-1335) into skill_unit_move_unit (skill.cpp:12630-12653): the
    /// players that lose sight of the cell get ZC_SKILL_DISAPPEAR (clif_outsight, before skill_unit_move_unit), the cell
    /// moves (map_moveblock), skill_unit_effect(flag 1) runs on whoever stands on the new cell (MovedOnPlace), then the
    /// area gets ZC_SKILL_ENTRY (skill_getareachar_skillunit_visibilty). An ensemble cell stays where it is, but
    /// clif_outsight has already gone out, so the players at the edge still get ZC_SKILL_DISAPPEAR; the cell is returned
    /// unmoved (clif_blown then uses its old position). Null when the cell is gone.
    /// </summary>
    // Ported from rathena src/map/unit.cpp:1325-1335 and src/map/skill.cpp:12630-12653 (commit 1c33058), GPL-3.0
    internal static SkillUnitCell? MoveUnit(MapInstance map, SkillUnitGroup g, SkillUnitCell u, int nx, int ny)
    {
        var i = g.Units.IndexOf(u);
        if (i < 0 || !u.Alive) return null;
        if (map.Data?.Skills.Get(g.SkillId)?.UnitFlag.Contains("Ensemble") == true) // Ensembles may not be moved around.
        {
            OutSight(map, u, nx, ny); // map_foreachinmovearea(clif_outsight, ...) ran first in unit_blown (unit.cpp:1328)
            return u;
        }
        var moved = MoveCell(map, g, i, nx, ny);
        MovedOnPlace(map, g, moved); // map_foreachincell(skill_unit_effect, ..., 1) (skill.cpp:12651)
        Show(map, g, moved); // skill_getareachar_skillunit_visibilty(su, AREA) (skill.cpp:12652)
        return moved;
    }

    /// <summary>clif_outsight for the players that lose sight of the cell, then map_moveblock (a new cell object with the
    /// same id, since a cell's position is fixed here).</summary>
    private static SkillUnitCell MoveCell(MapInstance map, SkillUnitGroup g, int index, int nx, int ny)
    {
        var u = g.Units[index];
        OutSight(map, u, nx, ny);
        var moved = MovedCell(u, nx, ny, alive: true);
        g.Units[index] = moved;
        return moved;
    }

    /// <summary>map_foreachinmovearea(clif_outsight, unit, AREA_SIZE, dx, dy, BL_PC, unit): ZC_SKILL_DISAPPEAR
    /// (clif_clearchar_skillunit, clif.cpp:5647-5650) to the players that see (x, y) of the cell but not (nx, ny).</summary>
    private static void OutSight(MapInstance map, SkillUnitCell u, int nx, int ny)
    {
        var gone = new ZcSkillDisappear { Gid = (uint)u.Id };
        // only players within AREA_SIZE of the old cell qualify: the square around it, in map.Players' order (perf48)
        foreach (var o in map.ForRange(u.X, u.Y, MapInstance.AreaSize, mobs: false))
            if (o is Player p && Math.Max(Math.Abs(p.X - u.X), Math.Abs(p.Y - u.Y)) <= MapInstance.AreaSize
                && Math.Max(Math.Abs(p.X - nx), Math.Abs(p.Y - ny)) > MapInstance.AreaSize)
                p.Send(gone);
    }

    /// <summary>
    /// map_foreachincell(skill_unit_effect, ..., flag 1) for a cell that was just moved (skill_unit_move_unit,
    /// skill_unit_move_unit_group): skill_unit_onplace, not skill_unit_onplace_timer, for each character on the cell the
    /// group targets (skill.cpp:7809-7850). skill_unit_onplace's switch (skill.cpp:6404-6703) has no case for any unit that
    /// can move this way (the traps without UF_NOKNOCKBACK, Wall of Thorn, SS_SHINKIROU), so only its checks before the
    /// switch matter (6369-6400): the AoE magic on Land Protector and the Maelstrom stop it, the hidden are left alone,
    /// and a target held by SC_VACUUM_EXTREME on a Land Protector cell is let go (6395-6396). Left out: skill_dance_switch
    /// (Dissonance overlap is not modelled) and the Basilica check (not in renewal).
    /// </summary>
    // Ported from rathena src/map/skill.cpp:6357-6400 and 7809-7850 (commit 1c33058), GPL-3.0
    private static void MovedOnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u)
    {
        if (!u.Alive || map.Find(g.SrcId) is not { } ss || map.Data!.Skills.Get(g.SkillId) is not { } sk) return;
        var lpBehavior = map.Data.Battle.Get("land_protector_behavior", 0) != 0;
        foreach (var bl in CellUnits(map, u.X, u.Y))
        {
            if (!u.Alive) break; // skill_unit_effect: !unit->alive
            if (UnitCheckTarget(map, g, ss, bl, TargetFlag(sk)) <= 0) continue; // isTarget
            if ((sk.SkillType & 2) != 0 && g.SkillId != SkillIds.SA_LANDPROTECTOR
                && map.Cells.HasCell(lpBehavior ? bl.X : u.X, lpBehavior ? bl.Y : u.Y, MapCells.CellLandProtector))
                continue; // AoE skills are ineffective
            if (ThirdJobExtras.UnitIneffective(map, bl)) continue; // CELL_CHKMAELSTROM
            if (StatusChange.HasOptionHide(bl) && !sk.Inf2.Contains("TargetHidden")) continue;
            if (bl.Sc.Has(SorcererSc.VacuumExtreme) && map.Cells.HasCell(bl.X, bl.Y, MapCells.CellLandProtector))
                StatusChange.End(map, bl, SorcererSc.VacuumExtreme);
        }
    }

    /// <summary>clif_changemapcell: ZC_UPDATE_MAPINFO.</summary>
    private static ZcUpdateMapinfo MapCellPacket(MapInstance map, int x, int y, int type) =>
        new() { X = (short)x, Y = (short)y, Type = (short)type, MapName = System.Text.Encoding.Latin1.GetBytes(map.ClientName + ".gat") }; // mapindex_getmapname_ext

    // map_setgatcell: the walkable / shootable / water flags of a gat type
    private static int CellBits(MapCells cells, int x, int y) =>
        (cells.HasCell(x, y, MapCells.CellWalkable) ? 1 : 0) | (cells.HasCell(x, y, MapCells.CellShootable) ? 2 : 0)
        | (cells.HasCell(x, y, MapCells.CellWater) ? 4 : 0);

    private static void SetGatCell(MapCells cells, int x, int y, bool walkable, bool shootable, bool water)
    {
        cells.SetCell(x, y, MapCells.CellWalkable, walkable);
        cells.SetCell(x, y, MapCells.CellShootable, shootable);
        cells.SetCell(x, y, MapCells.CellWater, water);
    }

    /// <summary>The gat type a cell's flags stand for (map_getcell CELL_GETTYPE): 0 walkable, 1 wall, 3 water, 5 gap.</summary>
    private static int GatType(int bits) => (bits & 1) != 0 ? ((bits & 4) != 0 ? 3 : 0) : ((bits & 2) != 0 ? 5 : 1);

    /// <summary>skill_delunit's per-skill cleanup (skill.cpp:11795-11799): Ice Wall gives the cell back.</summary>
    private static void OnDelete(MapInstance map, SkillUnitGroup g, SkillUnitCell u)
    {
        // skill.cpp:11782-11788: the snared unit is let go
        if ((g.SkillId == SkillIds.HT_ANKLESNARE || ThirdJobGapSkills.ReleasesSnare(g.SkillId)) && g.Val2 != 0 && map.Find(g.Val2) is { } snared) StatusChange.End(map, snared, Sc.Ankle);
        if (g.SkillId == SkillIds.SA_LANDPROTECTOR // skill.cpp:11801-11802: unless another Land Protector still covers it
            && !Groups(map).Any(o => o != g && o.SkillId == SkillIds.SA_LANDPROTECTOR && o.Units.Any(c => c != u && c.Alive && c.X == u.X && c.Y == u.Y)))
            map.Cells.SetCell(u.X, u.Y, MapCells.CellLandProtector, false);
        if (g.SkillId != SkillIds.WZ_ICEWALL) return;
        SetGatCell(map.Cells, u.X, u.Y, (u.Val2 & 1) != 0, (u.Val2 & 2) != 0, (u.Val2 & 4) != 0);
        map.Cells.SetCell(u.X, u.Y, MapCells.CellIceWall, false);
        var packet = MapCellPacket(map, u.X, u.Y, GatType(u.Val2)); // ALL_SAMEMAP: "hack to avoid clientside cell bug"
        foreach (var p in map.Units.OfType<Player>()) p.Send(packet);
    }

    /// <summary>skill_cell_overlap for Land Protector (skill.cpp:11199-11240, 11329): false = the new cell is not placed.</summary>
    private static bool CellOverlap(MapInstance map, SkillData sk, int x, int y)
    {
        var alive = true;
        var newBlocked = !sk.Inf2.Contains("IsTrap") && !sk.Inf2.Contains("IgnoreLandProtector");
        foreach (var g in Groups(map).ToList())
        {
            foreach (var u in g.Units.Where(c => c.Alive && c.X == x && c.Y == y).ToList())
            {
                if (sk.Id == SkillIds.SA_LANDPROTECTOR)
                {
                    if (g.SkillId == SkillIds.SA_LANDPROTECTOR) { DelUnit(map, g, u); return false; } // offensive Land Protector deletes both
                    var other = map.Data!.Skills.Get(g.SkillId);
                    // it deletes everything except traps and barriers (ranged single units: the whole group, not ported)
                    if (other is null || (!other.Inf2.Contains("IsTrap") && !other.Inf2.Contains("IgnoreLandProtector")) || g.SkillId == SkillIds.WZ_FIREPILLAR)
                        DelUnit(map, g, u);
                }
                else if (g.SkillId == SkillIds.SA_LANDPROTECTOR && newBlocked)
                    alive = false;
                else if (ProfessorSkills.FogBlocked(sk.Id, g.SkillId)) alive = false; // PF_FOGWALL (skill.cpp:11271-11276)
            }
        }
        return alive;
    }

    /// <summary>skill_cell_overlap's HW_GANBANTEIN / LG_EARTHDRIVE case (skill.cpp:11240-11248) over an area: every
    /// skill unit there is removed; a song or dance (UF_RANGEDSINGLEUNIT) goes as a whole group when its centre cell is
    /// in the area (rathena marks that cell with the UF_RANGEDSINGLEUNIT bit of val2; here it is the middle cell of
    /// the group). Guild auras stay.</summary>
    // Ported from rathena src/map/skill.cpp:11199-11248 (commit 1c33058), GPL-3.0
    public static void RemoveUnitsInArea(MapInstance map, int x0, int y0, int x1, int y1)
    {
        foreach (var g in Groups(map).ToList())
        {
            var sk = map.Data!.Skills.Get(g.SkillId);
            if (sk?.Inf2.Contains("IsGuild") == true) continue; // state.guildaura
            if (sk?.UnitFlag.Contains("RangedSingleUnit") == true)
            {
                var live = g.Units.Where(c => c.Alive).ToList();
                if (live.Count == 0) continue;
                int cx = (live.Min(c => c.X) + live.Max(c => c.X)) / 2, cy = (live.Min(c => c.Y) + live.Max(c => c.Y)) / 2;
                if (cx >= x0 && cx <= x1 && cy >= y0 && cy <= y1) DelGroup(map, g);
                continue;
            }
            foreach (var u in g.Units.Where(c => c.Alive && c.X >= x0 && c.X <= x1 && c.Y >= y0 && c.Y <= y1).ToList())
                if (Groups(map).Contains(g)) DelUnit(map, g, u);
        }
    }

    /// <summary>map_find_skill_unit_oncell: a live cell of this skill on (x, y).</summary>
    public static (SkillUnitCell Cell, SkillUnitGroup Group)? FindOnCell(MapInstance map, int x, int y, int skillId)
    {
        foreach (var g in Groups(map))
            if (g.SkillId == skillId)
                foreach (var u in g.Units)
                    if (u.Alive && u.X == x && u.Y == y) return (u, g);
        return null;
    }

    /// <summary>The skill unit cell with this id, if it is still on the map.</summary>
    public static SkillUnitCell? FindCell(MapInstance map, int unitId)
    {
        foreach (var g in Groups(map))
            foreach (var u in g.Units)
                if (u.Id == unitId && u.Alive) return u;
        return null;
    }

    /// <summary>skill_delunit: remove one cell (ZC_SKILL_DISAPPEAR); the group goes when its last cell does.</summary>
    public static void DelUnit(MapInstance map, SkillUnitGroup g, SkillUnitCell u)
    {
        if (!u.Alive) return;
        u.Alive = false;
        OnDelete(map, g, u);
        DelBlock(map, u); // skill_delunit: map_delblock
        map.SendArea(u.X, u.Y, new ZcSkillDisappear { Gid = (uint)u.Id });
        if (g.Units.All(c => !c.Alive)) DelGroup(map, g);
    }

    /// <summary>skill_delunitgroup.</summary>
    public static void DelGroup(MapInstance map, SkillUnitGroup g)
    {
        SkillUsave.OnDelGroup(map, g); // skill_usave_add for a same-map warp (skill.cpp:11952-11968)
        ThirdJobHooks2.OnDelGroup(map, g); // Mechanic masters, Banding (skill.cpp:12015-12035)
        PaladinSkills.OnDelGroup(map, g); // the caster's SC_GOSPEL (skill.cpp:11980-11993)
        ThirdJobExtras.OnDelGroup(map, g); // Maelstrom, Man Hole (skill.cpp:11816-11824)
        ProfessorSkills.OnDelGroup(map, g); // PF_SPIDERWEB (skill.cpp:11996-12016)
        if (g.AmmoConsume && map.Find(g.SrcId) is Player asd) Ammo.Consume(map, asd, g.SkillId, g.SkillLv); // skill.cpp:12062-12063
        foreach (var u in g.Units.Where(u => u.Alive).ToList())
        {
            u.Alive = false;
            OnDelete(map, g, u);
            DelBlock(map, u); // skill_delunit: map_delblock
            map.SendArea(u.X, u.Y, new ZcSkillDisappear { Gid = (uint)u.Id });
        }
        if (!Layers.TryGetValue(map, out var layer)) return;
        layer.Groups.Remove(g);
        if (layer.Groups.Count == 0)
        {
            layer.Timer?.Cancel();
            layer.Timer = null;
        }
        // skill_unit_onout for anyone still standing in it
        foreach (var bl in map.Units.ToList()) OnOut(map, bl);
    }

    /// <summary>Remove every group a unit placed (skill_clear_unitgroup, on death or logout).</summary>
    public static void ClearOwner(MapInstance map, int srcId)
    {
        foreach (var g in Groups(map).Where(g => g.SrcId == srcId).ToList()) DelGroup(map, g);
    }

    /// <summary>skill_unit_timer: expiry, onplace and onplace_timer every 100 ms.</summary>
    // Ported from rathena src/map/skill.cpp:12485-12620 (commit 1c33058), GPL-3.0
    private static void OnTimer(MapInstance map, long tick)
    {
        if (!Layers.TryGetValue(map, out var layer)) return;
        foreach (var g in layer.Groups.ToList())
        {
            if (!layer.Groups.Contains(g)) continue; // deleted by an earlier group this round
            var meteor = g.SkillId == SkillIds.WZ_METEOR || ArchMageSkills.IsFallingUnit(g.SkillId) || ThirdJobHooks2.IsFallingUnit(g.SkillId) || NpcAttackSkills.IsFallingUnit(g.SkillId); // + AG_VIOLENT_QUAKE_ATK, AG_ALL_BLOOM_ATK(2), HN_METEOR_STORM_BUSTER, NPC_RAINOFMETEOR
            var meteorFalls = false;
            if (Elapsed(g, tick) >= g.Limit)
            {
                if (g.UnitId == UntWarpActive)
                {
                    // the warp portal opens (morph to a UNT_WARP_WAITING cell), skill.cpp:12281-12290
                    var sk = map.Data!.Skills.Get(g.SkillId)!;
                    g.UnitId = sk.UnitId2;
                    g.Limit = sk.GetTime(g.SkillLv); // still counted from the group's tick, as rathena does
                    foreach (var u in g.Units.Where(u => u.Alive))
                        map.SendArea(u.X, u.Y, new ZcSpriteChange2 { Aid = (uint)u.Id, Type = 0, Val = (uint)g.UnitId }); // clif_changelook LOOK_BASE
                }
                else if (g.UnitId == UntIceWall)
                {
                    // skill.cpp:12221-12227: the wall loses 50 HP every second instead of expiring
                    g.Limit = tick + g.Interval - g.Tick;
                    foreach (var u in g.Units.Where(u => u.Alive).ToList())
                        if ((u.Val1 -= 50) <= 0) DelUnit(map, g, u);
                    continue;
                }
                else if (meteor && g.Val2 == 1) meteorFalls = true; // deal damage before expiration (skill.cpp:12363-12368)
                else if (g.UnitId is UntBlastMine or UntClaymoreTrap) // skill.cpp:12228-12240 (RENEWAL: Claymore too)
                {
                    g.UnitId = UntUsedTraps;
                    g.Limit = tick + 1500 - g.Tick;
                    continue;
                }
                else if (g.UnitId is UntAnkleSnare or UntSkidTrap or UntLandMine or UntShockwave or UntSandman or UntFlasher
                         or UntFreezingTrap or UntTalkieBox || RangerSkills.IsRangerTrapUnit(g.UnitId))
                {
                    // skill.cpp:12243-12280: an unused trap turns back into its item; a used Ankle Snare / Electric Shocker does not
                    if (!(g.UnitId is UntAnkleSnare or UntElectricShocker && g.Val2 > 0) && map.Find(g.SrcId) is Player)
                        foreach (var u in g.Units.Where(u => u.Alive && u.Val1 > 0))
                            Items.FloorItems.Add(map, map.Data!, new Items.InventoryItem { NameId = g.ItemId != 0 ? g.ItemId : ItemIdTrap, Amount = 1, Identify = true },
                                1, u.X, u.Y, 0, 0, 0, 4, null, false, null, Items.FloorItems.TypeOf(map.Find(g.SrcId)!), new MapBattleRandom(map.Random));
                    DelGroup(map, g);
                    continue;
                }
                else
                {
                    if (MinstrelSkills.ReverberationExpired(map, g, tick)) continue; // skill.cpp:12311-12322
                    if (ThirdJobGapSkills.NetherworldTimer(map, g, tick, true)) continue; // skill.cpp:12311-12322
                    if (WeddingSkills.Expired(map, g)) continue; // UNT_CALLFAMILY (skill.cpp:12292-12306)
                    ThirdJobExtras.OnExpire(map, g, tick); // Feint Bomb (skill.cpp:12325-12332)
                    // the default case is skill_delunit per unit (skill.cpp:12361-12371): each ZC_SKILL_DISAPPEAR first, and
                    // the last unit's skill_delunitgroup (66-73 of skill_delunit) then runs the group's end cases (live batch 50 wm)
                    var alive = g.Units.Where(u => u.Alive).ToList();
                    if (alive.Count == 0) DelGroup(map, g);
                    foreach (var u in alive) DelUnit(map, g, u);
                    continue;
                }
            }
            else if (g.UnitId is UntBlastMine or UntSkidTrap or UntLandMine or UntShockwave or UntSandman or UntFlasher or UntClaymoreTrap
                     or UntFreezingTrap or UntTalkieBox or UntAnkleSnare && g.Units.Any(u => u.Alive && u.Val1 <= 0))
            {
                // skill.cpp:12378-12392: a trap broken by damage turns into a used trap (a full Ankle Snare goes)
                if (g.UnitId == UntAnkleSnare && g.Val2 > 0)
                {
                    foreach (var u in g.Units.Where(u => u.Alive && u.Val1 <= 0).ToList()) DelUnit(map, g, u);
                    continue;
                }
                var look = g.UnitId == UntLandMine ? UntFirePillarActive : UntUsedTraps;
                foreach (var u in g.Units.Where(u => u.Alive))
                    map.SendArea(u.X, u.Y, new ZcSpriteChange2 { Aid = (uint)u.Id, Type = 0, Val = (uint)look }); // clif_changetraplook
                g.Limit = tick - g.Tick + 1500;
                g.UnitId = UntUsedTraps;
                continue;
            }
            else if (MinstrelSkills.ReverberationBroken(map, g, tick)) continue; // skill.cpp:12395-12404
            else if (ThirdJobGapSkills.NetherworldTimer(map, g, tick, false)) continue; // skill.cpp:12395-12404
            else if (GeneticSkills.WallTimer(map, g)) continue; // Wall of Thorn (skill.cpp:12406-12413)
            else if (g.UnitId == UntSanctuary && g.Val1 <= 0) // skill.cpp:12414-12418
            {
                DelGroup(map, g);
                continue;
            }
            else if (meteor) // skill.cpp:12420-12444: no damage until expiration
            {
                if (g.Val2 == 0 && tick - g.Tick >= g.Limit - g.Interval && map.Find(g.SrcId) is { } caster)
                {
                    // the unit expires the next interval: start dropping the meteor
                    foreach (var u in g.Units.Where(u => u.Alive)) // the Arch Mage units show level -1: no skill name yelled
                        UnitSkill.PosEffect(map, caster, g.SkillId, ArchMageSkills.IsFallingUnit(g.SkillId) ? -1 : g.SkillLv, u.X, u.Y, tick);
                    g.Val2 = 1;
                    if (g.SkillId is SkillIds.WZ_METEOR or SummonerSkills.SU_CN_METEOR or SummonerSkills.SU_CN_METEOR2)
                        g.Limit = g.Limit - g.Interval + 700; // all meteors hit 700 ms after the effect starts (skill.cpp:12434-12436; the catnip meteors already fall every 700 ms)
                }
                continue;
            }
            foreach (var u in g.Units.Where(u => u.Alive).ToList())
            {
                if (WallOfThornFire.OnTimer(map, g, u, tick)) continue; // a fire unit on a Wall of Thorn (skill.cpp:6774-6785)
                foreach (var bl in map.UnitsInRange(u.X, u.Y, u.Range).Where(b => u.Covers(b.X, b.Y) && !b.IsDead).ToList())
                {
                    OnPlace(map, g, u, bl, tick);
                    // skill.cpp:7598-7599: a monster hit by the timer of another's unit gets MSC_SKILLUSED
                    if (bl is Mob umd && g.SrcId != bl.Id && !umd.IsDead && TickedNow(map, g, bl, tick) && map.Find(g.SrcId) is { } uss)
                        Units.MobSkills.Event(map, umd, uss, tick, Units.MobSkills.SkillUsedEvent(g.SkillId));
                    if (!u.Alive) break;
                }
                // skill.cpp:12472-12476: a Grand Cross cell goes once its hits are used up
                if (u.Alive && g.SkillId is SkillIds.CR_GRANDCROSS or SkillIds.NPC_GRANDDARKNESS && u.Val1 <= 0) DelUnit(map, g, u);
            }
            if (meteorFalls) DelGroup(map, g); // skill.cpp:12466-12474: the meteor's unit goes once it hit
        }
        foreach (var bl in map.ForMap()) OnOut(map, bl);
    }

    /// <summary>DIFF_TICK(tick, group->tick) for skill_unit_timer_sub's expiry check (skill.cpp:12217-12218).
    /// rathena runs one global unit timer every SKILLUNITTIMER_INTERVAL (skill.cpp:16329) whose phase does not depend on
    /// when a unit is placed, so its first run after a placement comes 0-99 ms later and a unit with Duration 100 (Comet,
    /// Earth Strain) still gets one onplace_timer pass. The timer here starts 100 ms after the first unit of a map (or runs
    /// in step with placements made inside other 100 ms timers), so the first run would land exactly on 100. The first run
    /// a group sees therefore counts at most TimerInterval - 1 ms.</summary>
    internal static long Elapsed(SkillUnitGroup g, long tick)
    {
        var elapsed = tick - g.Tick;
        if (g.TimerSeen) return elapsed;
        g.TimerSeen = true;
        return Math.Min(elapsed, TimerInterval - 1);
    }

    /// <summary>skill_unit_ondamaged: traps and Ice Wall lose HP (unit val1); other units take no damage.</summary>
    // Ported from rathena src/map/skill.cpp:7859-7889 and status.cpp:1522-1526 (status_damage on BL_SKILL) (commit 1c33058), GPL-3.0
    public static long OnDamaged(MapInstance map, Unit? src, SkillUnitCell u, long damage)
    {
        if (!u.Alive || damage <= 0 || GroupOf(map, u) is not { } g) return 0;
        // can_damage_skill: the source types that can damage skill units (default 1, players)
        if (src is not null && (BlTypeOf(src) & map.Data!.Battle.Get("can_damage_skill", 1)) == 0) return 0;
        if (g.UnitId is not (UntBlastMine or UntSkidTrap or UntLandMine or UntShockwave or UntSandman or UntFlasher or UntClaymoreTrap
            or UntFreezingTrap or UntAnkleSnare or UntIceWall or GeneticSkills.UntWallOfThorn or MinstrelSkills.UntReverberation
            or ThirdJobGapSkills.UntNetherworld)) return 0;
        u.Val1 -= (int)Math.Clamp(damage, int.MinValue, int.MaxValue);
        // battle.cpp:7406-7411: a hit Blast Mine is pushed 3 cells (skill_blown on a unit) - not ported, units do not move
        return damage;
    }

    /// <summary>battle_check_target with a skill unit as the target (battle.cpp:7940-7988): traps only for INF2_TARGETTRAP
    /// skills, Ice Wall for anything offensive.</summary>
    // Ported from rathena src/map/battle.cpp:7940-7988 (commit 1c33058), GPL-3.0
    public static bool CanTargetUnit(MapInstance map, SkillUnitCell u, int skillId)
    {
        if (!u.Alive || GroupOf(map, u) is not { } g || map.Data!.Skills.Get(g.SkillId) is not { } gs) return false;
        if (gs.Inf2.Contains("IsTrap") && g.UnitId != UntUsedTraps)
            return skillId == 0 || map.Data.Skills.Get(skillId)?.Inf2.Contains("TargetTrap") == true; // normal attacks hit traps
        return g.SkillId is SkillIds.WZ_ICEWALL or GeneticSkills.GN_WALLOFTHORN;
    }

    private static SkillUnitGroup? GroupOf(MapInstance map, SkillUnitCell u) => Groups(map).FirstOrDefault(g => g.Units.Contains(u));

    private static int BlTypeOf(Unit u) => u switch { Player => 0x1, Mob => 0x2, Companion => 0x8, _ => 0x80 };

    /// <summary>battle_check_target(unit, bl, flag): the BL_SKILL source branch (battle.cpp:8040-8056) before the master's check.</summary>
    // Ported from rathena src/map/battle.cpp:8040-8056 (commit 1c33058), GPL-3.0
    public static int UnitCheckTarget(MapInstance map, SkillUnitGroup g, Unit master, Unit bl, int flag)
    {
        var sk = map.Data!.Skills.Get(g.SkillId);
        if (sk is not null && g.SrcId == bl.Id)
        {
            if (sk.Inf2.Contains("NoTargetSelf")) return -1;
            if (sk.Inf2.Contains("TargetSelf")) return 1;
        }
        return SkillAttack.CheckTarget(master, bl, flag) ? 1 : -1;
    }

    /// <summary>
    /// True once per tick when Hit just set bl's tickset for this group (the onplace timer got past
    /// skill_unitgrouptickset_search); the other cells of the group covering bl this tick stop there in rathena.
    /// </summary>
    private static bool TickedNow(MapInstance map, SkillUnitGroup g, Unit bl, long tick)
    {
        if (g.Interval <= 0) return false;
        var key = map.Data!.Skills.Get(g.SkillId)?.UnitFlag.Contains("NoOverlap") == true ? -g.SkillId : g.GroupId;
        if (!TickSets.TryGetValue(bl, out var set) || !set.TryGetValue(key, out var next) || next != tick + g.Interval) return false;
        var fired = EventTicks.GetOrCreateValue(bl);
        if (fired.TryGetValue(key, out var last) && last == tick) return false;
        fired[key] = tick;
        return true;
    }

    private static readonly ConditionalWeakTable<Unit, Dictionary<int, long>> EventTicks = new();

    /// <summary>skill_unitgrouptickset_search: UF_NOOVERLAP skills share one tickset per skill, the rest one per group.</summary>
    // Ported from rathena src/map/skill.cpp:12120-12155 and 6765-6771 (commit 1c33058), GPL-3.0
    internal static bool Hit(MapInstance map, SkillUnitGroup g, Unit bl, long tick)
    {
        if (g.Interval <= 0) return true;
        var noOverlap = map.Data!.Skills.Get(g.SkillId)?.UnitFlag.Contains("NoOverlap") == true;
        var key = noOverlap ? -g.SkillId : g.GroupId;
        var set = TickSets.GetOrCreateValue(bl);
        if (set.TryGetValue(key, out var next) && tick < next) return false;
        set[key] = tick + g.Interval;
        return true;
    }

    /// <summary>skill_unit_onplace + skill_unit_onplace_timer for the first-job units.</summary>
    // Ported from rathena src/map/skill.cpp:6357-6935 (commit 1c33058), GPL-3.0
    private static void OnPlace(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit bl, long tick)
    {
        if (bl is not (Player or Mob or Companion)) return;
        var ss = map.Find(g.SrcId);
        if (ss is null) { DelGroup(map, g); return; }
        var sk = map.Data!.Skills.Get(g.SkillId)!;
        // skill_unit_onplace's hidden check (skill.cpp:6392): OPTION_HIDE only, a cloaked unit is not protected.
        // skill_unit_onplace_timer has none (6712-6760), and UNT_EPICLESIS reveals the hidden from its timer every 5 s
        // (7350-7359), so it is let through here.
        if (StatusChange.HasOptionHide(bl) && !sk.Inf2.Contains("TargetHidden") && g.UnitId != ArchBishopSkills.UntEpiclesis) return;
        // AoE magic does nothing on Land Protector (skill.cpp:6381, land_protector_behavior 0: the unit's cell)
        if ((sk.SkillType & 2) != 0 && g.SkillId != SkillIds.SA_LANDPROTECTOR
            && map.Cells.HasCell(map.Data.Battle.Get("land_protector_behavior", 0) != 0 ? bl.X : u.X,
                map.Data.Battle.Get("land_protector_behavior", 0) != 0 ? bl.Y : u.Y, MapCells.CellLandProtector))
            return;
        if (ThirdJobExtras.UnitIneffective(map, bl)) return; // standing on a Maelstrom (skill.cpp:6382)
        if (ThirdJobHooks2.OnPlace(map, g, u, ss, bl, sk, tick)) return; // Mechanic / Royal Guard units, Hovering (Skills/ThirdJobHooks2.cs)
        if (PaladinSkills.OnPlace(map, g, u, ss, bl, tick)) return; // UNT_GOSPEL (skill.cpp:7175-7287)
        if (MonsterUnitSkills.OnPlace(map, g, u, ss, bl, sk, tick)) return; // monster units (Skills/MonsterUnitSkills.cs)
        if (ProfessorSkills.OnPlace(map, g, ss, bl, tick)) return; // UNT_FOGWALL, UNT_SPIDERWEB (skill.cpp:6404-6450, 6587-6593)
        if (GuildActiveSkills.AuraOnPlace(map, g, ss, bl)) return; // UNT_GD_* (skill.cpp:6695-6700)
        if (SageSkills.FieldStatus(g.SkillId) is var field and > 0) // skill.cpp:6513-6522
        {
            if (!bl.Sc.Has(field)) StatusChange.ScStart1(map, ss, bl, field, 100, g.SkillLv, g.Limit);
            return;
        }
        switch (g.UnitId)
        {
            case ArchBishopSkills.UntEpiclesis: // skill.cpp:7329-7365
                if (Hit(map, g, bl, tick)) ArchBishopSkills.EpiclesisOnPlace(map, g, u, ss, bl, tick);
                break;
            case UntSafetyWall:
            {
                var swType = g.SkillId == HomunSSkills.MH_STEINWAND ? HomunSSkills.ScStoneWall : Sc.SafetyWall; // skill_get_sc (skill.cpp:6453-6456)
                if (!bl.Sc.Has(swType))
                    StatusChange.ScStart4(map, ss, bl, swType, 100, g.SkillLv, g.SkillId, g.GroupId, 0, g.Limit - (tick - g.Tick));
                break;
            }
            case UntPneuma:
                if (!bl.Sc.Has(Sc.Pneuma))
                    StatusChange.ScStart4(map, ss, bl, Sc.Pneuma, 100, g.SkillLv, g.SkillId, g.GroupId, 0, g.Limit - (tick - g.Tick));
                break;
            case UntDummySkill when g.SkillId is SkillIds.CR_GRANDCROSS or SkillIds.NPC_GRANDDARKNESS:
                // skill.cpp:6886-6891; the target check is battle_check_target with the unit as src (BL_SKILL branch)
                if (UnitCheckTarget(map, g, ss, bl, SkillFlag.BctEnemy) <= 0) return;
                if (!Hit(map, g, bl, tick)) return;
                if (map.Data.Battle.Get("gx_allhit", 0) == 0) u.Val1--;
                // skill.cpp:2920-2928: gx_disptype 1 shows the caster as the source; others get SD_ANIMATION
                SkillAttack.Attack(map, SkillAttack.TypeOf(sk), ss, ss, bl, g.SkillId, g.SkillLv, tick, bl == ss ? 0 : SkillFlag.Animation,
                    map.Data.Battle.Get("gx_disptype", 1) != 0 ? 0 : u.Id);
                break;
            case UntDummySkill when SoulAsceticSkills.HitsFromCaster(g.SkillId): // skill.cpp:6892-6895: the caster is the source
                if (!SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)) return;
                if (!Hit(map, g, bl, tick)) return;
                SkillAttack.Attack(map, SkillAttack.TypeOf(sk), ss, ss, bl, g.SkillId, g.SkillLv, tick, 0);
                break;
            case UntDummySkill:
                // MG_THUNDERSTORM and other area attacks: one hit per interval for each enemy on the cells
                if (g.Interval == -1) return; // WZ_WATERBALL cells only wait to be consumed (skill.cpp:12446)
                if (!SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)) return;
                if (!Hit(map, g, bl, tick)) return;
                SkillAttack.Attack(map, SkillAttack.TypeOf(sk), ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                break;
            case UntWarpWaiting:
            {
                // skill.cpp:6476-6506: a player who walked onto the cell goes through; a monster with mob_warp&2 is warped
                // (unit_warp, CLR_TELEPORT) without using up the portal, to this map or another (Units/MobWarp.cs)
                var working = g.Val1 & 0xffff;
                if (bl is Mob md)
                {
                    if ((map.Data.Battle.Get("mob_warp", 0) & 2) != 0 && g.WarpMap is { } mdest
                        && (mdest == map.Name ? map : map.World?.Map(mdest)) is { } mto) // Map not available on this map-server
                        MobWarp.Warp(map, md, mto, g.Val2 >> 16, g.Val2 & 0xffff, VanishType.Teleport);
                    return;
                }
                if (bl is not Player sd || working != 0 || sd.ToX != u.X || sd.ToY != u.Y || g.WarpMap is not { } dest || map.World is not { } world)
                    return;
                int wx = g.Val2 >> 16, wy = g.Val2 & 0xffff, uses = g.Val1 >> 16;
                if (--uses <= 0) DelGroup(map, g);
                if (dest == map.Name && wx == sd.X && wy == sd.Y) working = 1; // "we break it because officials break it"
                g.Val1 = (uses << 16) | working;
                _ = world.WarpAsync(sd, dest, wx, wy, map.Random); // pc_setpos CLR_TELEPORT
                break;
            }
            case UntSanctuary:
            {
                // skill.cpp:6919-6943 (the group tickset is taken first, skill.cpp:6770-6776)
                if (!Hit(map, g, bl, tick)) return;
                var ts = Combat.StatusOf(bl);
                if (StatusChange.IsUndead(ts.Race, ts.DefEle, map.Data!.Battle) || ts.Race == RcDemon)
                {
                    // only damage enemies with offensive Sanctuary
                    if (SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)
                        && SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id) != 0)
                        g.Val1--; // reduce the number of targets that can still be hit
                }
                else
                {
                    if (bl is Mob { Data.Class: Data.MobClass.Battlefield }) return;
                    if (bl is Mob { Data.Id: MobIdEmperium }) return; // RENEWAL
                    if (Combat.Hp(bl) >= Combat.MaxHp(bl)) return;
                    var heal = MagicAttack.Heal(Combat.Side(ss), Combat.Side(bl), map.Data!, new MapBattleRandom(map.Random), g.SkillId, g.SkillLv, true);
                    if (RebellionSkills.StatusIsImmune(map, bl) != 0) heal = 0; // status_isimmune (skill.cpp:6935-6936)
                    Units.Disguise.SendAreaWos(map, bl, bl.X, bl.Y, new ZcUseSkill
                    {
                        SkillId = (ushort)SkillIds.AL_HEAL, Level = Math.Min(heal, short.MaxValue), TargetAid = (uint)bl.Id, SrcAid = (uint)u.Id, Result = 1,
                    }, c => c.TargetAid = Units.Disguise.SelfId(bl)); // clif_skill_nodamage(unit, bl, AL_HEAL, heal): a disguised target gets its copy
                    SkillHelpers.Heal(map, bl, NinjaGunHooks.HealOrDamage(bl, heal), 0); // SC_AKAITSUKI (skill.cpp:6939-6940)
                }
                break;
            }
            case UntFirePillarWaiting: // skill.cpp:6971-6974: an enemy steps on it, it turns active
                if (!SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)) return;
                if (!Hit(map, g, bl, tick)) return;
                Place(map, ss, g.SkillId, g.SkillLv, u.X, u.Y, tick, 1);
                DelUnit(map, g, u);
                break;
            case UntFirePillarActive: // skill.cpp:7082-7125 with skill_trap_splash's default case
            {
                if (!SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)) return;
                if (!Hit(map, g, bl, tick)) return;
                var splash = sk.GetSplash(g.SkillLv);
                var type = SkillAttack.TypeOf(sk);
                if (splash == 0) SkillAttack.Attack(map, type, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                else
                    foreach (var t in map.UnitsInRange(u.X, u.Y, splash).Where(t => !t.IsDead && Math.Max(Math.Abs(t.X - u.X), Math.Abs(t.Y - u.Y)) <= splash).ToList())
                        if (SkillAttack.CheckTarget(ss, t, SkillFlag.BctEnemy))
                            SkillAttack.Attack(map, type, ss, ss, t, g.SkillId, g.SkillLv, tick, 0, u.Id);
                g.Limit = tick - g.Tick + 1500;
                g.UnitId = UntUsedTraps; // so it does not go off again for everyone else in the area
                break;
            }
            case UntQuagmire: // skill.cpp:6508-6511
                if (!bl.Sc.Has(Sc.Quagmire) && SkillAttack.CheckTarget(ss, bl, g.Target))
                    StatusChange.ScStart4(map, ss, bl, Sc.Quagmire, 100, g.SkillLv, g.GroupId, 0, 0, g.Limit);
                break;
            case UntVenomDust: // skill.cpp:7054-7057
                if (!SkillAttack.CheckTarget(ss, bl, TargetFlag(sk)) || !Hit(map, g, bl, tick)) return;
                if (!bl.Sc.Has(Sc.Poison))
                    StatusChange.Start(map, ss, bl, Sc.Poison, 10000, g.SkillLv, g.SrcId, 0, 0, UnitSkill.Time2(map, g.SkillId, g.SkillLv));
                break;
            case UntTalkieBox: // skill.cpp:7125-7135
                if (g.SrcId == bl.Id || g.Val2 != 0) break;
                map.SendArea(u.X, u.Y, new ZcTalkboxChatcontents { Aid = (uint)u.Id, Message = g.ValStr ?? [] }); // clif_talkiebox
                g.UnitId = UntUsedTraps;
                map.SendArea(u.X, u.Y, new ZcSpriteChange2 { Aid = (uint)u.Id, Type = 0, Val = UntUsedTraps }); // clif_changetraplook
                g.Limit = tick - g.Tick + 5000;
                g.Val2 = -1;
                break;
            case UntDemonstration: // skill.cpp:7171-7173
                if (!SkillAttack.CheckTarget(ss, bl, g.Target) || !Hit(map, g, bl, tick)) return;
                SkillAttack.Attack(map, BattleFlagType.Weapon, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                break;
            case UntSkidTrap: // skill.cpp:6976-6993
            {
                if (!TrapCanHit(map, g, sk, ss, bl, tick)) return;
                // knock back away from the position of the caster during placement
                var dir = CalcDirXy(bl.X, bl.Y, g.Val1 >> 16, g.Val1 & 0xFFFF, 6);
                Knockback.Blown(map, ss, bl, sk.GetBlewCount(g.SkillLv), dir, BlownFlag.None);
                UsedTrapLook(map, g);
                g.UnitId = UntUsedTraps;
                g.Limit = tick - g.Tick + 1500;
                StatusChange.ScStart1(map, ss, bl, Sc.Stop, 100, 0, UnitSkill.Time2(map, g.SkillId, g.SkillLv)); // RENEWAL: stopped for 3 s
                break;
            }
            case UntAnkleSnare: // skill.cpp:6995-7035
            {
                if (g.Val2 != 0 || !TrapCanHit(map, g, sk, ss, bl, tick)) return;
                long sec = UnitSkill.Time2(map, g.SkillId, g.SkillLv);
                var mintime = 30L * (Combat.Side(ss).Level + 100);
                sec = Math.Max(sec * Combat.StatusOf(bl).Agi / -200 + sec, mintime);
                if (StatusChange.Start(map, ss, bl, Sc.Ankle, 10000, g.SkillLv, g.GroupId, 0, 0, sec, ScStart.NoRateDef))
                {
                    if (bl.Sc.Get(Sc.Ankle) is { EndTick: > 0 } ankle) sec = Math.Max(0, ankle.EndTick - tick);
                    if (!(bl is Mob m && (m.Mode & MobMode.KnockbackImmune) != 0)) // unit_blown_immune
                    {
                        Knockback.MovePos(map, bl, u.X, u.Y, false, false);
                        Combat.FixPos(map, bl);
                    }
                    g.Val2 = bl.Id;
                }
                else sec = 3000; // couldn't trap it?
                map.SendArea(u.X, u.Y, new ZcSkillUpdate { Gid = (uint)u.Id }); // clif_skillunit_update
                // the trap shows again: you stepped on it
                map.SendArea(u.X, u.Y, new ZcSpriteChange2 { Aid = (uint)u.Id, Type = 0, Val = (uint)UntAnkleSnare });
                g.Limit = tick - g.Tick + sec;
                g.Interval = -1;
                u.Range = 0;
                break;
            }
            case UntLandMine or UntBlastMine or UntShockwave or UntSandman or UntFlasher or UntFreezingTrap or UntClaymoreTrap:
            {
                // skill.cpp:7078-7123
                if (!TrapCanHit(map, g, sk, ss, bl, tick)) return;
                if (g.UnitId == UntFlasher && bl is Mob { Data.Class: Data.MobClass.Boss } && Combat.StatusOf(bl).Race == RcPlant) return;
                // Sandman and Freezing Trap are centered on the unit that set them off
                Unit? center = g.UnitId is UntSandman or UntFreezingTrap ? bl : null;
                TrapSplash(map, g, u, sk, ss, bl, center, tick);
                UsedTrapLook(map, g);
                g.Limit = tick - g.Tick + 1500;
                g.UnitId = UntUsedTraps; // so it does not go off again for everyone else in the area
                break;
            }
            case UntElectricShocker: // skill.cpp:7043-7052
            {
                if (bl.Id == ss.Id || !TrapCanHit(map, g, sk, ss, bl, tick)) return;
                if (StatusChange.Start(map, ss, bl, RangerSc.ElectricShocker, 10000, g.SkillLv, g.GroupId, 0, 0,
                        UnitSkill.Time2(map, g.SkillId, g.SkillLv), ScStart.NoRateDef))
                {
                    map.MoveBlock(bl, u.X, u.Y);
                    Combat.FixPos(map, bl);
                }
                TrapSplash(map, g, u, sk, ss, bl, null, tick);
                g.UnitId = UntUsedTraps; // changed id so it does not invoke a for each in area again
                break;
            }
            case UntMagentaTrap or UntCobaltTrap or UntMaizeTrap or UntVerdureTrap or UntFiringTrap or UntIceboundTrap or UntClusterBomb:
            {
                // skill.cpp:7059-7120: the element traps do not work on players; none of them goes off under the caster
                if (g.UnitId is UntMagentaTrap or UntCobaltTrap or UntMaizeTrap or UntVerdureTrap && bl is Player) return;
                if (bl.Id == ss.Id || !TrapCanHit(map, g, sk, ss, bl, tick)) return;
                TrapSplash(map, g, u, sk, ss, bl, null, tick);
                UsedTrapLook(map, g);
                g.Limit = tick - g.Tick + (g.UnitId == UntFiringTrap ? 0 : 1500);
                g.UnitId = UntUsedTraps;
                break;
            }
            case UntMagnus:
                // RENEWAL: everything the unit targets (Target: Enemy), not only undead and demons
                if (!SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)) return;
                if (!Hit(map, g, bl, tick)) return;
                SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
                break;
            case UntFireWall:
                if (!SkillAttack.CheckTarget(ss, bl, SkillFlag.BctEnemy)) return;
                if (!Hit(map, g, bl, tick)) return;
                // "Take into account these hit more times than the timer interval can handle."
                var count = 0;
                int x = bl.X, y = bl.Y;
                do
                    SkillAttack.Attack(map, BattleFlagType.Magic, ss, ss, bl, g.SkillId, g.SkillLv, tick + (long)count * g.Interval, 0, u.Id);
                while (g.Interval > 0 && --u.Val2 > 0 && x == bl.X && y == bl.Y && ++count < TimerInterval / g.Interval && !bl.IsDead);
                if (u.Val2 <= 0) DelUnit(map, g, u);
                break;
            default:
                ThirdJobExtras.UnitOnPlace(map, g, u, ss, bl, tick, () => Hit(map, g, bl, tick)); // third-job units
                break;
        }
    }

    private static bool IsTrapUnit(int unitId) => unitId is UntBlastMine or UntSkidTrap or UntAnkleSnare or UntLandMine or UntShockwave
        or UntSandman or UntFlasher or UntFreezingTrap or UntClaymoreTrap or UntTalkieBox;

    /// <summary>skill_unitsetting's target: WZ_QUAGMIRE, AM_DEMONSTRATION and the trap skills (not RL_B_TRAP) hit everyone on
    /// a versus map when the caster's type is in gvg_traps_target_all (default BL_PC) (skill.cpp:5836-5876).</summary>
    private static int PlaceTarget(MapInstance map, Unit src, SkillData sk)
    {
        var target = TargetFlag(sk);
        var bctall = map.Data!.Battle.Get("gvg_traps_target_all", 1); // BL_PC
        if (bctall == 0 || ((int)SkillDamageAdjust.TypeOf(src) & bctall) == 0 || map.World is not { } w || !WoeBattle.FlagVs(w, map.Name)) return target;
        return sk.Id is SkillIds.WZ_QUAGMIRE or SkillIds.AM_DEMONSTRATION || (IsVsTrap(sk.Id) && sk.Id != RebellionSkills.RL_B_TRAP)
            ? SkillFlag.BctAll : target;
    }

    private static bool IsVsTrap(int skillId) => skillId is SkillIds.HT_SKIDTRAP or MercenarySkills.MA_SKIDTRAP or SkillIds.HT_ANKLESNARE
        or SkillIds.HT_SHOCKWAVE or SkillIds.HT_SANDMAN or MercenarySkills.MA_SANDMAN or SkillIds.HT_CLAYMORETRAP or SkillIds.HT_LANDMINE
        or MercenarySkills.MA_LANDMINE or SkillIds.HT_FLASHER or SkillIds.HT_FREEZINGTRAP or MercenarySkills.MA_FREEZINGTRAP
        or SkillIds.HT_BLASTMINE or RangerSkills.RA_ELECTRICSHOCKER or RangerSkills.RA_CLUSTERBOMB or RangerSkills.RA_MAGENTATRAP
        or RangerSkills.RA_COBALTTRAP or RangerSkills.RA_MAIZETRAP or RangerSkills.RA_VERDURETRAP or RangerSkills.RA_FIRINGTRAP
        or RangerSkills.RA_ICEBOUNDTRAP or ThirdJobGapSkills.SC_ESCAPE;

    /// <summary>skill_get_unit_target: the battle_check_target flag of the skill's units.</summary>
    public static int TargetFlag(SkillData sk) => sk.UnitTarget.ToLowerInvariant() switch
    {
        "all" => SkillFlag.BctAll,
        "party" => SkillFlag.BctParty,
        "self" => SkillFlag.BctSelf,
        "noenemy" or "friend" => SkillFlag.BctNoEnemy,
        "noone" => 0,
        _ => SkillFlag.BctEnemy,
    };

    /// <summary>skill_unit_timer_sub_onplace's checks for a trap (skill.cpp:12178-12192) and its tickset.</summary>
    private static bool TrapCanHit(MapInstance map, SkillUnitGroup g, SkillData sk, Unit ss, Unit bl, long tick)
    {
        // RENEWAL: Ankle Snare and Skid Trap can no longer trap bosses
        if (g.UnitId is UntAnkleSnare or UntSkidTrap && bl is Mob m && (m.Mode & MobMode.StatusImmune) != 0) return false;
        if (!SkillAttack.CheckTarget(ss, bl, g.Target)) return false;
        return Hit(map, g, bl, tick);
    }

    /// <summary>HT_SPRINGTRAP (springtrap.cpp): the trap becomes a used trap that goes 1.5 s later.</summary>
    public static void Spring(MapInstance map, SkillUnitGroup g, SkillUnitCell u, long tick)
    {
        g.UnitId = UntUsedTraps;
        map.SendArea(u.X, u.Y, new ZcSpriteChange2 { Aid = (uint)u.Id, Type = 0, Val = UntUsedTraps });
        g.Limit = tick + 1500 - g.Tick;
    }

    /// <summary>skill_detonator: RA_DETONATOR sets off one of the caster's traps.</summary>
    // Ported from rathena src/map/skill.cpp:11122-11177 (commit 1c33058), GPL-3.0
    public static void Detonate(MapInstance map, SkillUnitGroup g, SkillUnitCell u, Unit src)
    {
        var unitId = g.UnitId;
        if (g.SrcId != src.Id || unitId is not (UntBlastMine or UntSandman or UntClaymoreTrap or UntTalkieBox or UntClusterBomb
                or UntFiringTrap or UntIceboundTrap)) return;
        if (unitId == UntTalkieBox)
        {
            map.SendArea(u.X, u.Y, new ZcTalkboxChatcontents { Aid = (uint)u.Id, Message = g.ValStr ?? [] }); // clif_talkiebox
            g.Val2 = -1;
        }
        else if (map.Data!.Skills.Get(g.SkillId) is { } sk)
        {
            // the splash is centred on the trap; its tick is the group's (map_foreachinrange(..., group->tick))
            // one map_foreachinrange: with BL_SKILL the other traps come before the monsters (skill.cpp:11157-11163)
            SplashArea(map, g, u, sk, src, u.X, u.Y, sk.GetSplash(g.SkillLv), g.Tick);
        }
        if (!Groups(map).Contains(g)) return;
        map.SendArea(u.X, u.Y, new ZcSpriteChange2 { Aid = (uint)u.Id, Type = 0, Val = UntUsedTraps }); // clif_changetraplook
        g.UnitId = UntUsedTraps;
        g.Limit = map.Now - g.Tick + (unitId == UntTalkieBox ? 5000 : unitId is UntClusterBomb or UntIceboundTrap ? 2500 : unitId == UntFiringTrap ? 0 : 1500);
    }

    /// <summary>
    /// skill_trap_splash on another skill unit (skill.cpp:11341-11465; Claymore 11432-11456, Firing / Icebound 11418-11431).
    /// battle_check_target uses the trap as source, so the current skill is the trap's own (TargetTrap: other traps are
    /// enemies, battle.cpp:7940-7988). Claymore turns the traps it hits into used traps (1.5 s), Firing / Icebound skip used
    /// traps; then the unit takes the hit (skill_unit_ondamaged).
    /// </summary>
    private static void SplashOnSkillUnit(MapInstance map, SkillUnitGroup g, SkillUnitCell u, SkillData sk, Unit src, SkillUnitBl su, int flag, long tick)
    {
        if (su.Cell == u || su.Group is not { } tg) return; // src->id == bl->id
        if (!SkillUnitBlocks.CheckTarget(src, su, flag, g.SkillId)) return;
        if (g.UnitId == UntClaymoreTrap)
        {
            if (tg.UnitId is UntClaymoreTrap or UntLandMine or UntBlastMine or UntShockwave or UntSandman or UntFlasher
                or UntFreezingTrap or UntFiringTrap or UntIceboundTrap)
            {
                map.SendArea(su.Cell.X, su.Cell.Y, new ZcSpriteChange2 { Aid = (uint)su.Id, Type = 0, Val = UntUsedTraps });
                tg.Limit = map.Now - tg.Tick + 1500;
                tg.UnitId = UntUsedTraps;
            }
            SkillAttack.Attack(map, SkillAttack.TypeOf(sk), src, src, su, g.SkillId, g.SkillLv, tick, SplitCount(map, g, u, sk, src), u.Id);
        }
        else if (tg.UnitId != UntUsedTraps) RangerSkills.TrapSplash(map, g, u, src, su, tick);
    }

    /// <summary>
    /// skill_trap_splash's default case (skill.cpp:11457-11463): an NK_SPLASHSPLIT trap (Claymore, Blast Mine) splits its
    /// damage by the enemy characters within its splash of the trap cell, counted again for each target
    /// (map_foreachinallrange(skill_area_sub, ..., BL_CHAR, BCT_ENEMY, skill_area_sub_count), at least 1); other traps pass 0.
    /// Live batch 45 "tr" (item 207): rathena split a Claymore's 2 targets, about 255 each; ro_server hit both for about 500.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:11457-11463 (commit 1c33058), GPL-3.0
    private static int SplitCount(MapInstance map, SkillUnitGroup g, SkillUnitCell u, SkillData sk, Unit ss)
    {
        if (!sk.Nk.Contains("SplashSplit")) return 0;
        var r = sk.GetSplash(g.SkillLv);
        return Math.Max(1, SkillAttack.ForEachInArea(map, u.X - r, u.Y - r, u.X + r, u.Y + r, ss, SkillFlag.BctEnemy, null, hidden: true));
    }

    /// <summary>
    /// skill_pos_maxcount_check (skill.cpp:477-506): a UF_NOREITERATION skill fails where a unit it may not stack with is
    /// near (skill_check_unit_range, unless the type is in skill_reiteration), a UF_NOFOOTSET skill where a character
    /// stands (skill_check_unit_range2, when the type is in skill_nofootset; monsters only look at monsters); then the
    /// ActiveInstance part (unit_skillunit_maxcount, unit.cpp:3504-3509): when type is in land_skill_limit (default
    /// BL_PC | BL_HOM), a caster already keeping ActiveInstance.Max groups of this skill cannot place another. A player
    /// gets clif_skill_fail. type is the caster's own at cast end, BL_PC for Fire Wall's request check (unit.cpp:2645).
    /// </summary>
    // Ported from rathena src/map/skill.cpp:477-506, 3352-3530 (commit 1c33058), GPL-3.0
    public static bool PosMaxCountCheck(MapInstance map, Unit src, int x, int y, int skillId, int lv, int type, bool displayFailure)
    {
        var data = map.Data!;
        if (data.Skills.Get(skillId) is { } rs)
        {
            if ((type & data.Battle.Get("skill_reiteration", 0)) == 0 && rs.UnitFlag.Contains("NoReiteration") && CheckUnitRange(map, src, x, y, rs, lv)
                || (type & data.Battle.Get("skill_nofootset", (int)BlType.Pc)) != 0 && rs.UnitFlag.Contains("NoFootSet") && CheckUnitRange2(map, src, x, y, rs, lv))
            {
                if (displayFailure && src is Player fsd) UnitSkill.Fail(fsd, skillId);
                return false;
            }
        }
        var maxcount = data.Skills.Get(skillId)?.GetMaxCount(lv) ?? 0;
        if ((type & data.Battle.Get("land_skill_limit", 9)) == 0 || maxcount <= 0) return true;
        foreach (var g in Groups(map))
            if (g.SrcId == src.Id && g.SkillId == skillId && --maxcount == 0) break;
        if (maxcount > 0) return true;
        if (displayFailure && src is Player sd) UnitSkill.Fail(sd, skillId);
        return false;
    }

    private const int MaxSquareLayout = 5; // MAX_SQUARE_LAYOUT (skill.hpp)

    /// <summary>skill_check_unit_range: a live unit within unit range + layout of (x, y) (players only use the range) that
    /// the new skill may not stack with (skill_check_unit_range_sub).</summary>
    private static bool CheckUnitRange(MapInstance map, Unit src, int x, int y, SkillData sk, int lv)
    {
        var layout = sk.GetUnitLayout(lv);
        if (layout is -1 or > MaxSquareLayout) return false;
        var range = (src is Player ? sk.GetUnitRange(lv) : 0) + layout;
        foreach (var g in Groups(map))
            if (g.Units.Any(u => u.Alive && Math.Abs(u.X - x) <= range && Math.Abs(u.Y - y) <= range) && Blocks(map, sk.Id, g.SkillId))
                return true;
        return false;

        static bool Blocks(MapInstance map, int skillId, int gSkill)
        {
            switch (skillId)
            {
                case SkillIds.AL_PNEUMA when gSkill == SkillIds.SA_LANDPROTECTOR: // Pneuma doesn't work even if one cell overlaps it
                    return true;
                case SkillIds.AL_PNEUMA or HomunSSkills.MH_STEINWAND or SkillIds.MG_SAFETYWALL or ShadowChaserSkills.SC_MAELSTROM:
                    return gSkill is HomunSSkills.MH_STEINWAND or SkillIds.MG_SAFETYWALL or SkillIds.AL_PNEUMA or ShadowChaserSkills.SC_MAELSTROM;
                case SkillIds.AL_WARP or SkillIds.HT_SKIDTRAP or MercenarySkills.MA_SKIDTRAP or SkillIds.HT_LANDMINE or MercenarySkills.MA_LANDMINE
                    or SkillIds.HT_ANKLESNARE or SkillIds.HT_SHOCKWAVE or SkillIds.HT_SANDMAN or MercenarySkills.MA_SANDMAN or SkillIds.HT_FLASHER
                    or SkillIds.HT_FREEZINGTRAP or MercenarySkills.MA_FREEZINGTRAP or SkillIds.HT_BLASTMINE or SkillIds.HT_CLAYMORETRAP
                    or SkillIds.HT_TALKIEBOX or RangerSkills.RA_ELECTRICSHOCKER or RangerSkills.RA_CLUSTERBOMB or RangerSkills.RA_MAGENTATRAP
                    or RangerSkills.RA_COBALTTRAP or RangerSkills.RA_MAIZETRAP or RangerSkills.RA_VERDURETRAP or RangerSkills.RA_FIRINGTRAP
                    or RangerSkills.RA_ICEBOUNDTRAP or ShadowChaserSkills.SC_DIMENSIONDOOR or ShadowChaserSkills.SC_BLOODYLUST
                    or MinstrelSkills.NPC_REVERBERATION or GeneticSkills.GN_THORNS_TRAP or RebellionSkills.RL_B_TRAP or ThirdJobGapSkills.SC_ESCAPE:
                    // not stackable on themselves and traps (including Venom Dust, which has no IsTrap)
                    return skillId == gSkill || map.Data!.Skills.Get(gSkill)?.Inf2.Contains("IsTrap") == true
                        || gSkill is SkillIds.AS_VENOMDUST or HomunSkills.MH_POISON_MIST;
                default: // avoid stacking with the same kind of unit
                    return gSkill == skillId;
            }
        }
    }

    /// <summary>skill_check_unit_range2 (UF_NOFOOTSET): a character within unit range + layout (Ice Wall 2, Man Hole 0).
    /// With the type in skill_nofootset every character counts, else a monster only looks for monsters, else nothing.
    /// The dead do not count (except for Warp Portal), nor an Emperium under Demonstration.</summary>
    private static bool CheckUnitRange2(MapInstance map, Unit src, int x, int y, SkillData sk, int lv)
    {
        int range;
        if (sk.Id == SkillIds.WZ_ICEWALL) range = 2;
        else if (sk.Id == ShadowChaserSkills.SC_MANHOLE) range = 0;
        else
        {
            var layout = sk.GetUnitLayout(lv);
            if (layout is -1 or > MaxSquareLayout) return false;
            range = sk.GetUnitRange(lv) + layout;
        }
        var mobsOnly = (Combat.BlTypeBits(src) & map.Data!.Battle.Get("skill_nofootset", (int)BlType.Pc)) == 0;
        if (mobsOnly && src is not Mob) return false; // don't check
        // BL_CHAR (map.hpp:309): players, monsters, homunculi, mercenaries and elementals; not NPCs, floor items or pets
        const int BlChar = (int)(BlType.Pc | BlType.Mob | BlType.Hom | BlType.Mer | BlType.Elem);
        return map.UnitsInRange(x, y, range).Any(bl => (Combat.BlTypeBits(bl) & (mobsOnly ? (int)BlType.Mob : BlChar)) != 0
            && Math.Abs(bl.X - x) <= range && Math.Abs(bl.Y - y) <= range
            && (!bl.IsDead || sk.Id == SkillIds.AL_WARP)
            && !(sk.Id == SkillIds.AM_DEMONSTRATION && bl is Mob { Data.Id: MobIdEmperium }));
    }

    /// <summary>skill_destroy_trap (swordman/trample.cpp:18-49): the splash a trap sets off when LG_TRAMPLE destroys it.</summary>
    // Ported from rathena src/map/skills/swordman/trample.cpp:18-49 (commit 1c33058), GPL-3.0
    public static void DestroyTrapSplash(MapInstance map, SkillUnitGroup g, SkillUnitCell u, long tick)
    {
        if (g.UnitId is not (UntClaymoreTrap or UntFiringTrap or UntIceboundTrap or UntLandMine or UntBlastMine or UntShockwave
                or UntSandman or UntFlasher or UntFreezingTrap or UntClusterBomb)) return;
        if (map.Data!.Skills.Get(g.SkillId) is not { } sk || sk.GetSplash(g.SkillLv) == 0 || map.Find(g.SrcId) is not { } ss) return;
        TrapSplash(map, g, u, sk, ss, ss, null, tick);
    }

    /// <summary>clif_changetraplook(UNT_USED_TRAPS) for every cell of the group.</summary>
    private static void UsedTrapLook(MapInstance map, SkillUnitGroup g)
    {
        foreach (var c in g.Units.Where(c => c.Alive))
            map.SendArea(c.X, c.Y, new ZcSpriteChange2 { Aid = (uint)c.Id, Type = 0, Val = UntUsedTraps });
    }

    /// <summary>The splash of a trap that went off: skill_trap_splash (skill.cpp, default and UNT_SANDMAN cases).</summary>
    private static void TrapSplash(MapInstance map, SkillUnitGroup g, SkillUnitCell u, SkillData sk, Unit ss, Unit bl, Unit? center, long tick)
    {
        var type = SkillAttack.TypeOf(sk);
        var impl = SkillImpls.Get(g.SkillId);
        var splash = sk.GetSplash(g.SkillLv);
        if (splash == 0)
        {
            // if no splash range, it only hits the unit that activated the trap
            if (sk.Nk.Contains("NoDamage")) impl?.ApplyAdditionalEffects(map, ss, bl, g.SkillLv, tick, (int)BattleFlagType.Misc, DamageLevel.Def);
            else SkillAttack.Attack(map, type, ss, ss, bl, g.SkillId, g.SkillLv, tick, 0, u.Id);
            return;
        }
        SplashArea(map, g, u, sk, ss, center?.X ?? u.X, center?.Y ?? u.Y, splash, tick);
    }

    /// <summary>
    /// map_foreachinrange(skill_trap_splash, center, splash, bl_flag, unit, tick): one search in block order. Claymore,
    /// Firing and Icebound traps search bl_flag|BL_SKILL (skill.cpp:7090-7095 stepped on, 11157-11160 skill_detonator,
    /// swordman/trample.cpp:28-31 skill_destroy_trap), so the other skill units come in their blocks among the players,
    /// before every monster (map.cpp:868-894); the other traps reach the characters alone.
    /// </summary>
    // Ported from rathena src/map/skill.cpp:7088-7111, 11157-11163, 11340-11465 (commit 1c33058), GPL-3.0
    private static void SplashArea(MapInstance map, SkillUnitGroup g, SkillUnitCell u, SkillData sk, Unit ss, int cx, int cy, int splash, long tick)
    {
        var type = SkillAttack.TypeOf(sk);
        var impl = SkillImpls.Get(g.SkillId);
        var flag = g.Target; // sg->target_flag (skill.cpp:11362)
        var skills = g.UnitId is UntClaymoreTrap or UntFiringTrap or UntIceboundTrap;
        foreach (var t in map.UnitsInRange(cx, cy, splash, skills: skills).Where(t => Math.Max(Math.Abs(t.X - cx), Math.Abs(t.Y - cy)) <= splash
                     && (t is SkillUnitBl { Cell.Alive: true } || !t.IsDead && t is Player or Mob or Companion)).ToList())
        {
            if (t is SkillUnitBl sb)
            {
                if (SkillUnitBlocks.Of(map, sb.Cell) is { } su) SplashOnSkillUnit(map, g, u, sk, ss, su, flag, tick);
                continue;
            }
            if (!SkillAttack.CheckTarget(ss, t, flag)) continue;
            if (g.UnitId == UntSandman) impl?.ApplyAdditionalEffects(map, ss, t, g.SkillLv, tick, (int)BattleFlagType.Misc, DamageLevel.Def);
            else if (RangerSkills.IsRangerTrapUnit(g.UnitId)) RangerSkills.TrapSplash(map, g, u, ss, t, tick);
            else SkillAttack.Attack(map, type, ss, ss, t, g.SkillId, g.SkillLv, tick, SplitCount(map, g, u, sk, ss), u.Id);
        }
    }

    /// <summary>skill_unit_onout: Safety Wall and Pneuma end once the unit is off their cells.</summary>
    private static void OnOut(MapInstance map, Unit bl)
    {
        foreach (var type in new[] { Sc.SafetyWall, Sc.Pneuma })
        {
            if (bl.Sc.Get(type) is not { } sce) continue;
            var g = Group(map, sce.Val3);
            if (g is null || !g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y)))
                StatusChange.End(map, bl, type);
        }
        // MH_STEINWAND's SC_STONE_WALL (skill.cpp:7632-7635): its val3 is the MDEF, so the walls are looked up by skill
        if (bl.Sc.Has(HomunSSkills.ScStoneWall)
            && !Groups(map).Any(g => g.SkillId == HomunSSkills.MH_STEINWAND && g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y))))
            StatusChange.End(map, bl, HomunSSkills.ScStoneWall);
        // skill_unit_onleft (skill.cpp:7720-7722): off the field, its status ends
        foreach (var fieldSkill in new[] { SkillIds.SA_VOLCANO, SkillIds.SA_DELUGE, SkillIds.SA_VIOLENTGALE })
        {
            var type = SageSkills.FieldStatus(fieldSkill);
            if (bl.Sc.Has(type) && !Groups(map).Any(g => g.SkillId == fieldSkill && g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y))))
                StatusChange.End(map, bl, type);
        }
        ArchBishopSkills.EpiclesisOnOut(map, bl); // skill.cpp:7634-7638
        ThirdJobHooks2.OnOut(map, bl); // Neutral Barrier / Stealth Field (skill.cpp:7740-7746)
        ProfessorSkills.OnOut(map, bl); // PF_FOGWALL (skill.cpp:7775-7788)
        NinjaGunHooks.OnOut(map, bl); // SC_SUITON (skill.cpp:7728)
        GuildActiveSkills.OnOut(map, bl); // guild auras (skill.cpp:7790-7795)
        // skill_unit_onleft (skill.cpp:7689-7694): a player off every Quagmire cell loses it; monsters keep it
        if (bl is Player && bl.Sc.Has(Sc.Quagmire)
            && !Groups(map).Any(g => g.SkillId == SkillIds.WZ_QUAGMIRE && g.Units.Any(u => u.Alive && u.Covers(bl.X, bl.Y))))
            StatusChange.End(map, bl, Sc.Quagmire);
    }

    /// <summary>battle_status_block_damage: Safety Wall blocks melee, Pneuma ranged weapon hits. True = blocked.</summary>
    // Ported from rathena src/map/battle.cpp:1440-1490 (commit 1c33058), GPL-3.0
    public static bool BlockDamage(Unit target, int flag, long damage)
    {
        var map = target.Map;
        if (map is null) return false;
        if (target.Sc.Get(Sc.SafetyWall) is { } sce && (flag & (BfShort | BfMagic)) == BfShort)
        {
            if (Group(map, sce.Val3) is { } g)
            {
                if (--g.Val2 <= 0) DelGroup(map, g);
                else if (g.Val3 - damage > 0) g.Val3 -= (int)Math.Min(damage, int.MaxValue);
                else DelGroup(map, g);
                return true;
            }
            StatusChange.End(map, target, Sc.SafetyWall);
        }
        if (target.Sc.Has(Sc.Pneuma) && (flag & (BfMagic | BfLong)) == BfLong) return true;
        return false;
    }
}
