// Skill database: db/re/skill_db.yml and its imports. Ported from rathena
// src/map/skill.cpp SkillDatabase::parseNode 14705-14768 (per-level arrays with the
// linear-trend fill) and SkillDatabase::parseBodyNode 14775-15734 (commit 1c33058), GPL-3.0.
// Constant names (INF_, INF2_, NK_, BF_, DMG_, ELE_, W_, ST_, SKILL_CAST_, UNT_, UF_, SC_)
// are read from rathena's own headers so the numbers cannot drift.
// CopyFlags: Skill Plagiarism / Reproduce and RemoveRequirement (skill.cpp:15049-15103).
// GiveAp, Requires.ApCost and ApRateCost (skill.cpp:15304-15332, 15570-15574) feed the AP system (Status/ApPort.cs).
// Not read: NoNearNPC, CastDefenseReduction, unit_nonearnpc; Requires.Ammo is kept by name only.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>struct s_skill_db (skill.hpp), the parts the server uses.</summary>
public sealed class SkillData
{
    public const int MaxSkillLevel = 13; // mmo.hpp MAX_SKILL_LEVEL

    public int Id { get; init; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int MaxLevel { get; set; }
    /// <summary>BF_WEAPON / BF_MAGIC / BF_MISC, 0 = BF_NONE.</summary>
    public int SkillType { get; set; }
    /// <summary>INF_* bits (0 = passive).</summary>
    public int Inf { get; set; }
    public HashSet<string> Inf2 { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>s_skill_db::nocast from skill_nocast_db.txt: 1 normal maps, 2 PvP, 4 GvG, 8 BG, 16 WoE:TE, the rest restricted zones.</summary>
    public int NoCast { get; set; }
    /// <summary>CopyFlags.Skill: copyable.option SKILL_COPY_PLAGIARISM / SKILL_COPY_REPRODUCE.</summary>
    public bool CopyPlagiarism { get; set; }
    public bool CopyReproduce { get; set; }
    /// <summary>CopyFlags.RemoveRequirement (copyable.req_opt, SKILL_REQ_* names without the prefix).</summary>
    public HashSet<string> CopyRemoveRequirement { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Nk { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int[] Range { get; } = new int[MaxSkillLevel];
    /// <summary>e_damage_type of the hit (DMG_NORMAL, DMG_SINGLE, DMG_MULTI_HIT...).</summary>
    public int Hit { get; set; }
    public int[] Num { get; } = new int[MaxSkillLevel];
    /// <summary>The weapon's element, the endowing status's, a random one: numbers of ours, see SkillDb.Element.</summary>
    public const int EleWeapon = -1, EleEndowed = -2, EleRandom = -3;
    /// <summary>ELE_* per level, or EleWeapon, EleEndowed, EleRandom.</summary>
    public int[] Element { get; } = new int[MaxSkillLevel];
    public int[] Splash { get; } = new int[MaxSkillLevel];
    public int[] MaxCount { get; } = new int[MaxSkillLevel];
    public int[] BlewCount { get; } = new int[MaxSkillLevel];
    public bool CastCancel { get; set; } = true;
    public int[] Cast { get; } = new int[MaxSkillLevel];
    public int[] Delay { get; } = new int[MaxSkillLevel];
    public int[] WalkDelay { get; } = new int[MaxSkillLevel];
    public int[] UpkeepTime { get; } = new int[MaxSkillLevel];
    public int[] UpkeepTime2 { get; } = new int[MaxSkillLevel];
    public int[] Cooldown { get; } = new int[MaxSkillLevel];
    public int[] FixedCast { get; } = new int[MaxSkillLevel];
    /// <summary>GiveAp: AP the caster gains when the skill is cast (skill_get_giveap).</summary>
    public int[] GiveAp { get; } = new int[MaxSkillLevel];
    /// <summary>SKILL_CAST_* bits of CastTimeFlags (castnodex) and CastDelayFlags (delaynodex).</summary>
    public int CastNoDex { get; set; }
    public int DelayNoDex { get; set; }
    public SkillRequire Require { get; } = new();
    /// <summary>UNT_* of Unit.Id; 0 when the skill places no unit.</summary>
    public int UnitId { get; set; }
    /// <summary>UNT_* of Unit.AlternateId (skill_get_unit_id2: Warp Portal's waiting cell).</summary>
    public int UnitId2 { get; set; }
    public int[] UnitLayoutType { get; } = new int[MaxSkillLevel];
    public int[] UnitRange { get; } = new int[MaxSkillLevel];
    public int UnitInterval { get; set; }
    /// <summary>Unit.Target as written (BCT_ name without the prefix), "All" by default.</summary>
    public string UnitTarget { get; set; } = "All";
    public HashSet<string> UnitFlag { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>SC_* started by the skill (skill_get_sc), -1 = SC_NONE.</summary>
    public int Sc { get; set; } = -1;

    private static int Lv(int lv) => Math.Clamp(lv, 1, MaxSkillLevel) - 1;

    /// <summary>skill_get_lv: the level's value; past MAX_SKILL_LEVEL the trend of the last three levels continues.</summary>
    // Ported from rathena src/map/skill.cpp:162-172 (commit 1c33058), GPL-3.0
    public static int At(int[] arr, int lv)
    {
        var idx = Lv(lv);
        if (lv > MaxSkillLevel && arr[idx] > 1 && idx > 1)
        {
            int a = arr[idx - 2], b = arr[idx - 1], c = arr[idx];
            return c + (lv - MaxSkillLevel + 1) * (b - a) / 2 + (lv - MaxSkillLevel) * (c - b) / 2;
        }
        return arr[idx];
    }
    public int GetRange(int lv) => At(Range, lv);
    public int GetNum(int lv) => At(Num, lv);
    public int GetElement(int lv) => At(Element, lv);
    /// <summary>skill_get_splash: a negative splash (-1, "the whole screen") is AREA_SIZE.</summary>
    public int GetSplash(int lv) => At(Splash, lv) < 0 ? 14 : At(Splash, lv);
    public int GetBlewCount(int lv) => At(BlewCount, lv);
    public int GetCast(int lv) => At(Cast, lv);
    public int GetFixedCast(int lv) => At(FixedCast, lv);
    public int GetDelay(int lv) => At(Delay, lv);
    public int GetWalkDelay(int lv) => At(WalkDelay, lv);
    public int GetTime(int lv) => At(UpkeepTime, lv);
    public int GetTime2(int lv) => At(UpkeepTime2, lv);
    public int GetCooldown(int lv) => At(Cooldown, lv);
    public int GetMaxCount(int lv) => At(MaxCount, lv);
    public int GetUnitRange(int lv) => At(UnitRange, lv);
    public int GetUnitLayout(int lv) => At(UnitLayoutType, lv);
}

/// <summary>struct s_skill_require.</summary>
public sealed class SkillRequire
{
    public int[] Hp { get; } = new int[SkillData.MaxSkillLevel];
    public int[] Sp { get; } = new int[SkillData.MaxSkillLevel];
    public int[] HpRate { get; } = new int[SkillData.MaxSkillLevel];
    public int[] SpRate { get; } = new int[SkillData.MaxSkillLevel];
    /// <summary>ApCost and ApRateCost (s_skill_require.ap / ap_rate).</summary>
    public int[] Ap { get; } = new int[SkillData.MaxSkillLevel];
    public int[] ApRate { get; } = new int[SkillData.MaxSkillLevel];
    public int[] MaxHpTrigger { get; } = new int[SkillData.MaxSkillLevel];
    public int[] Zeny { get; } = new int[SkillData.MaxSkillLevel];
    public int[] SpiritBall { get; } = new int[SkillData.MaxSkillLevel];
    /// <summary>Bit 1 &lt;&lt; W_* per allowed weapon; 0 = any.</summary>
    public int Weapon { get; set; }
    public HashSet<string> Ammo { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int[] AmmoQty { get; } = new int[SkillData.MaxSkillLevel];
    /// <summary>ST_* (e_require_state).</summary>
    public int State { get; set; }
    public List<int> Status { get; } = [];
    /// <summary>Requires.Equipment: the items (eqItem) the skill needs worn or carried.</summary>
    public List<int> EqItem { get; } = [];
    /// <summary>ItemCost entries (item id, amount); with Level the index is level - 1.</summary>
    public int[] ItemId { get; } = new int[10];
    public int[] Amount { get; } = new int[10];
    public bool ItemIdLevelDependent { get; set; }
}

public sealed class SkillDb
{
    private readonly Dictionary<int, SkillData> _skills = new();
    private readonly Dictionary<string, int> _names = new(StringComparer.OrdinalIgnoreCase);
    public SkillConstants Constants { get; private init; } = SkillConstants.Empty;

    public SkillData? Get(int id) => _skills.GetValueOrDefault(id);
    /// <summary>skill_name2id: 0 when unknown.</summary>
    public int IdOf(string name) => _names.GetValueOrDefault(name);
    public IEnumerable<SkillData> All => _skills.Values;
    public int Count => _skills.Count;

    public static SkillDb Load(RathenaPaths paths, ItemDb items)
    {
        var k = SkillConstants.Load(paths);
        var db = new SkillDb { Constants = k };
        foreach (var node in Bodies(paths, "db/skill_db.yml", "SKILL_DB")) // db/skill_db.yml imports db/re/ (Renewal), then db/import/
            db.Parse(node, k, items);
        db.LoadNoCast(paths);
        return db;
    }

    // Ported from rathena src/map/skill.cpp:15916-15925 skill_parse_row_nocastdb and the sv_readdb at 16270
    // (db/re/ then db/import/, the flags of both are or-ed), commit 1c33058, GPL-3.0
    private void LoadNoCast(RathenaPaths paths)
    {
        foreach (var rel in new[] { "db/re/skill_nocast_db.txt", "db/import/skill_nocast_db.txt" })
        {
            var file = paths.Resolve(rel);
            if (!File.Exists(file)) continue;
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
                var cols = line.Split(',');
                if (cols.Length < 2) continue;
                if (_skills.TryGetValue(LeadingInt(cols[0]), out var s)) s.NoCast |= LeadingInt(cols[1]);
            }
        }
    }

    /// <summary>
    /// The number of an element. map.hpp puts ELE_WEAPON, ELE_ENDOWED and ELE_RANDOM behind ELE_MAX (12, 13, 14); here they are
    /// -1, -2 and -3, so that a number of 0 or more is a real element (battle.cpp:3460-3560 asks for the three by name). Taken
    /// over as 12, every weapon skill hit with a random element.
    /// </summary>
    private static int Element(SkillConstants k, string name) => name.ToLowerInvariant() switch
    {
        "weapon" => SkillData.EleWeapon, "endowed" => SkillData.EleEndowed, "random" => SkillData.EleRandom,
        _ => (int)k.Get("ELE_" + name),
    };

    /// <summary>atoi: the leading digits, 0 when none.</summary>
    private static int LeadingInt(string s)
    {
        s = s.Trim();
        var i = 0;
        long v = 0;
        while (i < s.Length && char.IsDigit(s[i]) && v < int.MaxValue) v = v * 10 + (s[i++] - '0');
        return (int)v;
    }

    /// <summary>Adds an entry (tests and imports use the same parser).</summary>
    public void Put(SkillData s)
    {
        _skills[s.Id] = s;
        if (s.Name.Length > 0) _names[s.Name] = s.Id;
    }

    // Ported from rathena src/map/skill.cpp:14775-15734 (commit 1c33058), GPL-3.0
    private void Parse(YamlMappingNode node, SkillConstants k, ItemDb items)
    {
        if (!int.TryParse(Str(node, "Id"), out var id)) return;
        var exists = _skills.TryGetValue(id, out var s);
        if (!exists)
        {
            if (!Has(node, "Name") || !Has(node, "Description") || !Has(node, "MaxLevel")) return;
            s = new SkillData { Id = id };
        }
        if (Str(node, "Name") is { } name) s!.Name = name;
        if (Str(node, "Description") is { } desc) s!.Description = desc;
        if (Has(node, "MaxLevel")) s!.MaxLevel = Math.Clamp(Int(node, "MaxLevel"), 1, SkillData.MaxSkillLevel);
        if (Str(node, "Type") is { } type) s!.SkillType = (int)k.Get("BF_" + type);
        if (Str(node, "TargetType") is { } inf) s!.Inf = (int)k.Get("INF_" + inf + "_SKILL");
        foreach (var (f, on) in Flags(node, "DamageFlags")) { if (on) s!.Nk.Add(f); else s!.Nk.Remove(f); }
        foreach (var (f, on) in Flags(node, "Flags")) { if (on) s!.Inf2.Add(f); else s!.Inf2.Remove(f); }
        if (Has(node, "CopyFlags") && node.Children[new YamlScalarNode("CopyFlags")] is YamlMappingNode copy)
        {
            foreach (var (f, on) in Flags(copy, "Skill"))
            {
                if (f.Equals("Plagiarism", StringComparison.OrdinalIgnoreCase)) s!.CopyPlagiarism = on;
                if (f.Equals("Reproduce", StringComparison.OrdinalIgnoreCase)) s!.CopyReproduce = on;
            }
            s!.CopyRemoveRequirement.Clear();
            foreach (var (f, on) in Flags(copy, "RemoveRequirement")) if (on) s!.CopyRemoveRequirement.Add(f);
        }
        if (Has(node, "Range")) ParseNode(node, "Range", "Size", s!.Range);
        if (Str(node, "Hit") is { } hit) s!.Hit = (int)k.Get("DMG_" + hit);
        if (Has(node, "HitCount")) ParseNode(node, "HitCount", "Count", s!.Num);
        if (Has(node, "Element"))
        {
            if (node.Children[new YamlScalarNode("Element")] is YamlSequenceNode seq)
            {
                foreach (var it in seq.Children.OfType<YamlMappingNode>())
                    if (Int(it, "Level") is var l and >= 1 and <= SkillData.MaxSkillLevel && Str(it, "Element") is { } e)
                        s!.Element[l - 1] = Element(k, e);
            }
            else Array.Fill(s!.Element, Element(k, Str(node, "Element") ?? "Neutral"));
        }
        if (Has(node, "SplashArea")) ParseNode(node, "SplashArea", "Area", s!.Splash);
        if (Has(node, "ActiveInstance")) ParseNode(node, "ActiveInstance", "Max", s!.MaxCount);
        if (Has(node, "Knockback")) ParseNode(node, "Knockback", "Amount", s!.BlewCount);
        if (Has(node, "CastCancel")) s!.CastCancel = Bool(node, "CastCancel");
        if (Has(node, "CastTime")) ParseNode(node, "CastTime", "Time", s!.Cast);
        if (Has(node, "AfterCastActDelay")) ParseNode(node, "AfterCastActDelay", "Time", s!.Delay);
        if (Has(node, "AfterCastWalkDelay")) ParseNode(node, "AfterCastWalkDelay", "Time", s!.WalkDelay);
        if (Has(node, "Duration1")) ParseNode(node, "Duration1", "Time", s!.UpkeepTime);
        if (Has(node, "Duration2")) ParseNode(node, "Duration2", "Time", s!.UpkeepTime2);
        if (Has(node, "Cooldown")) ParseNode(node, "Cooldown", "Time", s!.Cooldown);
        if (Has(node, "FixedCastTime")) ParseNode(node, "FixedCastTime", "Time", s!.FixedCast); // RENEWAL_CAST
        if (Has(node, "GiveAp")) ParseNode(node, "GiveAp", "Amount", s!.GiveAp);
        foreach (var (f, on) in Flags(node, "CastTimeFlags"))
            s!.CastNoDex = on ? s.CastNoDex | (int)k.Get("SKILL_CAST_" + f) : s.CastNoDex & ~(int)k.Get("SKILL_CAST_" + f);
        foreach (var (f, on) in Flags(node, "CastDelayFlags"))
            s!.DelayNoDex = on ? s.DelayNoDex | (int)k.Get("SKILL_CAST_" + f) : s.DelayNoDex & ~(int)k.Get("SKILL_CAST_" + f);
        if (Map(node, "Requires") is { } req) ParseRequire(req, s!.Require, k, items);
        if (Map(node, "Unit") is { } unit)
        {
            if (Str(unit, "Id") is { } u) s!.UnitId = (int)k.Get("UNT_" + u);
            if (Str(unit, "AlternateId") is { } u2) s!.UnitId2 = (int)k.Get("UNT_" + u2);
            if (Has(unit, "Layout")) ParseNode(unit, "Layout", "Size", s!.UnitLayoutType);
            if (Has(unit, "Range")) ParseNode(unit, "Range", "Size", s!.UnitRange);
            if (Has(unit, "Interval")) s!.UnitInterval = Int(unit, "Interval");
            if (Str(unit, "Target") is { } t) s!.UnitTarget = t;
            foreach (var (f, on) in Flags(unit, "Flag")) { if (on) s!.UnitFlag.Add(f); else s!.UnitFlag.Remove(f); }
        }
        if (Str(node, "Status") is { } sc) s!.Sc = (int)k.Get("SC_" + sc, -1);
        Put(s!);
    }

    private static void ParseRequire(YamlMappingNode r, SkillRequire q, SkillConstants k, ItemDb items)
    {
        if (Has(r, "HpCost")) ParseNode(r, "HpCost", "Amount", q.Hp);
        if (Has(r, "SpCost")) ParseNode(r, "SpCost", "Amount", q.Sp);
        if (Has(r, "HpRateCost")) ParseNode(r, "HpRateCost", "Amount", q.HpRate);
        if (Has(r, "SpRateCost")) ParseNode(r, "SpRateCost", "Amount", q.SpRate);
        if (Has(r, "ApCost")) ParseNode(r, "ApCost", "Amount", q.Ap);
        if (Has(r, "ApRateCost")) ParseNode(r, "ApRateCost", "Amount", q.ApRate);
        if (Has(r, "MaxHpTrigger")) ParseNode(r, "MaxHpTrigger", "Amount", q.MaxHpTrigger);
        if (Has(r, "ZenyCost")) ParseNode(r, "ZenyCost", "Amount", q.Zeny);
        if (Has(r, "SpiritSphereCost")) ParseNode(r, "SpiritSphereCost", "Amount", q.SpiritBall);
        foreach (var (w, on) in Flags(r, "Weapon"))
        {
            if (w.Equals("All", StringComparison.OrdinalIgnoreCase)) { if (on) q.Weapon = 0; continue; }
            var bit = 1 << (int)k.Get("W_" + w);
            q.Weapon = on ? q.Weapon | bit : q.Weapon & ~bit;
        }
        foreach (var (a, on) in Flags(r, "Ammo"))
        {
            if (a.Equals("None", StringComparison.OrdinalIgnoreCase)) { if (on) q.Ammo.Clear(); continue; }
            if (on) q.Ammo.Add(a); else q.Ammo.Remove(a);
        }
        if (Has(r, "AmmoAmount")) ParseNode(r, "AmmoAmount", "Amount", q.AmmoQty);
        if (Str(r, "State") is { } st) q.State = (int)k.Get("ST_" + st);
        foreach (var (name, on) in Flags(r, "Status"))
        {
            var sc = (int)k.Get("SC_" + name, -1);
            if (sc < 0) continue;
            if (on && !q.Status.Contains(sc)) q.Status.Add(sc);
            else if (!on) q.Status.Remove(sc);
        }
        foreach (var (name, on) in Flags(r, "Equipment")) // skill.cpp:15540-15560
        {
            if (items.Get(name) is not { } eq) continue;
            if (on && !q.EqItem.Contains(eq.Id)) q.EqItem.Add(eq.Id);
            else if (!on) q.EqItem.Remove(eq.Id);
        }
        if (r.Children.TryGetValue(new YamlScalarNode("ItemCost"), out var ic) && ic is YamlSequenceNode costs)
        {
            var count = 0;
            foreach (var it in costs.Children.OfType<YamlMappingNode>())
            {
                if (Str(it, "Item") is not { } itemName || items.Get(itemName) is not { } item) continue;
                if (!int.TryParse(Str(it, "Amount"), out var amount)) continue;
                if (Has(it, "Level")) { count = Int(it, "Level") - 1; q.ItemIdLevelDependent = true; }
                if (count < 0 || count >= q.ItemId.Length) continue;
                q.ItemId[count] = item.Id;
                q.Amount[count] = amount;
                count++;
            }
        }
    }

    /// <summary>SkillDatabase::parseNode: a scalar fills every level; a list sets levels and continues the trend.</summary>
    // Ported from rathena src/map/skill.cpp:14705-14768 (commit 1c33058), GPL-3.0
    internal static void ParseNode(YamlMappingNode node, string name, string sub, int[] arr)
    {
        var child = node.Children[new YamlScalarNode(name)];
        if (child is YamlScalarNode sc)
        {
            if (int.TryParse(sc.Value, out var v)) Array.Fill(arr, v);
            return;
        }
        if (child is not YamlSequenceNode seq) return;
        var maxLevel = 0;
        foreach (var it in seq.Children.OfType<YamlMappingNode>())
        {
            var lv = Int(it, "Level");
            if (lv < 1 || lv > SkillData.MaxSkillLevel) continue;
            if (!int.TryParse(Str(it, sub), out var v)) continue;
            arr[lv - 1] = v;
            maxLevel = Math.Max(maxLevel, lv);
        }
        if (maxLevel == 0) return;
        var i = maxLevel;
        for (var step = 1; step <= i / 2; step++)
        {
            var diff = arr[i - 1] - arr[i - step - 1];
            int j;
            for (j = i - 1; j >= step; j--)
                if (arr[j] - arr[j - step] != diff) break;
            if (j >= step) continue;
            for (; i < SkillData.MaxSkillLevel; i++)
            {
                arr[i] = arr[i - step] + diff;
                if (arr[i] < 1 && arr[i - 1] >= 0) { arr[i] = 1; diff = 0; step = 1; }
            }
            return;
        }
        for (; i < arr.Length; i++) arr[i] = arr[maxLevel - 1];
    }
}

/// <summary>The rathena constants skill and status tables are written with.</summary>
public sealed class SkillConstants
{
    private readonly Dictionary<string, long> _values = new(StringComparer.OrdinalIgnoreCase);
    public static SkillConstants Empty { get; } = new();

    public long Get(string name, long fallback = 0) => _values.TryGetValue(name, out var v) ? v : fallback;
    public bool TryGet(string name, out long value) => _values.TryGetValue(name, out value);

    public static SkillConstants Load(RathenaPaths paths)
    {
        var map = Path.Combine(paths.Root, "src", "map");
        var k = new SkillConstants();
        void Add(Dictionary<string, long> d) { foreach (var (n, v) in d) k._values[n] = v; }
        var skillHpp = Path.Combine(map, "skill.hpp");
        Add(RathenaConstants.ReadEnum(skillHpp, "enum e_skill_nk : uint8 {"));
        Add(RathenaConstants.ReadEnum(skillHpp, "enum e_skill_inf : uint16 {"));
        Add(RathenaConstants.ReadEnum(skillHpp, "enum e_skill_inf2 : uint8 {"));
        Add(RathenaConstants.ReadEnum(skillHpp, "enum e_skill_cast_flags : uint8 {"));
        Add(RathenaConstants.ReadEnum(skillHpp, "enum e_skill_unit_flag : uint8 {"));
        Add(RathenaConstants.ReadEnum(skillHpp, "enum e_require_state : uint8 {"));
        Add(RathenaConstants.ReadEnum(skillHpp, "enum e_skill_unit_id : uint16 {"));
        Add(RathenaConstants.ReadEnum(Path.Combine(map, "battle.hpp"), "enum e_battle_flag : uint16 {"));
        Add(RathenaConstants.ReadEnum(Path.Combine(map, "map.hpp"), "enum e_element : int8{"));
        Add(RathenaConstants.ReadEnum(Path.Combine(map, "clif.hpp"), "enum e_damage_type : uint8_t {"));
        Add(RathenaConstants.ReadEnum(Path.Combine(map, "pc.hpp"), "enum weapon_type : uint8 {"));
        Add(RathenaConstants.ReadEnum(Path.Combine(map, "status.hpp"), "enum sc_type : int16 {"));
        Add(RathenaConstants.ReadEnum(Path.Combine(map, "status.hpp"), "enum efst_type : int16{"));
        return k;
    }
}
