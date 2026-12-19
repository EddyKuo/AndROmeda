// Skill units as attack targets (rathena's BL_SKILL blocks). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/battle.cpp battle_check_target 7940-7988 (the BL_SKILL target case: traps only for skill 0 or INF2_TARGETTRAP,
//     Ice Wall for anything offensive, the PvP-only and Claymore exceptions) and 8125-8131 (BCT_ALL hits BL_SKILL),
//     battle_getcurrentskill 59-72 (ud->skill_id of the attacker);
//   src/map/status.cpp status_damage 1522-1526 (BL_SKILL: skill_unit_ondamaged when src->type & can_damage_skill),
//     dummy_status 1258-1277 (the status a skill unit fights with: every stat 1, hit 1, no def, neutral 1, small);
//   src/map/skills/skill_impl.cpp SkillImplRecursiveDamageSplash::getSplashTarget 131-133 (BL_CHAR|BL_SKILL);
//   src/map/skill.cpp skill_castend_id 4708-4722 (Napalm Beat, Fire Ball, Blitz Beat, Grimtooth, Combo Finish
//     can damage traps but not target them).
// Skill units are not in MapInstance.Units: every SkillUnitCell gets a SkillUnitBl when it is placed, kept in the map's
// non-monster blocks while the cell is alive (SkillUnits.AddBlock), so unit_attack, skill targeting and the BL_SKILL
// area searches (in block order) reach Ice Wall and traps. Statuses never start on it
// (status_get_sc is null for BL_SKILL) and it is not pushed back (the Blast Mine push of battle.cpp:7406-7411 and
// skill.cpp:2669-2680 is not ported).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

/// <summary>A skill unit cell seen as a block (TBL_SKILL): what normal attacks and splash searches hit.</summary>
public sealed class SkillUnitBl : Unit
{
    internal SkillUnitBl(SkillUnitCell cell) { Cell = cell; Id = cell.Id; }
    /// <summary>The cell this block stands for; a moved cell (SkillUnits.MovedCell) takes the block over.</summary>
    public SkillUnitCell Cell { get; internal set; }
    public SkillUnitGroup? Group { get; internal set; }
    public override string DisplayName => "";
    public override IPacket AppearPacket(long now, bool spawned) => new ZcSkillEntry
    {
        EntryLength = ZcSkillEntry.PacketLength, Aid = (uint)Cell.Id, CreatorAid = (uint)(Group?.SrcId ?? 0), X = (short)Cell.X,
        Y = (short)Cell.Y, Job = Group is null ? 0 : SkillUnits.ShownUnitId(Map, Group, Cell), RadiusRange = (sbyte)Cell.Range, IsVisible = 1, Level = (byte)(Group?.SkillLv ?? 0),
    };
}

public static class SkillUnitBlocks
{
    /// <summary>The block of a live unit cell, refreshed (position, alive) from the cell.</summary>
    public static SkillUnitBl? Of(MapInstance map, SkillUnitCell cell)
    {
        if (SkillUnits.Groups(map).FirstOrDefault(g => g.Units.Contains(cell)) is not { } g) return null;
        var bl = cell.Block ??= new SkillUnitBl(cell);
        bl.Group = g;
        bl.Map = map;
        bl.X = cell.X;
        bl.Y = cell.Y;
        bl.IsDead = !cell.Alive;
        return bl;
    }

    /// <summary>map_id2bl for a skill unit id.</summary>
    public static SkillUnitBl? Find(MapInstance map, int id) => SkillUnits.FindCell(map, id) is { } c ? Of(map, c) : null;

    /// <summary>map_id2bl over units and skill units: the targets unit_attack and skill targeting accept.</summary>
    public static Unit? FindTarget(MapInstance map, int id) => map.Find(id) ?? Find(map, id);

