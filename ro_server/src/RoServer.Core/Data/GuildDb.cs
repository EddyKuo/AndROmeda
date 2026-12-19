// Guild data: experience per guild level (db/exp_guild.yml), the guild skill tree
// (db/guild_skill_tree.yml) and what clif_guild_skillinfo needs from skill_db for the GD_* skills.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/char/int_guild.cpp:744-801 GuildExpDatabase::parseBodyNode / loadingFinished, 860-864 get_nextexp
//  - src/map/guild.cpp:85-191 GuildSkillTreeDatabase::parseBodyNode, 235-268 guild_skill_get_max,
//    guild_check_skill_require
//  - src/map/skill.cpp:14862-14877 (TargetType -> INF_*_SKILL), 14931-14937 (Range), 15295-15301 (SpCost)
//  - conf/char_athena.conf guild_exp_rate, char_name_option, char_name_letters (int_guild.cpp:1185-1205 checks
//    guild names with them) and conf/inter_athena.conf emblem_transparency_limit (clif_validate_emblem)
// skill_db.yml is large; only its GD_* block (Id 10000..10019) is parsed here. The rest of the skill
// database arrives with M6.
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>One guild skill: tree entry plus the skill_db fields the guild window shows.</summary>
public sealed record GuildSkillInfo(int Id, string Name, int Max, int Inf, IReadOnlyDictionary<int, int> Need, int[] Sp, int[] Range)
{
    public int SpAt(int lv) => lv <= 0 || Sp.Length == 0 ? 0 : Sp[Math.Min(lv, Sp.Length) - 1];
    public int RangeAt(int lv) => lv <= 0 || Range.Length == 0 ? 0 : Range[Math.Min(lv, Range.Length) - 1];
}

public sealed class GuildDb
{
    /// <summary>MAX_GUILDLEVEL (src/common/mmo.hpp:109).</summary>
    public const int MaxGuildLevel = 50;
    /// <summary>GD_SKILLBASE (src/common/mmo.hpp:863).</summary>
    public const int SkillBase = 10000;
    /// <summary>MAX_GUILDSKILL with RENEWAL (src/common/mmo.hpp:105).</summary>
    public const int MaxGuildSkill = 20;

    private readonly Dictionary<int, long> _exp = new();
    private readonly Dictionary<int, GuildSkillInfo> _skills = new();
    private readonly Dictionary<string, int> _skillIds = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>char_athena.conf guild_exp_rate (percent of taxed exp that reaches the guild).</summary>
    public int ExpRate { get; private set; } = 100;
    /// <summary>char_athena.conf char_name_option (0 any, 1 only char_name_letters, 2 none of them); applies to guild names.</summary>
    public int NameOption { get; private set; }
    public string NameLetters { get; private set; } = "";
    /// <summary>inter_athena.conf emblem_transparency_limit (percent; 100 turns the check off).</summary>
    public int EmblemTransparencyLimit { get; private set; } = 80;

    public static GuildDb Empty { get; } = new();

    /// <summary>GuildExpDatabase::get_nextexp: 0 for an unknown level.</summary>
    public long NextExp(int level) => _exp.GetValueOrDefault(level);

    public GuildSkillInfo? Skill(int id) => _skills.GetValueOrDefault(id);

    /// <summary>skill_name2id for the GD_* names; 0 when unknown.</summary>
    public int SkillId(string name) => _skillIds.GetValueOrDefault(name);

    /// <summary>guild_skill_get_max.</summary>
    public int SkillMax(int id) => _skills.TryGetValue(id, out var s) ? s.Max : 0;

    /// <summary>For tests: a database with the given experience table.</summary>
    public static GuildDb With(IReadOnlyDictionary<int, long> exp, int expRate = 100)
    {
        var db = new GuildDb { ExpRate = expRate };
        foreach (var (lv, e) in exp) db._exp[lv] = e;
        return db;
    }

    public static GuildDb Load(RathenaPaths paths, BattleConfig battle)
    {
        var db = new GuildDb();
        foreach (var n in Bodies(paths, "db/exp_guild.yml", "GUILD_EXP_DB"))
        {
            var level = Int(n, "Level");
            if (level <= 0 || level >= MaxGuildLevel) continue; // "The minimum guild level is 1" / exceeds MAX_GUILDLEVEL
            if (Str(n, "Exp") is { } e && long.TryParse(e, out var exp)) db._exp[level] = exp;
        }

        // GD_* names and the skill_db fields of their entries.
        var info = ReadGuildSkills(paths);
        foreach (var (id, (name, _, _, _)) in info) db._skillIds[name] = id;

        foreach (var n in Bodies(paths, "db/guild_skill_tree.yml", "GUILD_SKILL_TREE_DB"))
        {
            if (Str(n, "Id") is not { } name || db.SkillId(name) is var id && id == 0) continue;
            db._skills.TryGetValue(id, out var existing);
            if (existing is null && !Has(n, "MaxLevel")) continue;
            var max = Has(n, "MaxLevel") ? Int(n, "MaxLevel") : existing!.Max;
            if (id == SkillBase + 5 && battle.Get("require_glory_guild", 0) != 0 && max == 0) max = 1; // GD_GLORYGUILD
            var need = new Dictionary<int, int>(existing?.Need ?? new Dictionary<int, int>());
            if (n.Children.TryGetValue(new YamlScalarNode("Required"), out var req) && req is YamlSequenceNode list)
                foreach (var rq in list.Children.OfType<YamlMappingNode>())
                {
                    if (Str(rq, "Id") is not { } rn || db.SkillId(rn) is var rid && rid == 0) continue;
                    if (!need.ContainsKey(rid) && !Has(rq, "Level")) continue;
                    if (Has(rq, "Level"))
                    {
                        var lv = Int(rq, "Level");
                        if (lv == 0) continue;
                        need[rid] = lv;
                    }
                }
            var (sname, inf, sp, range) = info.TryGetValue(id, out var i) ? i : (name, 0, Array.Empty<int>(), Array.Empty<int>());
            db._skills[id] = new GuildSkillInfo(id, sname, max, inf, need, sp, range);
        }
        db.ExpRate = ReadConf(paths, CharConf, "guild_exp_rate") is { } rate && int.TryParse(rate, out var r) ? r : 100;
        db.NameOption = ReadConf(paths, CharConf, "char_name_option") is { } o && int.TryParse(o, out var opt) ? opt : 0;
        db.NameLetters = ReadConf(paths, CharConf, "char_name_letters") ?? "";
        db.EmblemTransparencyLimit = ReadConf(paths, InterConf, "emblem_transparency_limit") is { } l && int.TryParse(l, out var lim) ? lim : 80;
        return db;
    }

