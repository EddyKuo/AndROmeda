// db/re/spellbook_db.yml (with its import file): the skills a Warlock can seal into a spell book with Reading Spellbook.
// Ported from rathena src/map/skill.cpp ReadingSpellbookDatabase::parseBodyNode / findBook (15806-15873) and
// skill.hpp s_skill_spellbook_db (2826-2829) (commit 1c33058), GPL-3.0.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

public sealed class SpellbookDb
{
    public sealed class Spell
    {
        public int SkillId { get; init; }
        /// <summary>The book item (Book, an AegisName in the item db).</summary>
        public int BookId { get; set; }
        /// <summary>PreservePoints: the SC_FREEZE_SP points the spell takes.</summary>
        public int Points { get; set; }
    }

    private readonly Dictionary<int, Spell> _spells = new();

    public static SpellbookDb Empty { get; } = new();

    public int Count => _spells.Count;

    public Spell? Get(int skillId) => _spells.GetValueOrDefault(skillId);

    /// <summary>findBook: the spell sealed in this book, or null.</summary>
    public Spell? FindBook(ItemDb items, int nameid)
    {
        if (items.Get(nameid) is null || _spells.Count == 0) return null;
        foreach (var s in _spells.Values)
            if (s.BookId == nameid) return s;
        return null;
    }

    public static SpellbookDb Load(RathenaPaths paths, SkillDb skills, ItemDb items, Action<string>? warn = null)
    {
        var db = new SpellbookDb();
        foreach (var n in Bodies(paths, "db/spellbook_db.yml", "READING_SPELLBOOK_DB"))
            db.Parse(n, skills, items, warn);
        return db;
    }

    private void Parse(YamlMappingNode node, SkillDb skills, ItemDb items, Action<string>? warn)
    {
        if (Str(node, "Skill") is not { } name) return;
        var id = skills.IdOf(name);
        if (id == 0)
        {
            warn?.Invoke($"spellbook_db: Invalid skill name \"{name}\", skipping.");
            return;
        }
        if (skills.Get(id) is { Inf: 0 })
        {
            warn?.Invoke($"spellbook_db: Passive skill {name} cannot be memorized in a Spell Book.");
            return;
        }
        var exists = _spells.TryGetValue(id, out var spell);
        if (!exists)
        {
            if (!Has(node, "Book") || !Has(node, "PreservePoints")) return;
            spell = new Spell { SkillId = id };
        }
        if (Str(node, "Book") is { } book)
        {
            if (items.Get(book) is not { } item)
            {
                warn?.Invoke($"spellbook_db: Book item {book} does not exist.");
                return;
            }
            spell!.BookId = item.Id;
        }
        if (Has(node, "PreservePoints")) spell!.Points = Int(node, "PreservePoints");
        if (!exists) _spells[id] = spell!;
    }
}