    /// <summary>battle_check_target(src, su, flag) for a skill unit target: the BL_SKILL case, then BCT_ENEMY / BCT_ALL.</summary>
    // Ported from rathena src/map/battle.cpp:7940-7988, 8125-8131 (commit 1c33058), GPL-3.0
    public static bool CheckTarget(Unit src, SkillUnitBl su, int flag, int? currentSkill = null)
    {
        var map = su.Map;
        if (map?.Data is null || su.Group is not { } g || !su.Cell.Alive) return false;
        var skillId = currentSkill ?? (src is SkillUnitBl ? 0 : src.Cast.SkillId); // battle_getcurrentskill
        var data = map.Data;
        var gs = data.Skills.Get(g.SkillId);
        var s = skillId != 0 ? data.Skills.Get(skillId) : null;
        var targetTrap = s?.Inf2.Contains("TargetTrap") == true;
        var vs = map.World is { } w && (w.MapFlags.On(map.Name, MapFlags.Pvp) || w.MapFlags.On(map.Name, MapFlags.Gvg));
        if (gs?.Inf2.Contains("IsTrap") == true && g.UnitId != SkillUnits.UntUsedTraps)
        {
            if (skillId != 0 && g.SkillId is not (MinstrelSkills.NPC_REVERBERATION or ThirdJobGapSkills.WM_POEMOFNETHERWORLD)) // battle.cpp:7947
            {
                if (!targetTrap) return false;
                if (PvpOnly(skillId) && !vs) return false;
            }
        }
        else if (g.SkillId == SkillIds.WZ_ICEWALL || (g.SkillId == GeneticSkills.GN_WALLOFTHORN && skillId != GeneticSkills.GN_CARTCANNON))
        {
            if (PvpOnly(skillId) && !vs) return false;
            else if (skillId == SkillIds.HT_CLAYMORETRAP) return false;
            else if (!PvpOnly(skillId) && (flag & SkillFlag.BctAll) == SkillFlag.BctAll && !targetTrap) return false;
        }
        else return false;
        // state |= BCT_ENEMY with strip_enemy 0: every flag that asks for enemies (or all) matches
        var bct = flag & SkillFlag.BctAll;
        return bct == SkillFlag.BctAll || (bct & SkillFlag.BctEnemy) != 0;
    }

    // RK_DRAGONBREATH(_WATER), NC_SELFDESTRUCTION, NC_AXETORNADO, SR_SKYNETBLOW: only on PvP / GvG maps
    private static bool PvpOnly(int skillId) => skillId is 2008 or 5004 or 2267 or 2280 or 2327;

    /// <summary>skill_castend_id 4708-4722: these skills hit traps by splash, but cannot be aimed at one.</summary>
    public static bool CannotAimAtTrap(MapInstance map, int skillId, Unit target) =>
        skillId is SkillIds.MG_NAPALMBEAT or SkillIds.MG_FIREBALL or SkillIds.HT_BLITZBEAT or SkillIds.AS_GRIMTOOTH or SkillIds.MO_COMBOFINISH
            or 2258 /* NC_VULCANARM */ or 2330 /* SR_TIGERCANNON */
        && target is SkillUnitBl su && (su.Group is null || map.Data!.Skills.Get(su.Group.SkillId)?.Inf2.Contains("IsTrap") == true);

    /// <summary>map_foreachinallarea with BL_SKILL alone: the live unit cells inside the box, in block order.</summary>
    public static List<SkillUnitBl> InArea(MapInstance map, int x0, int y0, int x1, int y1)
    {
        var list = new List<SkillUnitBl>();
        if (x0 > x1 || y0 > y1) return list;
        foreach (var u in map.ForArea(x0, y0, x1, y1, others: false, mobs: false, skills: true))
            if (u is SkillUnitBl { Cell.Alive: true } su && Of(map, su.Cell) is { } bl) list.Add(bl);
        return list;
    }

    /// <summary>status_damage on a BL_SKILL: skill_unit_ondamaged if the attacker's type is in can_damage_skill.</summary>
    // Ported from rathena src/map/status.cpp:1522-1526 (commit 1c33058), GPL-3.0
    public static int Damage(MapInstance map, Unit? src, SkillUnitBl su, long damage) =>
        (int)Math.Clamp(SkillUnits.OnDamaged(map, src, su.Cell, damage), int.MinValue, int.MaxValue);

    /// <summary>dummy_status (status.cpp:1258-1277): what a skill unit fights with.</summary>
    public static StatusData DummyStatus() => new()
    {
        Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1, Hit = 1, MaxHp = 1, MaxSp = 1, Speed = 2000, Adelay = 4000,
        Amotion = 2000, Dmotion = 2000, EleLv = 1, Size = 0, Race = 0, DefEle = 0,
    };

    public static BattleUnit Side(SkillUnitBl su) => new(su, BlType.Skill, DummyStatus(), 1, 0, 0, 1, 0);
}
