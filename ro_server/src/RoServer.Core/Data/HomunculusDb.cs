// Homunculus database: db/homunculus_db.yml (Renewal) and db/exp_homun.yml with their imports.
// Ported from rathena src/map/homunculus.cpp (commit 1c33058), GPL-3.0:
//  - HomExpDatabase::parseBodyNode 55-100, get_nextexp 102-113
//  - hom_class2mapid 158-186, hom_class2type 141-152
//  - HomunculusDatabase::parseStatusNode 1478-1503, parseBodyNode 1509-1800 (defaults), homun_search 2021-2037
// The class constants (MER_LIF = 6001 ...) are read from src/map/homunculus.hpp enum e_homun_classid,
// races and elements from src/map/map.hpp, as script_get_constant would.
// Faithful to a rathena quirk: EvolutionSize writes base_size (homunculus.cpp:1652-1666), so every entry
// without EvolutionSize ends up with base_size Medium and evo_size stays 0 (Small).
// SkillTree: HomunculusDatabase::parseBodyNode 1832-1999 (commit 1c33058), GPL-3.0. Skill names resolve through the
// e_skill enum of src/map/skill.hpp (skill_name2id; the names in skill_db.yml are the enum names) and MaxLevel is capped
// to the skill_db MaxLevel when a SkillDb is given (skill_get_max). An invalid skill entry is skipped (rathena drops the
// whole homunculus entry with return 0), RequiredLevel is not capped to hom_max_level / hom_S_max_level.
// Not read: Name of the skill requirements.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_hom_stats: HP/SP and the six stats (growth values are tenths: 5..19 means 0.5..1.9).</summary>
public sealed record HomStats(int Hp = 0, int Sp = 0, int Str = 0, int Agi = 0, int Vit = 0, int Int = 0, int Dex = 0, int Luk = 0);

/// <summary>s_homun_skill_tree_entry (homunculus.hpp): need_level, intimacy (x100), evolution and the needed skills.</summary>
public sealed class HomSkillTreeEntry
{
    public int Id { get; init; }
    public int Max { get; set; }
    public int NeedLevel { get; set; }
    /// <summary>RequiredIntimacy * 100 (0..100000 like s_homunculus.intimacy).</summary>
    public int Intimacy { get; set; }
    public bool Evolution { get; set; }
    public Dictionary<int, int> Need { get; } = new();
}

public sealed class HomunculusData
{
    public int Class { get; init; }
    public string Name { get; set; } = "";
    /// <summary>evo_class; 0 when the homunculus does not evolve.</summary>
    public int EvoClass { get; set; }
    public int FoodId { get; set; }
    public int HungryDelay { get; set; } = 60000;
    public int Race { get; set; }
    public int Element { get; set; }
    public int BaseSize { get; set; }
    public int EvoSize { get; set; }
    /// <summary>baseASPD (AttackDelay).</summary>
    public int BaseAspd { get; set; } = 700;
    public HomStats Base { get; set; } = new(Hp: 1);
    public HomStats GrowthMin { get; set; } = new();
    public HomStats GrowthMax { get; set; } = new();
    public HomStats EvoMin { get; set; } = new();
    public HomStats EvoMax { get; set; } = new();
    /// <summary>skill_tree: the SkillTree entries in file order.</summary>
    public List<HomSkillTreeEntry> SkillTree { get; } = [];
}

public sealed class HomunculusDb
{
    public const int ClassBase = 6001;          // mmo.hpp HM_CLASS_BASE
    public const int MaxClass = 52;             // mmo.hpp MAX_HOMUNCULUS_CLASS
    public const int ClassMax = ClassBase + MaxClass - 1;
    // homunculus.hpp:103-105
    public const int HomEvo = 0x100, HomS = 0x200, HomReg = 0x1000;

    private readonly Dictionary<int, HomunculusData> _byClass = new();
    private readonly Dictionary<int, long> _exp = new();

    public static HomunculusDb Empty { get; } = new();

    public int Count => _byClass.Count;
    public IEnumerable<HomunculusData> All => _byClass.Values;

    /// <summary>HomExpDatabase::get_nextexp: exp to the next level, 0 past the table.</summary>
    public long NextExp(int level) => _exp.GetValueOrDefault(level);

    /// <summary>homun_search: the entry of this class, else the entry that evolves into it.</summary>
    public HomunculusData? Search(int cls)
    {
        if (_byClass.TryGetValue(cls, out var h)) return h;
        foreach (var e in _byClass.Values)
            if (e.EvoClass == cls) return e;
        return null;
    }

