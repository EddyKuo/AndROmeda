// Status change table: db/re/status.yml and its imports. Ported from rathena src/map/status.cpp
// StatusDatabase::parseBodyNode 15871-16330 (commit 1c33058), GPL-3.0. Names are resolved with
// the SC_, EFST_, SCS_, SCF_, OPT1_, OPT2_, OPT3_ and OPTION_ enums of rathena's status.hpp.
// CalcFlags is read but the server recalculates everything on a change (status_calc_bl with all
// flags), so it is kept only for reference. Script (the bonuses of foods, ATK / MATK potions, event buffs ...) is run by
// StatusCalcPort. Not read: the Skill2/AP lookups.
// db/status_disabled.txt and db/import/status_disabled.txt (SCDisabled, status_readdb_status_disabled 15750-15766 and
// the sv_readdb call in status_readdb 16466; rules47a): the map types a status is removed from and cannot start on
// (Status/StatusDisabled.cs).
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>struct s_status_change_db, the parts the server uses.</summary>
public sealed class StatusChangeData
{
    public int Type { get; init; }
    public string Name { get; init; } = "";
    /// <summary>EFST_* icon, -1 = EFST_BLANK.</summary>
    public int Icon { get; set; } = -1;
    /// <summary>Skill whose durations the status uses (DurationLookup), 0 = none.</summary>
    public int Skill { get; set; }
    /// <summary>SCS_* names (NoMove, NoCast, NoAttack, ...).</summary>
    public HashSet<string> States { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> CalcFlags { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int Opt1 { get; set; }
    public int Opt2 { get; set; }
    public int Opt3 { get; set; }
    public int Options { get; set; }
    /// <summary>SCF_* names (BossResist, Debuff, NoDispell, ...).</summary>
    public HashSet<string> Flags { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int MinRate { get; set; }
    public int MinDuration { get; set; }
    public List<int> Fail { get; } = [];
    public List<int> EndOnStart { get; } = [];
    public List<int> EndReturn { get; } = [];
    public List<int> EndOnEnd { get; } = [];
    /// <summary>s_status_change_db::script as an item for StatusCalcPort; null = the status has none.</summary>
    public ItemData? Script { get; set; }
}

public sealed class StatusDb
{
    private readonly Dictionary<int, StatusChangeData> _db = new();
    private Dictionary<string, long> _sc = new(StringComparer.OrdinalIgnoreCase);

    public StatusChangeData? Get(int type) => _db.GetValueOrDefault(type);
    /// <summary>SC_* by name ("SC_BLESSING" or "Blessing"); -1 when unknown.</summary>
    public int IdOf(string name)
    {
        if (!name.StartsWith("SC_", StringComparison.OrdinalIgnoreCase)) name = "SC_" + name;
        return _sc.TryGetValue(name, out var v) ? (int)v : -1;
    }
    public int Count => _db.Count;
    public IEnumerable<StatusChangeData> All => _db.Values;

    private readonly Dictionary<int, int> _disabled = new();

    /// <summary>SCDisabled[type] (status_disabled.txt): 1 normal maps, 2 PvP, 4 GvG, 8 battlegrounds, 16 WoE:TE, 32 << n zone n+1.</summary>
    public int Disabled(int type) => _disabled.GetValueOrDefault(type);
    public bool AnyDisabled => _disabled.Count > 0;

    private HashSet<int>? _nonPlayerIcons;

    /// <summary>
    /// StatusRelevantBLTypes (status.cpp:16418-16423, read by status_efst_get_bl_type 1045-1049): an icon reaches a
    /// monster or other non-player only when its status has the BlEffect flag; a status without it sets the icon back
    /// to BL_PC. rAthena walks its hash map; this walks the SC ids in order (inference: same result while no icon is
    /// shared by statuses with and without BlEffect).
    /// </summary>
    public bool IconShownOnNonPlayers(int icon)
    {
        if (_nonPlayerIcons is null)
        {
            var set = new HashSet<int>();
            foreach (var s in _db.Values.OrderBy(s => s.Type))
            {
                if (s.Icon < 0) continue;
                if (s.Flags.Contains("BlEffect")) set.Add(s.Icon);
                else set.Remove(s.Icon);
            }
            _nonPlayerIcons = set;
        }
        return _nonPlayerIcons.Contains(icon);
    }

    public static StatusDb Load(RathenaPaths paths, SkillDb skills)
    {
        var hpp = Path.Combine(paths.Root, "src", "map", "status.hpp");
        var defines = RathenaConstants.ReadDefines(hpp);
        var db = new StatusDb { _sc = RathenaConstants.ReadEnum(hpp, "enum sc_type : int16 {") };
        var efst = RathenaConstants.ReadEnum(hpp, "enum efst_type : int16{");
        var opt1 = RathenaConstants.ReadEnum(hpp, "enum e_sc_opt1 : uint16 {");
        var opt2 = RathenaConstants.ReadEnum(hpp, "enum e_sc_opt2 : uint16 {");
        var opt3 = RathenaConstants.ReadEnum(hpp, "enum e_sc_opt3 : uint32 {");
        var option = RathenaConstants.ReadEnum(hpp, "enum e_option : uint32 {", defines);
        foreach (var node in Bodies(paths, "db/status.yml", "STATUS_DB")) // db/status.yml imports db/re/ (Renewal), then db/import/
        {
            if (Str(node, "Status") is not { } name) continue;
            var type = db.IdOf(name);
            if (type < 0) continue;
            if (!db._db.TryGetValue(type, out var s)) db._db[type] = s = new StatusChangeData { Type = type, Name = name };
            if (Str(node, "Icon") is { } icon) s.Icon = efst.TryGetValue(icon, out var e) ? (int)e : -1;
            if (Str(node, "DurationLookup") is { } skill) s.Skill = skills.IdOf(skill);
            foreach (var (f, on) in Flags(node, "States")) { if (on) s.States.Add(f); else s.States.Remove(f); }
            foreach (var (f, on) in Flags(node, "CalcFlags")) { if (on) s.CalcFlags.Add(f); else s.CalcFlags.Remove(f); }
            if (Str(node, "Opt1") is { } o1) s.Opt1 = (int)opt1.GetValueOrDefault("OPT1_" + o1);
            foreach (var (f, on) in Flags(node, "Opt2")) s.Opt2 = Bit(s.Opt2, (int)opt2.GetValueOrDefault("OPT2_" + f), on);
            foreach (var (f, on) in Flags(node, "Opt3")) s.Opt3 = Bit(s.Opt3, (int)opt3.GetValueOrDefault("OPT3_" + f), on);
            foreach (var (f, on) in Flags(node, "Options")) s.Options = Bit(s.Options, (int)option.GetValueOrDefault("OPTION_" + f), on);
            foreach (var (f, on) in Flags(node, "Flags")) { if (on) s.Flags.Add(f); else s.Flags.Remove(f); }
            if (Has(node, "MinRate")) s.MinRate = Int(node, "MinRate");
            if (Has(node, "MinDuration")) s.MinDuration = Int(node, "MinDuration");
            List(db, node, "Fail", s.Fail);
            List(db, node, "EndOnStart", s.EndOnStart);
            List(db, node, "EndReturn", s.EndReturn);
            List(db, node, "EndOnEnd", s.EndOnEnd);
            if (Str(node, "Script") is { } script) // status.cpp:16293-16308 (parse_script); an empty one takes it away
                s.Script = string.IsNullOrWhiteSpace(script) ? null : new ItemData { Id = 0, AegisName = "", Name = "status " + name, Script = script };
        }
        db.LoadDisabled(paths);
        return db;
    }

    /// <summary>
    /// status_readdb: sv_readdb(db/, then db/import/, "status_disabled.txt", ',', 2 columns) with
    /// status_readdb_status_disabled: a number or an SC_ constant, SC_NONE &lt; type &lt; SC_MAX, SCDisabled is uint16.
    /// A later line for the same status replaces the earlier one.
    /// </summary>
    // Ported from rathena src/map/status.cpp:15750-15766, 16466 (commit 1c33058), GPL-3.0
    private void LoadDisabled(RathenaPaths paths)
    {
        var max = _sc.TryGetValue("SC_MAX", out var m) ? (int)m : int.MaxValue;
        foreach (var rel in new[] { "db/status_disabled.txt", "db/import/status_disabled.txt" })
        {
            var file = paths.Resolve(rel);
            if (!File.Exists(file)) continue;
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                var cols = line.Split(',');
                if (cols.Length < 2) continue; // sv_readdb: 2 columns
                var name = cols[0].Trim();
                var type = name.Length > 0 && char.IsDigit(name[0]) ? Atoi(name)
                    : _sc.TryGetValue(name, out var v) ? (int)v : -1; // script_get_constant
                if (type <= -1 || type >= max)
                {
                    Console.Error.WriteLine($"status_readdb_status_disabled: Invalid SC with type {name}.");
                    continue;
                }
                _disabled[type] = (ushort)Atoi(cols[1]); // (uint32)atol into uint16 SCDisabled
            }
        }
    }

    /// <summary>atoi / atol: leading digits (with sign), 0 when none.</summary>
    private static int Atoi(string s)
    {
        s = s.Trim();
        var i = 0;
        var neg = false;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) neg = s[i++] == '-';
        long v = 0;
        while (i < s.Length && char.IsDigit(s[i]) && v < int.MaxValue) v = v * 10 + (s[i++] - '0');
        return (int)(neg ? -v : Math.Min(v, int.MaxValue));
    }

    private static int Bit(int v, int bit, bool on) => on ? v | bit : v & ~bit;

    private static void List(StatusDb db, YamlMappingNode node, string key, List<int> into)
    {
        foreach (var (f, on) in Flags(node, key))
        {
            var id = db.IdOf(f);
            if (id < 0) continue;
            if (on && !into.Contains(id)) into.Add(id);
            else if (!on) into.Remove(id);
        }
    }
}
