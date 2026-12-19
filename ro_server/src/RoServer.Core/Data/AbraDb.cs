// db/abra_db.yml (with its import file): the skills Hocus-Pocus (SA_ABRACADABRA) can cast and their chance per level.
// Ported from rathena src/map/skill.cpp AbraDatabase::parseBodyNode (16050-16115) and skill.hpp s_skill_abra_db
// (commit 1c33058), GPL-3.0.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

public sealed class AbraDb
{
    public sealed class Spell
    {
        public int SkillId { get; init; }
        /// <summary>per[lv - 1]: the chance at each level, 1 = 0.01%.</summary>
        public int[] Per { get; } = new int[SkillData.MaxSkillLevel];
    }

    private readonly Dictionary<int, Spell> _spells = new();
    private readonly List<int> _order = [];

    public static AbraDb Empty { get; } = new();

    public int Count => _order.Count;

    public Spell? Get(int skillId) => _spells.GetValueOrDefault(skillId);

    /// <summary>abra_db.random(): one entry, every entry equally likely.</summary>
    public Spell Random(IRandom rnd) => _spells[_order[rnd.Next(_order.Count)]];

    public static AbraDb Load(RathenaPaths paths, SkillDb skills, Action<string>? warn = null)
    {
        var db = new AbraDb();
        foreach (var n in Bodies(paths, "db/abra_db.yml", "ABRA_DB"))
            db.Parse(n, skills, warn);
        return db;
    }

    private void Parse(YamlMappingNode node, SkillDb skills, Action<string>? warn)
    {
        if (Str(node, "Skill") is not { } name) return;
        var id = skills.IdOf(name);
        if (id == 0)
        {
            warn?.Invoke($"abra_db: Invalid skill name \"{name}\", skipping.");
            return;
        }
        var exists = _spells.TryGetValue(id, out var abra);
        if (!exists) abra = new Spell { SkillId = id };
        if (Has(node, "Probability"))
        {
            var prob = node.Children[new YamlScalarNode("Probability")];
            if (prob is YamlScalarNode scalar)
                Array.Fill(abra!.Per, Math.Clamp(int.Parse(scalar.Value!, System.Globalization.CultureInfo.InvariantCulture), 0, 10000));
            else if (prob is YamlSequenceNode seq)
            {
                Array.Fill(abra!.Per, 0);
                foreach (var it in seq.Children.OfType<YamlMappingNode>())
                {
                    var lv = Int(it, "Level");
                    if (lv < 1 || lv > SkillData.MaxSkillLevel)
                    {
                        warn?.Invoke($"abra_db: Probability Level exceeds the maximum skill level of {SkillData.MaxSkillLevel}, skipping.");
                        continue;
                    }
                    abra.Per[lv - 1] = Math.Clamp(Int(it, "Probability"), 0, 10000);
                }
            }
        }
        else if (!exists) Array.Fill(abra!.Per, 500);
        if (!exists)
        {
            _spells[id] = abra!;
            _order.Add(id);
        }
    }
}
