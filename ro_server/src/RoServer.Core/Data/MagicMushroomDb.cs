// db/magicmushroom_db.yml (with its import file): the skills SC_MAGICMUSHROOM makes its target cast.
// Ported from rathena src/map/skill.cpp MagicMushroomDatabase::parseBodyNode (15882-15912) and skill.hpp
// s_skill_magicmushroom_db (commit 1c33058), GPL-3.0.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

public sealed class MagicMushroomDb
{
    private readonly List<int> _skills = [];

    public static MagicMushroomDb Empty { get; } = new();

    public int Count => _skills.Count;

    /// <summary>The skill ids in file order (magic_mushroom_db.begin() + n).</summary>
    public IReadOnlyList<int> Skills => _skills;

    public static MagicMushroomDb Load(RathenaPaths paths, SkillDb skills, Action<string>? warn = null)
    {
        var db = new MagicMushroomDb();
        foreach (var n in Bodies(paths, "db/magicmushroom_db.yml", "MAGIC_MUSHROOM_DB"))
            db.Parse(n, skills, warn);
        return db;
    }

    private void Parse(YamlMappingNode node, SkillDb skills, Action<string>? warn)
    {
        if (Str(node, "Skill") is not { } name) return;
        var id = skills.IdOf(name);
        if (id == 0)
        {
            warn?.Invoke($"magicmushroom_db: Invalid Magic Mushroom skill name \"{name}\", skipping.");
            return;
        }
        if (skills.Get(id) is not { Inf: not 0 })
        {
            warn?.Invoke($"magicmushroom_db: Passive skill {name} cannot be casted by Magic Mushroom.");
            return;
        }
        if (!_skills.Contains(id)) _skills.Add(id);
    }
}
