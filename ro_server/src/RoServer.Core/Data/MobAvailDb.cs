// db/import/mob_avail.yml (ro_server/data/import/db/mob_avail.yml): a monster shown as another sprite, a job sprite with
// hair, clothes and equipment, or a pet with its equipment. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/mob.cpp MobAvailDatabase::getDefaultLocation / parseBodyNode 5881-6204 (loaded after mob_db and pet_db,
//     mob_load 7214); src/map/npc.hpp npcdb_checkid 1595 and enum e_job_types (the NPC sprite constants,
//     export_constant_npc drops "JT_", script_constants.hpp:7486); src/map/pc.hpp pcdb_checkid 1219-1235 (here: a job
//     of job_db, as Units/ScriptUnits.Player.cs and the Game API check it); src/map/battle.hpp:154-159 (the hair and
//     cloth ranges are battle config values).
// Differences: a sprite name is looked up as a JOB_* constant, an NPC sprite constant (with or without "JT_"), then a
// monster AegisName (rathena: script_get_constant, then mobdb_search_aegisname); NEW_CARTS is on for PACKETVER 20260219,
// so OPTION_CART* are skipped with the warning. Warnings go to the optional log.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Data;

public static class MobAvailDb
{
    private const int SexFemale = 0, SexMale = 1; // mmo.hpp e_sex

    /// <summary>Reads mob_avail.yml into the MobData views (MobData.View, MobData.Option). Entries read: the count.</summary>
    public static int Load(RathenaPaths paths, MobDb mobs, ItemDb items, PetDb pets, JobDb jobs, BattleConfig bc, Action<string>? log = null)
    {
        var file = paths.Resolve("db/import/mob_avail.yml");
        if (!File.Exists(file)) return 0;
        var jobConsts = RathenaConstants.Jobs(paths);
        var npcConsts = NpcSprites(paths);
        var options = RathenaConstants.ReadEnum(Path.Combine(paths.Root, "src", "map", "status.hpp"), "enum e_option : uint32 {");
        var count = 0;
        foreach (var node in Bodies(paths, "db/import/mob_avail.yml", "MOB_AVAIL_DB"))
            if (ParseBodyNode(node, mobs, items, pets, jobs, bc, jobConsts, npcConsts, options, log)) count++;
        return count;
    }

