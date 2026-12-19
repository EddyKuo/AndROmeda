// db/skill_damage_db.txt (and db/import/skill_damage_db.txt): per-skill damage adjustments by caster type, map type and
// target type. Ported from rathena src/map/skill.cpp skill_parse_row_skilldamage 16175-16236 and the sv_readdb call 16274
// (commit 1c33058), GPL-3.0; struct s_skill_damage map.hpp:711-716, enum e_skill_damage_type map.hpp:702-709.
// battle_skill_damage (Battle/SkillDamageAdjust.cs) reads it.

using static RoServer.Core.Primitives.BlockType;

namespace RoServer.Core.Data;

/// <summary>e_skill_damage_type: which rate column applies to a target.</summary>
public enum SkillDamageTarget { Pc = 0, Mob = 1, Boss = 2, Other = 3 }

/// <summary>s_skill_damage: Map is the map-type bitmask (1 normal, 2 PvP, 4 GvG, 8 BG, 16 'skill_damage' mapflag, 32+ restricted zones),
/// Caster the BL_* bitmask, Rate the percentage per target type (-100 to 100000).</summary>
public sealed record SkillDamageEntry(int Map, int Caster, int[] Rate)
{
    public const int Types = 4; // SKILLDMG_MAX
    public int RateFor(SkillDamageTarget t) => Rate[(int)t];
}

public sealed class SkillDamageDb
{
    private readonly Dictionary<int, SkillDamageEntry> _rows = new();

    public static SkillDamageDb Empty { get; } = new();

    public SkillDamageEntry? Get(int skillId) => _rows.GetValueOrDefault(skillId);
    public int Count => _rows.Count;

    public static SkillDamageDb Load(RathenaPaths paths, SkillDb skills, Action<string>? log = null)
    {
        var db = new SkillDamageDb();
        foreach (var rel in new[] { "db/skill_damage_db.txt", "db/import/skill_damage_db.txt" })
        {
            var file = paths.Resolve(rel);
            if (!File.Exists(file)) continue;
            foreach (var line in File.ReadLines(file)) db.ParseRow(line, skills, log);
        }
        return db;
    }

    /// <summary>One line of the file (sv_readdb: "//" comments, ',' separated, 4 to 7 columns).</summary>
    public bool ParseRow(string raw, SkillDb skills, Action<string>? log = null)
    {
        var line = raw;
        var c = line.IndexOf("//", StringComparison.Ordinal);
        if (c >= 0) line = line[..c];
        if (string.IsNullOrWhiteSpace(line)) return false;
        var split = line.Split(',');
        if (split.Length < 4) { log?.Invoke($"sv_readdb: Insufficient columns in line ({split.Length} of 4), skipping."); return false; }

        var s0 = split[0].Trim();
        int id;
        if (s0.Length > 0 && char.IsAsciiDigit(s0[0]))
        {
            if (!int.TryParse(s0, out id)) { log?.Invoke($"skill_parse_row_skilldamage: Invalid skill {s0} given, skipping."); return false; }
        }
        else id = skills.IdOf(s0);
        if (id <= 0 || skills.Get(id) is null) return false;

        _rows.Remove(id); // skill->damage = {}
        var s1 = split[1].Trim();
        int caster;
        if (s1.Length > 0 && char.IsAsciiDigit(s1[0]))
        {
            if (!int.TryParse(s1, out caster)) { log?.Invoke($"skill_parse_row_skilldamage: Invalid caster {s1} given for skill {id}, skipping."); return false; }
        }
        else if (CasterConstant(s1) is { } k) caster = k;
        else { log?.Invoke($"skill_parse_row_skilldamage: Invalid caster constant given for skill {id}, skipping."); return false; }

        if (!int.TryParse(split[2].Trim(), out var map)) { log?.Invoke($"skill_parse_row_skilldamage: Invalid map {split[2]} given for skill {id}, skipping."); return false; }

        var rate = new int[SkillDamageEntry.Types];
        for (int offset = 3, i = 0; i < SkillDamageEntry.Types && offset < split.Length; i++, offset++)
        {
            var (value, ok) = StrTol(split[offset]);
            if (!ok) { log?.Invoke($"skill_parse_row_skilldamage: Invalid damage {split[offset]} given for skill {id}, defaulting to 0."); value = 0; }
            rate[i] = Math.Clamp(value, -100, 100000);
        }
        _rows[id] = new SkillDamageEntry(map, (ushort)caster, rate);
        return true;
    }

    /// <summary>script_get_constant for the BL_* caster names (script_constants.hpp, BL_ALL 0xfff).</summary>
    public static int? CasterConstant(string name) => name.ToUpperInvariant() switch
    {
        "BL_PC" => BlPc, "BL_MOB" => BlMob, "BL_PET" => BlPet, "BL_HOM" => BlHom,
        "BL_MER" => BlMer, "BL_ITEM" => BlItem, "BL_SKILL" => BlSkill, "BL_NPC" => BlNpc,
        "BL_CHAT" => BlChat, "BL_ELEM" => BlElem, "BL_CHAR" => BlChar, "BL_ALL" => BlAll,
        _ => null,
    };

    /// <summary>strtol with rathena's check "*result &amp;&amp; *result != ' '": leading spaces and a sign, digits, then end or a space.</summary>
    private static (int Value, bool Ok) StrTol(string s)
    {
        var i = 0;
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        var start = i;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) i++;
        var digits = i;
        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
        long v = 0;
        if (i > digits) long.TryParse(s[start..i], out v);
        var ok = i >= s.Length || s[i] == ' ';
        return ((int)Math.Clamp(v, int.MinValue, int.MaxValue), ok);
    }
}
