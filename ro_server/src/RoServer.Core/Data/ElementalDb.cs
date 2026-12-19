// Elemental spirit database: db/elemental_db.yml (imports db/re/elemental_db.yml under Renewal).
// Ported from rathena src/map/elemental.cpp:673-1150 ElementalDatabase::parseBodyNode and elemental.hpp:13-75
// (EL_MODE_*, e_elemental_skillmode, elemental ids) (commit 1c33058), GPL-3.0, with the defaults it gives new entries.
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_elemental_db: the status block status_calc_elemental_ copies on SCO_FIRST, and the skill of each mode.</summary>
public sealed class ElementalData
{
    public int Id { get; init; }
    public string AegisName { get; set; } = "";
    public string Name { get; set; } = "";
    public int Level { get; set; } = 1;
    public int MaxHp { get; set; }
    public int MaxSp { get; set; } = 1;
    public int Atk { get; set; } = 1;
    public int Atk2 { get; set; }
    public int Matk { get; set; }
    public int Def { get; set; }
    public int Mdef { get; set; }
    public int Str { get; set; }
    public int Agi { get; set; }
    public int Vit { get; set; }
    public int Int { get; set; }
    public int Dex { get; set; }
    public int Luk { get; set; }
    public int Range { get; set; }
    /// <summary>range2 (SkillRange, default 5) and range3 (ChaseRange, default 12).</summary>
    public int ViewRange { get; set; } = 5;
    public int ChaseRange { get; set; } = 12;
    public int Size { get; set; }
    public int Race { get; set; }
    public int Element { get; set; }
    public int ElementLevel { get; set; } = 1;
    public int Speed { get; set; } = 200;
    public int Adelay { get; set; } = 504;
    public int Amotion { get; set; } = 1020;
    public int Dmotion { get; set; } = 360;
    public int DamageTaken { get; set; } = 100;
    /// <summary>skill[mode]: EL_SKILLMODE_PASSIVE 1, ASSIST 2, AGGRESSIVE 4 -> (skill id, level).</summary>
    public Dictionary<int, (int Id, int Lv)> Skills { get; } = new();
}

public sealed class ElementalDb
{
    // elemental.hpp elemental_elementalid
    public const int AgniS = 2114, AgniM = 2115, AgniL = 2116, AquaS = 2117, AquaM = 2118, AquaL = 2119,
        VentusS = 2120, VentusM = 2121, VentusL = 2122, TeraS = 2123, TeraM = 2124, TeraL = 2125,
        Diluvio = 20816, Ardor = 20817, Procella = 20818, Terremotus = 20819, Serpens = 20820;
    // e_elemental_skillmode
    public const int SkillModePassive = 0x1, SkillModeAssist = 0x2, SkillModeAggressive = 0x4;

    private readonly Dictionary<int, ElementalData> _byId = new();

    public static ElementalDb Empty { get; } = new();

    public int Count => _byId.Count;
    public ElementalData? Get(int id) => _byId.GetValueOrDefault(id);
    /// <summary>For tests: add or replace an entry.</summary>
    public void Add(ElementalData e) => _byId[e.Id] = e;

    public static ElementalDb Load(RathenaPaths paths, SkillDb skills)
    {
        var db = new ElementalDb();
        var root = paths.Root;
        var races = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "map.hpp"), "enum e_race : int8{");
        var elements = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "map.hpp"), "enum e_element : int8{");
        foreach (var n in Bodies(paths, "db/elemental_db.yml", "ELEMENTAL_DB"))
        {
            var id = Int(n, "Id");
            if (!(id is >= AgniS and <= TeraL || id is >= Diluvio and <= Serpens)) continue;
            if (!db._byId.TryGetValue(id, out var e))
            {
                e = new ElementalData { Id = id, Race = (int)races.GetValueOrDefault("RC_FORMLESS", 0) };
                db._byId[id] = e;
            }
            if (Str(n, "AegisName") is { } aegis) e.AegisName = aegis;
            if (Str(n, "Name") is { } name) e.Name = name;
            if (Has(n, "Level")) e.Level = Math.Min(Int(n, "Level"), 275);
            if (Has(n, "Hp")) e.MaxHp = Int(n, "Hp");
            if (Has(n, "Sp")) e.MaxSp = Int(n, "Sp");
            if (Has(n, "Attack")) e.Atk = Int(n, "Attack");
            if (Has(n, "Attack2")) e.Matk = e.Atk2 = Int(n, "Attack2"); // RENEWAL: rhw.matk = atk2 = Attack2
            if (Has(n, "Defense")) e.Def = Math.Clamp(Int(n, "Defense"), short.MinValue, short.MaxValue);
            if (Has(n, "MagicDefense")) e.Mdef = Math.Clamp(Int(n, "MagicDefense"), short.MinValue, short.MaxValue);
            if (Has(n, "Str")) e.Str = Int(n, "Str");
            if (Has(n, "Agi")) e.Agi = Int(n, "Agi");
            if (Has(n, "Vit")) e.Vit = Int(n, "Vit");
            if (Has(n, "Int")) e.Int = Int(n, "Int");
            if (Has(n, "Dex")) e.Dex = Int(n, "Dex");
            if (Has(n, "Luk")) e.Luk = Int(n, "Luk");
            if (Has(n, "AttackRange")) e.Range = Int(n, "AttackRange");
            if (Has(n, "SkillRange")) e.ViewRange = Int(n, "SkillRange");
            if (Has(n, "ChaseRange")) e.ChaseRange = Int(n, "ChaseRange");
            if (Str(n, "Size") is { } size) e.Size = size switch { "Small" => 0, "Medium" => 1, "Large" => 2, _ => 0 };
            if (Str(n, "Race") is { } race) e.Race = (int)races.GetValueOrDefault("RC_" + race.ToUpperInvariant(), races.GetValueOrDefault("RC_FORMLESS", 0));
            if (Str(n, "Element") is { } ele) e.Element = (int)elements.GetValueOrDefault("ELE_" + ele.ToUpperInvariant(), 0);
            if (Has(n, "ElementLevel")) e.ElementLevel = Int(n, "ElementLevel") is var lv and >= 1 and <= 4 ? lv : 1;
            if (Has(n, "WalkSpeed")) e.Speed = Math.Clamp(Int(n, "WalkSpeed"), 20, 1000);
            if (Has(n, "AttackDelay")) e.Adelay = Math.Clamp(Int(n, "AttackDelay"), 100, 8000);
            if (Has(n, "AttackMotion")) e.Amotion = Math.Clamp(Int(n, "AttackMotion"), 1, 8000);
            if (Has(n, "DamageMotion")) e.Dmotion = Int(n, "DamageMotion");
            if (Has(n, "DamageTaken")) e.DamageTaken = Int(n, "DamageTaken");
            if (Map(n, "Mode") is { } modes)
                foreach (var (k, v) in modes.Children)
                {
                    var mode = k.ToString() switch { "Passive" => SkillModePassive, "Assist" => SkillModeAssist, "Aggressive" => SkillModeAggressive, _ => 0 };
                    if (mode == 0 || v is not YamlDotNet.RepresentationModel.YamlMappingNode sn || Str(sn, "Skill") is not { } skName) continue;
                    var skillId = skills.IdOf(skName);
                    if (skillId == 0) continue;
                    var had = e.Skills.TryGetValue(mode, out var old);
                    e.Skills[mode] = (skillId, Has(sn, "Level") ? Int(sn, "Level") : had ? old.Lv : 1);
                }
        }
        return db;
    }
}