    /// <summary>npc.hpp enum e_job_types: the NPC sprite constants (script names drop the "JT_" prefix).</summary>
    internal static Dictionary<string, long> NpcSprites(RathenaPaths paths)
    {
        var npc = RathenaConstants.ReadEnum(Path.Combine(paths.Root, "src", "map", "npc.hpp"), "enum e_job_types");
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, id) in npc)
            if (NpcDbCheckId(id, npc))
            {
                result[name] = id;
                if (name.StartsWith("JT_", StringComparison.OrdinalIgnoreCase)) result[name[3..]] = id;
            }
        return result;
    }

    /// <summary>npcdb_checkid (npc.hpp:1595).</summary>
    private static bool NpcDbCheckId(long id, Dictionary<string, long> e) =>
        (id > e["NPC_RANGE1_START"] && id < e["NPC_RANGE1_END"]) || id == e["JT_HIDDEN_WARP_NPC"]
        || (id > e["NPC_RANGE2_START"] && id < e["NPC_RANGE2_END"]) || id == e["JT_INVISIBLE"]
        || (id > e["NPC_RANGE3_START"] && id < e["NPC_RANGE3_END"]);

    // Ported from rathena src/map/mob.cpp:5890-6204 (commit 1c33058), GPL-3.0
    private static bool ParseBodyNode(YamlMappingNode node, MobDb mobs, ItemDb items, PetDb pets, JobDb jobs, BattleConfig bc,
        Dictionary<string, int> jobConsts, Dictionary<string, long> npcConsts, Dictionary<string, long> options, Action<string>? log)
    {
        if (Str(node, "Mob") is not { } mobName) return false;
        if (mobs.Get(mobName) is not { } mob)
        {
            log?.Invoke($"mob_avail: Unknown mob {mobName}.");
            return false;
        }
        if (Str(node, "Sprite") is not { } sprite)
        {
            log?.Invoke("mob_avail: Sprite is missing.");
            return false;
        }
        long constant;
        var isConstant = true;
        if (jobConsts.TryGetValue(sprite, out var j)) constant = j;
        else if (npcConsts.TryGetValue(sprite, out var n)) constant = n;
        else
        {
            isConstant = false;
            constant = 0;
        }
        if (isConstant)
        {
            if (!npcConsts.ContainsValue(constant) && jobs.Get((int)constant) is null)
            {
                log?.Invoke($"mob_avail: Unknown sprite constant {sprite}.");
                return false;
            }
        }
        else
        {
            if (mobs.Get(sprite) is not { } spriteMob)
            {
                log?.Invoke($"mob_avail: Unknown mob sprite constant {sprite}.");
                return false;
            }
            constant = spriteMob.Id;
        }
        // rathena writes into mob->vd as it goes: a later error leaves the earlier fields set
        var vd = mob.View;
        vd.Look[MobView.LookBase] = (int)constant;
        vd.Look[MobView.LookBody2] = (int)constant;
        var pc = jobs.Get(vd.Look[MobView.LookBase]) is not null; // pcdb_checkid
        vd.PcSprite = pc;

        bool OnlyJob(string key)
        {
            if (pc) return true;
            log?.Invoke($"mob_avail: {key} is only applicable to Job sprites.");
            return false;
        }

        if (Str(node, "Sex") is { } sex)
        {
            if (!OnlyJob("Sex")) return false;
            int? s = sex.ToUpperInvariant() switch { "FEMALE" => SexFemale, "MALE" => SexMale, _ => null };
            if (s is null)
            {
                log?.Invoke($"mob_avail: Unknown sex constant SEX_{sex}."); // SEX_BOTH / SEX_SERVER are out of range too
                return false;
            }
            vd.Sex = s.Value;
        }
        if (Has(node, "HairStyle"))
        {
            if (!OnlyJob("HairStyle")) return false;
            vd.Look[MobView.LookHair] = InRange(node, "HairStyle", bc.Get("min_hair_style", 0), bc.Get("max_hair_style", 23), log);
        }
        if (Has(node, "HairColor"))
        {
            if (!OnlyJob("HairColor")) return false;
            vd.Look[MobView.LookHairColor] = InRange(node, "HairColor", bc.Get("min_hair_color", 0), bc.Get("max_hair_color", 9), log);
        }
        if (Has(node, "ClothColor"))
        {
            if (!OnlyJob("ClothColor")) return false;
            vd.Look[MobView.LookClothesColor] = InRange(node, "ClothColor", bc.Get("min_cloth_color", 0), bc.Get("max_cloth_color", 4), log);
        }
        // Weapon and Shield keep the item id; the headgears and the robe keep the item's View (item->look)
        foreach (var (key, look, useId) in new[]
                 {
                     ("Weapon", MobView.LookWeapon, true), ("Shield", MobView.LookShield, true), ("HeadTop", MobView.LookHeadTop, false),
                     ("HeadMid", MobView.LookHeadMid, false), ("HeadLow", MobView.LookHeadBottom, false), ("Robe", MobView.LookRobe, false),
                 })
        {
            if (Str(node, key) is not { } name) continue;
            if (!OnlyJob(key)) return false;
            if (items.Get(name) is not { } item)
            {
                log?.Invoke($"mob_avail: {key} {name} is not a valid item.");
                return false;
            }
            vd.Look[look] = useId ? item.Id : item.View;
        }
        if (Str(node, "PetEquip") is { } equipment)
        {
            if (pets.Get(mob.Id) is null)
            {
                log?.Invoke("mob_avail: PetEquip is only applicable to defined pets.");
                return false;
            }
            if (items.Get(equipment) is not { } item)
            {
                log?.Invoke($"mob_avail: PetEquip {equipment} is not a valid item.");
                return false;
            }
            vd.Look[MobView.LookHeadBottom] = item.Id;
        }
        if (Map(node, "Options") is { } optionNode)
        {
            foreach (var (k, v) in optionNode.Children)
            {
                var option = ((YamlScalarNode)k).Value ?? "";
                if (!options.TryGetValue("OPTION_" + option, out var bit))
                {
                    log?.Invoke($"mob_avail: Unknown option constant {option}, skipping.");
                    continue;
                }
                var text = ((YamlScalarNode)v).Value;
                if (text is not ("true" or "false"))
                    continue; // asBool failed
                if ((bit & OptionCart) != 0)
                {
                    log?.Invoke("mob_avail: OPTION_CART was replace by SC_PUSH_CART, skipping."); // NEW_CARTS
                    continue;
                }
                if (text == "true") mob.Option |= (int)bit;
                else mob.Option &= ~(int)bit;
            }
            mob.Option &= ~(OptionHide | OptionCloak | OptionInvisible | OptionChasewalk); // Remove hiding types
        }
        return true;
    }

    /// <summary>A hair or cloth value: out of the battle config range it becomes the minimum, with a warning.</summary>
    private static int InRange(YamlMappingNode node, string key, int min, int max, Action<string>? log)
    {
        var v = Int(node, key);
        if (v < min || v > max)
        {
            log?.Invoke($"mob_avail: {key} {v} is out of range {min}~{max}. Setting to the minimum.");
            v = min;
        }
        return v;
    }
}