    /// <summary>hom_class2mapid; -1 for an unknown class.</summary>
    public static int MapId(int cls) => cls switch
    {
        6001 or 6005 => HomReg | 0x0,
        6002 or 6006 => HomReg | 0x1,
        6003 or 6007 => HomReg | 0x2,
        6004 or 6008 => HomReg | 0x3,
        6009 or 6013 => HomReg | HomEvo | 0x0,
        6010 or 6014 => HomReg | HomEvo | 0x1,
        6011 or 6015 => HomReg | HomEvo | 0x2,
        6012 or 6016 => HomReg | HomEvo | 0x3,
        6048 => HomS | 0x0,
        6049 => HomS | 0x1,
        6050 => HomS | 0x2,
        6051 => HomS | 0x3,
        6052 => HomS | 0x4,
        _ => -1,
    };

    public static HomunculusDb Load(RathenaPaths paths, ItemDb items, SkillDb? skills = null)
    {
        var db = new HomunculusDb();
        var root = paths.Root;
        var classes = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "homunculus.hpp"), "enum e_homun_classid : uint16 {");
        var races = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "map.hpp"), "enum e_race : int8{");
        var elements = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "map.hpp"), "enum e_element : int8{");
        var skillIds = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "skill.hpp"), "enum e_skill {");
        foreach (var n in Bodies(paths, "db/exp_homun.yml", "HOMUN_EXP_DB"))
        {
            var level = Int(n, "Level");
            if (level <= 0 || level >= 275 || !long.TryParse(Str(n, "Exp"), out var exp)) continue; // map.hpp MAX_LEVEL
            db._exp[level] = exp;
        }
        foreach (var n in Bodies(paths, "db/homunculus_db.yml", "HOMUNCULUS_DB"))
        {
            if (Str(n, "Class") is not { } className || !classes.TryGetValue("MER_" + className.ToUpperInvariant(), out var cls)) continue;
            var exists = db._byClass.TryGetValue((int)cls, out var h);
            if (!exists)
            {
                if (!Has(n, "Name") || !Has(n, "Status") || !Has(n, "SkillTree")) continue;
                h = new HomunculusData { Class = (int)cls };
            }
            if (Str(n, "Name") is { } name) h!.Name = name;
            if (Str(n, "EvolutionClass") is { } evo)
            {
                if (!classes.TryGetValue("MER_" + evo.ToUpperInvariant(), out var evoClass)) continue;
                h!.EvoClass = (int)evoClass;
            }
            if (Str(n, "Food") is { } food)
            {
                if (items.Get(food) is not { } item) continue;
                h!.FoodId = item.Id;
            }
            else if (!exists) h!.FoodId = items.Get("Pet_Food")?.Id ?? 537;
            if (Has(n, "HungryDelay")) h!.HungryDelay = Int(n, "HungryDelay");
            if (Str(n, "Race") is { } race) h!.Race = (int)races.GetValueOrDefault("RC_" + race.ToUpperInvariant(), 0);
            else if (!exists) h!.Race = (int)races.GetValueOrDefault("RC_DEMIHUMAN", 7);
            if (Str(n, "Element") is { } ele) h!.Element = (int)elements.GetValueOrDefault("ELE_" + ele.ToUpperInvariant(), 0);
            if (Str(n, "Size") is { } size) h!.BaseSize = SizeOf(size);
            else if (!exists) h!.BaseSize = 0;
            if (Str(n, "EvolutionSize") is { } evoSize) h!.BaseSize = SizeOf(evoSize); // sic: rathena writes base_size
            else if (!exists) h!.BaseSize = 1;
            if (Has(n, "AttackDelay")) h!.BaseAspd = Math.Min(Int(n, "AttackDelay"), 8000); // MIN_ASPD
            if (n.Children.TryGetValue(new YamlScalarNode("Status"), out var statusNode) && statusNode is YamlSequenceNode list)
                foreach (var s in list.Children.OfType<YamlMappingNode>())
                {
                    var type = Str(s, "Type");
                    if (type is not ("Hp" or "Sp" or "Str" or "Agi" or "Vit" or "Int" or "Dex" or "Luk")) continue;
                    if (Has(s, "Base")) h!.Base = With(h.Base, type, Int(s, "Base"));
                    else if (!exists) h!.Base = new HomStats(Hp: 1);
                    if (Has(s, "GrowthMinimum")) h!.GrowthMin = With(h.GrowthMin, type, Int(s, "GrowthMinimum"));
                    if (Has(s, "GrowthMaximum")) h!.GrowthMax = With(h.GrowthMax, type, Int(s, "GrowthMaximum"));
                    if (Has(s, "EvolutionMinimum")) h!.EvoMin = With(h.EvoMin, type, Int(s, "EvolutionMinimum"));
                    if (Has(s, "EvolutionMaximum")) h!.EvoMax = With(h.EvoMax, type, Int(s, "EvolutionMaximum"));
                }
            // homunculus.cpp:1764-1800: a minimum above its maximum is capped to the maximum
            h!.GrowthMin = CapMin(h.GrowthMin, h.GrowthMax);
            h.EvoMin = CapMin(h.EvoMin, h.EvoMax);
            if (n.Children.TryGetValue(new YamlScalarNode("SkillTree"), out var treeNode) && treeNode is YamlSequenceNode tree)
                ReadSkillTree(h, tree, skillIds, skills);
            db._byClass[(int)cls] = h;
        }
        return db;
    }

    // Ported from rathena src/map/homunculus.cpp:1832-1999 (commit 1c33058), GPL-3.0
    private static void ReadSkillTree(HomunculusData h, YamlSequenceNode tree, Dictionary<string, long> skillIds, SkillDb? skills)
    {
        int SkillId(string? name) => name is not null && skillIds.TryGetValue(name, out var id) && IsHomunSkill((int)id) ? (int)id : 0;
        foreach (var skill in tree.Children.OfType<YamlMappingNode>())
        {
            var id = SkillId(Str(skill, "Skill"));
            if (id == 0) continue; // invalid or out of the homunculus skill range
            if (Has(skill, "Clear"))
            {
                h.SkillTree.RemoveAll(e => e.Id == id);
                continue;
            }
            var entry = new HomSkillTreeEntry { Id = id };
            if (Has(skill, "MaxLevel"))
            {
                var level = Int(skill, "MaxLevel");
                if (skills?.Get(id) is { } sk && level > sk.MaxLevel) level = sk.MaxLevel; // capped to skill_get_max
                entry.Max = level;
            }
            if (Has(skill, "RequiredLevel")) entry.NeedLevel = Int(skill, "RequiredLevel");
            if (Has(skill, "RequiredIntimacy")) entry.Intimacy = Math.Min(Int(skill, "RequiredIntimacy"), 1000) * 100;
            if (Has(skill, "RequireEvolution"))
            {
                var evo = Bool(skill, "RequireEvolution");
                if (evo && h.EvoClass == h.Class) continue; // no evolution: unobtainable
                entry.Evolution = evo;
            }
            if (skill.Children.TryGetValue(new YamlScalarNode("Required"), out var reqNode) && reqNode is YamlSequenceNode req)
                foreach (var pre in req.Children.OfType<YamlMappingNode>())
                {
                    var preId = SkillId(Str(pre, "Skill"));
                    if (preId == 0) continue;
                    if (Has(pre, "Clear"))
                    {
                        foreach (var e in h.SkillTree) e.Need.Remove(preId);
                        continue;
                    }
                    var lv = Has(pre, "Level") ? Int(pre, "Level") : 0;
                    if (lv > 0) entry.Need.TryAdd(preId, lv); // std::unordered_map::emplace keeps the first
                }
            h.SkillTree.Add(entry);
        }
    }

    /// <summary>HM_SKILLBASE / MAX_HOMUNSKILL (mmo.hpp:185-186).</summary>
    public const int SkillBase = 8001, MaxSkill = 59;

    /// <summary>SKILL_CHK_HOMUN (skill.hpp:2919).</summary>
    public static bool IsHomunSkill(int skillId) => skillId >= SkillBase && skillId < SkillBase + MaxSkill;

    private static int SizeOf(string s) => s switch { "Small" => 0, "Medium" => 1, "Large" => 2, _ => 0 };

    private static HomStats With(HomStats s, string type, int v) => type switch
    {
        "Hp" => s with { Hp = v },
        "Sp" => s with { Sp = v },
        "Str" => s with { Str = (ushort)v },
        "Agi" => s with { Agi = (ushort)v },
        "Vit" => s with { Vit = (ushort)v },
        "Int" => s with { Int = (ushort)v },
        "Dex" => s with { Dex = (ushort)v },
        _ => s with { Luk = (ushort)v },
    };

    private static HomStats CapMin(HomStats min, HomStats max) => new(
        Math.Min(min.Hp, max.Hp), Math.Min(min.Sp, max.Sp), Math.Min(min.Str, max.Str), Math.Min(min.Agi, max.Agi),
        Math.Min(min.Vit, max.Vit), Math.Min(min.Int, max.Int), Math.Min(min.Dex, max.Dex), Math.Min(min.Luk, max.Luk));
}
