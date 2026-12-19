// battle_skill_damage: the skill_damage_db rate plus the 'skill_damage' mapflag rate for a skill hit. Ported from rathena
// src/map/battle.cpp battle_skill_damage_type 2761-2775, battle_skill_damage_skill 2783-2809, battle_skill_damage_map
// 2817-2838 and battle_skill_damage 2846-2852 (commit 1c33058), GPL-3.0. Applied in battle_calc_weapon_final_atk_modifiers
// (5264-5266, WeaponAttack), battle_calc_magic_attack (6273-6275, MagicAttack), battle_calc_misc_attack (6693-6695,
// MiscAttack) and battle_calc_return_damage (6879-6883, StatusDamage.Reflect / ItemReturn). The mapflag is parsed in
// npc_parse_mapflag (npc.cpp:5550-5592) and stored by map_setmapflag_sub (map.cpp:4962-4980) / map_skill_damage_add
// (map.cpp:4557-4568); Host/NpcSetup.cs fills MapFlags.SkillDamageAll / SkillDamageBySkill.
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Battle;

public static class SkillDamageAdjust
{
    /// <summary>The block_list type of a unit for the caster mask.</summary>
    public static BlType TypeOf(Unit u) => u switch
    {
        Player => BlType.Pc,
        Companion c => c.BlType,
        Pet => BlType.Pet,
        Mob => BlType.Mob,
        _ => BlType.Npc,
    };

    /// <summary>battle_skill_damage_type.</summary>
    public static SkillDamageTarget TargetType(Unit bl) => bl switch
    {
        Player => SkillDamageTarget.Pc,
        Mob { Data.Class: MobClass.Boss } => SkillDamageTarget.Boss,
        Mob => SkillDamageTarget.Mob,
        _ => SkillDamageTarget.Other,
    };

    /// <summary>battle_skill_damage: total rate in percent (0 = no change) for skillId from src against target.</summary>
    public static int Rate(Unit? src, Unit? target, int skillId, GameData? data)
    {
        if (src is null || target is null || skillId == 0 || data is null) return 0;
        skillId = Skills.SkillDummy.ToSkillId(data.Skills, skillId);
        if (src.Map is not { World: { } w } map) return 0;
        return SkillRate(w, map.Name, src, target, skillId, data) + MapRate(w.MapFlags, map.Name, src, target, skillId);
    }

    /// <summary>battle_skill_damage_skill: the skill_damage_db row when the caster type and the map type match.</summary>
    private static int SkillRate(GameWorld w, string mapName, Unit src, Unit target, int skillId, GameData data)
    {
        if (data.SkillDamage.Get(skillId) is not { } dmg || dmg.Map == 0) return 0;
        if ((dmg.Caster & (int)TypeOf(src)) == 0) return 0;
        var f = w.MapFlags;
        var pvp = f.On(mapName, MapFlags.Pvp);
        var gvg = WoeBattle.FlagGvg2(w, mapName);
        var bg = f.On(mapName, MapFlags.Battleground);
        var mfDamage = f.On(mapName, MapFlags.SkillDamage);
        var restricted = f.Get(mapName, MapFlags.Restricted);
        var zone = restricted > 0 && restricted < 27 ? (1 << (restricted + 1)) << 3 : 0; // mapdata->zone (map.cpp:4884-4890)
        if (((dmg.Map & 1) != 0 && !pvp && !gvg && !bg && !mfDamage && restricted == 0)
            || ((dmg.Map & 2) != 0 && pvp)
            || ((dmg.Map & 4) != 0 && gvg)
            || ((dmg.Map & 8) != 0 && bg)
            || ((dmg.Map & 16) != 0 && mfDamage)
            || ((dmg.Map & zone) != 0 && restricted != 0))
            return dmg.RateFor(TargetType(target));
        return 0;
    }

    /// <summary>battle_skill_damage_map: the mapflag's "all" rate plus the rate for this skill.</summary>
    private static int MapRate(MapFlags f, string mapName, Unit src, Unit target, int skillId)
    {
        if (!f.On(mapName, MapFlags.SkillDamage)) return 0;
        var key = GameWorld.MapName(mapName).ToLowerInvariant();
        var srcType = (int)TypeOf(src);
        var t = TargetType(target);
        var rate = 0;
        if (f.SkillDamageAll.TryGetValue(key, out var all) && (all.Caster & srcType) != 0) rate = all.RateFor(t);
        if (f.SkillDamageBySkill.TryGetValue((key, skillId), out var one) && (one.Caster & srcType) != 0) rate += one.RateFor(t);
        return rate;
    }

    /// <summary>
    /// npc_parse_mapflag MF_SKILL_DAMAGE: "&lt;skill name|all&gt;,&lt;caster&gt;,&lt;rate pc&gt;{,&lt;mob&gt;{,&lt;boss&gt;{,&lt;other&gt;}}}".
    /// Returns an error message or null. state false clears the map's entries (map_setmapflag_sub, map.cpp:4963-4965).
    /// </summary>
    public static string? ParseMapflag(MapFlags f, SkillDb skills, string map, string w4, bool state)
    {
        var key = GameWorld.MapName(map).ToLowerInvariant();
        if (!state)
        {
            f.SkillDamageAll.TryRemove(key, out _);
            foreach (var k in f.SkillDamageBySkill.Keys.Where(k => k.Map == key).ToList()) f.SkillDamageBySkill.TryRemove(k, out _);
            return null;
        }
        var parts = w4.Split(',');
        if (parts.Length < 3 || !int.TryParse(parts[2].Trim(), out _)) return null; // sscanf(...) >= 3 failed: nothing happens
        var casterText = parts[1].Trim();
        int caster;
        if (casterText.Length > 0 && char.IsAsciiDigit(casterText[0])) caster = int.TryParse(casterText, out var cv) ? cv : 0;
        else if (SkillDamageDb.CasterConstant(casterText) is { } k) caster = k;
        else return $"npc_parse_mapflag: Unknown constant '{casterText}'. Skipping";
        caster = (ushort)caster;
        if (caster == 0) caster = 0xFFF; // BL_ALL
        var rate = new int[SkillDamageEntry.Types];
        for (var i = 0; i < SkillDamageEntry.Types && i + 2 < parts.Length; i++)
            rate[i] = Math.Clamp(int.TryParse(parts[i + 2].Trim(), out var r) ? r : 0, -100, 100000);
        var entry = new SkillDamageEntry(0, caster, rate);
        var name = parts[0].Trim();
        if (name == "all")
        {
            // map.cpp:4968-4976: the casters accumulate, the rates are replaced
            f.SkillDamageAll.AddOrUpdate(key, entry, (_, old) => entry with { Caster = old.Caster | caster });
            return null;
        }
        var id = skills.IdOf(name);
        if (id <= 0) return $"npc_parse_mapflag: Invalid skill name '{name}' for Skill Damage mapflag. Skipping";
        // map_skill_damage_add: an existing entry keeps its casters
        f.SkillDamageBySkill.AddOrUpdate((key, id), entry, (_, old) => entry with { Caster = old.Caster | caster });
        return null;
    }
}