    /// <summary>INF_*_SKILL (src/map/skill.hpp:79-85).</summary>
    private static int Inf(string? targetType) => targetType switch
    {
        "Attack" => 0x01, "Ground" => 0x02, "Self" => 0x04, "Support" => 0x10, "Trap" => 0x20, _ => 0,
    };

    private static Dictionary<int, (string Name, int Inf, int[] Sp, int[] Range)> ReadGuildSkills(RathenaPaths paths)
    {
        var result = new Dictionary<int, (string, int, int[], int[])>();
        foreach (var file in new[] { "db/re/skill_db.yml", "db/import/skill_db.yml" })
        {
            var path = paths.Resolve(file);
            if (!File.Exists(path)) continue;
            var text = File.ReadAllText(path);
            // Entries start with "  - Id: N" at the body's indentation; take the GD_* ones only.
            var starts = Regex.Matches(text, @"^  - Id: (\d+)\s*$", RegexOptions.Multiline);
            for (var k = 0; k < starts.Count; k++)
            {
                var id = int.Parse(starts[k].Groups[1].Value);
                if (id < SkillBase || id >= SkillBase + MaxGuildSkill) continue;
                var end = k + 1 < starts.Count ? starts[k + 1].Index : text.Length;
                var chunk = "Body:\n" + text[starts[k].Index..end];
                // A Footer (or another top-level key) after the last entry ends the chunk too.
                var top = Regex.Match(chunk[6..], @"^\S", RegexOptions.Multiline);
                if (top.Success) chunk = chunk[..(6 + top.Index)];
                var stream = new YamlStream();
                stream.Load(new StringReader(chunk));
                if (stream.Documents[0].RootNode is not YamlMappingNode root
                    || root.Children[new YamlScalarNode("Body")] is not YamlSequenceNode seq
                    || seq.Children.FirstOrDefault() is not YamlMappingNode n) continue;
                result.TryGetValue(id, out var old);
                var name = Str(n, "Name") ?? old.Item1 ?? "";
                var inf = Has(n, "TargetType") ? Inf(Str(n, "TargetType")) : old.Item2;
                var range = Has(n, "Range") ? Levels(n, "Range", "Size") : old.Item4 ?? [];
                var sp = Map(n, "Requires") is { } req && Has(req, "SpCost") ? Levels(req, "SpCost", "Amount") : old.Item3 ?? [];
                result[id] = (name, inf, sp, range);
            }
        }
        return result;
    }

    /// <summary>SkillDatabase::parseNode: a single value, or a list of Level/value pairs (missing levels repeat the last).</summary>
    private static int[] Levels(YamlMappingNode node, string key, string valueKey)
    {
        var v = node.Children[new YamlScalarNode(key)];
        if (v is YamlScalarNode s) return int.TryParse(s.Value, out var one) ? [one] : [];
        if (v is not YamlSequenceNode list) return [];
        var byLevel = new SortedDictionary<int, int>();
        foreach (var e in list.Children.OfType<YamlMappingNode>()) byLevel[Int(e, "Level")] = Int(e, valueKey);
        if (byLevel.Count == 0) return [];
        var max = byLevel.Keys.Max();
        var arr = new int[max];
        var last = 0;
        for (var lv = 1; lv <= max; lv++) arr[lv - 1] = last = byLevel.TryGetValue(lv, out var x) ? x : last;
        return arr;
    }

    private static readonly string[] CharConf = ["conf/char_athena.conf", "conf/import/char_conf.txt"];
    private static readonly string[] InterConf = ["conf/inter_athena.conf", "conf/import/inter_conf.txt"];

    /// <summary>
    /// A "key: value" setting of a rathena conf file and its import (the last one wins). Like config_read's
    /// sscanf("%[^:]: %[^\r\n]"): spaces after the colon are skipped, the rest of the line is the value.
    /// </summary>
    private static string? ReadConf(RathenaPaths paths, string[] files, string key)
    {
        string? value = null;
        foreach (var file in files)
        {
            var path = paths.Resolve(file);
            if (!File.Exists(path)) continue;
            foreach (var line in File.ReadLines(path))
            {
                var m = Regex.Match(line, @"^" + Regex.Escape(key) + @":\s*([^\r\n]*)$");
                if (m.Success) value = m.Groups[1].Value;
            }
        }
        return value;
    }
}
