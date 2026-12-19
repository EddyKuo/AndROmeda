// Mercenary database: db/mercenary_db.yml (Renewal) with its imports.
// Ported from rathena src/map/mercenary.cpp:499-920 MercenaryDatabase::parseBodyNode (commit 1c33058), GPL-3.0,
// with the defaults it applies to new entries.
// Skills: mercenary.cpp:899-933 (names resolved through the skill database, only ids in the mercenary range).
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>s_mercenary_db: the status block rathena copies on every status_calc_mercenary(SCO_FIRST).</summary>
public sealed class MercenaryData
{
    public int Id { get; init; }
    public string AegisName { get; set; } = "";
    public string Name { get; set; } = "";
    public int Level { get; set; } = 1;
    public int MaxHp { get; set; } = 1;
    public int MaxSp { get; set; } = 1;
    /// <summary>rhw.atk (Attack) and rhw.atk2 (Attack + Attack2).</summary>
    public int Atk { get; set; }
    public int Atk2 { get; set; }
    public int Def { get; set; }
    public int Mdef { get; set; }
    public int Str { get; set; } = 1;
    public int Agi { get; set; } = 1;
    public int Vit { get; set; } = 1;
    public int Int { get; set; } = 1;
    public int Dex { get; set; } = 1;
    public int Luk { get; set; } = 1;
    public int Range { get; set; }
    /// <summary>range2 (SkillRange) and range3 (ChaseRange).</summary>
    public int ViewRange { get; set; }
    public int ChaseRange { get; set; }
    public int Size { get; set; }
    public int Race { get; set; }
    public int Element { get; set; }
    public int ElementLevel { get; set; } = 1;
    public int Speed { get; set; } = 150;
    public int Adelay { get; set; } = 4000;
    public int Amotion { get; set; } = 2000;
    public int Dmotion { get; set; }
    /// <summary>skill: skill id -> level (MaxLevel 0 removes the skill).</summary>
    public Dictionary<int, int> Skills { get; } = new();
}

public sealed class MercenaryDb
{
    // mercenary.hpp e_MERID
    public const int Archer01 = 6017, Archer10 = 6026, Lancer01 = 6027, Lancer10 = 6036, Swordman01 = 6037, Swordman10 = 6046;

    private readonly Dictionary<int, MercenaryData> _byId = new();

    public static MercenaryDb Empty { get; } = new();

    public int Count => _byId.Count;
    public MercenaryData? Get(int id) => _byId.GetValueOrDefault(id);

    public static MercenaryDb Load(RathenaPaths paths, SkillDb? skills = null)
    {
        var db = new MercenaryDb();
        var root = paths.Root;
        var races = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "map.hpp"), "enum e_race : int8{");
        var elements = RathenaConstants.ReadEnum(Path.Combine(root, "src", "map", "map.hpp"), "enum e_element : int8{");
        foreach (var n in Bodies(paths, "db/mercenary_db.yml", "MERCENARY_DB"))
        {
            var id = Int(n, "Id");
            if (id <= 0) continue;
            if (!db._byId.TryGetValue(id, out var m))
            {
                m = new MercenaryData { Id = id, Race = (int)races.GetValueOrDefault("RC_FORMLESS", 0) };
                db._byId[id] = m;
            }
            if (Str(n, "AegisName") is { } aegis) m.AegisName = aegis;
            if (Str(n, "Name") is { } name) m.Name = name;
            if (Has(n, "Level")) m.Level = Math.Min(Int(n, "Level"), 275); // MAX_LEVEL
            if (Has(n, "Hp")) m.MaxHp = Int(n, "Hp");
            if (Has(n, "Sp")) m.MaxSp = Int(n, "Sp");
            if (Has(n, "Attack")) m.Atk = Int(n, "Attack");
            m.Atk2 = Has(n, "Attack2") ? m.Atk + Int(n, "Attack2") : m.Atk;
            if (Has(n, "Defense")) m.Def = Math.Clamp(Int(n, "Defense"), short.MinValue, short.MaxValue); // DEFTYPE_MIN/MAX (Renewal)
            if (Has(n, "MagicDefense")) m.Mdef = Math.Clamp(Int(n, "MagicDefense"), short.MinValue, short.MaxValue);
            if (Has(n, "Str")) m.Str = Int(n, "Str");
            if (Has(n, "Agi")) m.Agi = Int(n, "Agi");
            if (Has(n, "Vit")) m.Vit = Int(n, "Vit");
            if (Has(n, "Int")) m.Int = Int(n, "Int");
            if (Has(n, "Dex")) m.Dex = Int(n, "Dex");
            if (Has(n, "Luk")) m.Luk = Int(n, "Luk");
            if (Has(n, "AttackRange")) m.Range = Int(n, "AttackRange");
            if (Has(n, "SkillRange")) m.ViewRange = Int(n, "SkillRange");
            if (Has(n, "ChaseRange")) m.ChaseRange = Int(n, "ChaseRange");
            if (Str(n, "Size") is { } size) m.Size = size switch { "Small" => 0, "Medium" => 1, "Large" => 2, _ => 0 };
            if (Str(n, "Race") is { } race) m.Race = (int)races.GetValueOrDefault("RC_" + race.ToUpperInvariant(), races.GetValueOrDefault("RC_FORMLESS", 0));
            if (Str(n, "Element") is { } ele) m.Element = (int)elements.GetValueOrDefault("ELE_" + ele.ToUpperInvariant(), 0);
            if (Has(n, "ElementLevel")) m.ElementLevel = Int(n, "ElementLevel") is var lv and >= 1 and <= 4 ? lv : 1;
            if (Has(n, "WalkSpeed")) m.Speed = Math.Clamp(Int(n, "WalkSpeed"), 20, 1000); // MIN_WALK_SPEED, MAX_WALK_SPEED
            if (Has(n, "AttackDelay")) m.Adelay = Math.Clamp(Int(n, "AttackDelay"), 100, 8000); // MAX_ASPD_NOPC, MIN_ASPD
            if (Has(n, "AttackMotion")) m.Amotion = Math.Clamp(Int(n, "AttackMotion"), 1, 8000);
            if (Has(n, "DamageMotion")) m.Dmotion = Int(n, "DamageMotion");
            if (skills is not null && n.Children.TryGetValue(new YamlScalarNode("Skills"), out var list) && list is YamlSequenceNode seq)
            {
                foreach (var node in seq.Children)
                {
                    if (node is not YamlMappingNode sk || Str(sk, "Name") is not { } skillName) continue;
                    var skillId = skills.IdOf(skillName);
                    // SKILL_CHK_MERC: MC_SKILLBASE 8201, MAX_MERCSKILL 41 (mmo.hpp)
                    if (skillId is < Skills.MercenarySkills.SkillBase or >= Skills.MercenarySkills.SkillBase + Skills.MercenarySkills.MaxMercSkill) continue;
                    var level = Int(sk, "MaxLevel");
                    if (level == 0) m.Skills.Remove(skillId);
                    else m.Skills[skillId] = level;
                }
            }
        }
        return db;
    }
}
