// Turns parsed NPC lines into what the map server places: sprite, trigger span, warp target and
// shop items, read from w4 the way the map-server parse functions do.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:3750-3785 npc_parseview
//  - src/map/npc.cpp:3893-3925 npc_parse_warp (w4 = <spanx>,<spany>,<to map>,<toX>,<toY>)
//  - src/map/npc.cpp:4001-4215 npc_parse_shop (NPCTYPE_SHOP: discount token, ",<id>:<price>" items; NPCTYPE_CASHSHOP:
//    the same without the discount; NPCTYPE_MARKETSHOP: ",<id>:<price>:<qty>" items, qty below -1 is unlimited; floating
//    shops with w1 "-")
//  - src/map/npc.cpp:4435-4445 npc_parse_script (the OnTouch span), 4525-4640 npc_parse_duplicate
//  - src/map/npc.cpp:3957-3979, 4479-4501 the <state> in w2, 4653-4656 a duplicate has the state of its source
//
// Differences on purpose:
// - Mob sprite names (mobdb_search_aegisname) and shop items (item_db) are resolved by the caller,
//   which has the databases: the result keeps the sprite name and the raw prices (-1 = item_db buy).
// - shop, cashshop and marketshop are placed (floating ones too: callshop and npcshopupdate find them by name);
//   itemshop and pointshop (none in rathena's npc tree at 1c33058) are counted by ScriptCheck but not placed yet.
// - The marketshop duplicate-item check of npc_parse_shop compares with the cost item id (0 here), so it never
//   matches in rathena; repeated items are kept as separate entries here too.
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Runtime;

public enum NpcPlacementKind { Warp, Shop, Script }

/// <summary>One NPC to put on a map.</summary>
public sealed record NpcPlacement
{
    public required NpcDefinition Definition { get; init; }
    public required NpcPlacementKind Kind { get; init; }
    public required string Map { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    public int Dir { get; init; }
    public required byte[] Name { get; init; }
    public required string ExName { get; init; }
    /// <summary>The sprite; null when ViewName names something only the mob database knows.</summary>
    public int? Class { get; init; }
    /// <summary>The w4 sprite token when it is neither a number nor a constant (mobdb_search_aegisname).</summary>
    public string? ViewName { get; init; }
    public int Xs { get; init; } = -1;
    public int Ys { get; init; } = -1;
    public string? WarpMap { get; init; }
    public int WarpX { get; init; }
    public int WarpY { get; init; }
    public bool TriggerOnHidden { get; init; }
    /// <summary>How it stands there at first: script(DISABLED), script(HIDDEN), script(CLOAKED), the same for warps.</summary>
    public NpcView State { get; init; } = NpcView.Enable;
    /// <summary>Shop items with the price as written (-1 means item_db's buy price).</summary>
    public IReadOnlyList<(int ItemId, int Price)> ShopItems { get; init; } = [];
    public bool Discount { get; init; }
    /// <summary>NPCTYPE_* of a shop: "shop", "cashshop" or "marketshop" (w2, lower case).</summary>
    public string ShopType { get; init; } = "shop";
    /// <summary>marketshop stock per ShopItems entry (-1 unlimited); empty for other shops.</summary>
    public IReadOnlyList<int> ShopQty { get; init; } = [];
    /// <summary>The script (a duplicate shares its source's).</summary>
    public ScriptCode? Code { get; init; }
    public bool HasOnTouchFirst { get; init; }
    public bool HasOnTouch { get; init; }
    public bool HasOnTouchNpc { get; init; }
    /// <summary>Whether its script can run: false for NPCs ScriptCheck disables (§6.5 dev mode).</summary>
    public bool Enabled { get; init; } = true;
    public IReadOnlyList<string> DisabledReasons { get; init; } = [];
}

public static class NpcPlacements
{
    /// <summary>JT_WARPNPC, JT_INVISIBLE (src/map/npc.hpp).</summary>
    public const int WarpClass = 45, InvisibleClass = 32767;
    /// <summary>script_config.ontouch_event_name / ontouch2_event_name (conf/script_athena.conf).</summary>
    public const string OnTouchFirstLabel = "OnTouch_", OnTouchLabel = "OnTouch", OnTouchNpcLabel = "OnTouchNPC";

    /// <summary>The map name of a floating NPC (w1 "-").</summary>
    public const string FloatingMap = "-";

    /// <summary>Every warp, shop and script NPC on a loaded map, and floating script NPCs; disabled ones are marked, not dropped.
    /// <paramref name="only"/> keeps the definitions of one file (@reloadnpcfile).</summary>
    public static List<NpcPlacement> Build(NpcLoadResult load, ScriptCheckReport report, Action<string>? log = null,
        Func<NpcDefinition, bool>? only = null)
    {
        log ??= _ => { };
        var env = load.Environment;
        var disabled = new Dictionary<(string File, int Line), DisabledNpc>();
        foreach (var d in report.Disabled) disabled[(d.File, d.Line)] = d;

        var list = new List<NpcPlacement>();
        foreach (var d in load.Parser.Definitions)
        {
            if (!d.Counted || (only is not null && !only(d))) continue;
            if (d.Kind is NpcKind.Function or NpcKind.Monster or NpcKind.Mapflag) continue;
            // a floating script NPC ("-" map) exists without a map: its events (OnInit, OnPCLoginEvent ...) run
            if (d.Map is null ? d.Effective is not (NpcKind.Script or NpcKind.Shop) : d.MapId < 0) continue;
            var src = d.Kind == NpcKind.Duplicate ? d.Source : null;
            if (d.Kind == NpcKind.Duplicate && src is null) continue;
            var p = d.Effective switch
            {
                NpcKind.Warp => Warp(d, src, log),
                NpcKind.Shop => Shop(d, src, env, log),
                NpcKind.Script => Script(d, src, env, log),
                _ => null,
            };
            if (p is null) continue;
            if (p.Kind == NpcPlacementKind.Script && disabled.TryGetValue((d.File, d.Line), out var dis))
                p = p with { Enabled = false, DisabledReasons = dis.Reasons };
            list.Add(p);
        }
        return list;
    }

    private static NpcPlacement Base(NpcDefinition d, NpcPlacementKind kind) => new()
    {
        Definition = d, Kind = kind, Map = d.Map ?? FloatingMap, X = d.X, Y = d.Y, Dir = d.Dir,
        Name = Encoding.Latin1.GetBytes(d.Name), ExName = d.ExName, State = StateOf(d.Kind == NpcKind.Duplicate ? d.Source ?? d : d),
    };

    /// <summary>The state in w2; without one, or with a word that rathena warns of, it is there for all.</summary>
    internal static NpcView StateOf(NpcDefinition d)
    {
        var open = d.W2.IndexOf('(');
        if (d.Kind is not (NpcKind.Script or NpcKind.Warp) || open < 0 || !d.W2.EndsWith(')')) return NpcView.Enable;
        return d.W2[(open + 1)..^1].ToUpperInvariant() switch
        {
            "DISABLED" => NpcView.Disable,
            "HIDDEN" => NpcView.HideOn,
            "CLOAKED" => NpcView.CloakOn,
            _ => NpcView.Enable,
        };
    }

    /// <summary>npc_parse_warp / the NPCTYPE_WARP part of npc_parse_duplicate.</summary>
    private static NpcPlacement? Warp(NpcDefinition d, NpcDefinition? src, Action<string> log)
    {
        var w = new Scan(d.W4);
        if (!w.Int(out var xs) || !w.Comma() || !w.Int(out var ys))
        {
            log($"npc_parse_warp: Invalid warp definition in file '{d.File}', line '{d.Line}'.");
            return null;
        }
        var target = src ?? d;
        var t = new Scan(target.W4);
        if (!t.Int(out _) || !t.Comma() || !t.Int(out _) || !t.Comma() || !t.Until(',', 15, out var toMap)
            || !t.Comma() || !t.Int(out var toX) || !t.Comma() || !t.Int(out var toY))
        {
            log($"npc_parse_warp: Invalid warp definition in file '{target.File}', line '{target.Line}'.");
            return null;
        }
        return Base(d, NpcPlacementKind.Warp) with
        {
            Class = WarpClass, Xs = (short)xs, Ys = (short)ys, WarpMap = toMap, WarpX = (short)toX, WarpY = (short)toY,
            TriggerOnHidden = target.Type.StartsWith("warp2", StringComparison.OrdinalIgnoreCase),
        };
    }

    /// <summary>npc_parse_shop for NPCTYPE_SHOP, CASHSHOP and MARKETSHOP (a duplicate takes its source's items and discount).</summary>
    private static NpcPlacement? Shop(NpcDefinition d, NpcDefinition? src, ScriptEnvironment env, Action<string> log)
    {
        var target = src ?? d;
        var type = target.Type.ToLowerInvariant();
        if (type is not ("shop" or "cashshop" or "marketshop")) return null; // itemshop, pointshop: not placed yet
        var market = type == "marketshop";
        var w4 = target.W4;
        var comma = w4.IndexOf(',');
        if (comma < 0) return null;
        var p = w4[comma..];
        bool discount;
        var first = new Scan(p);
        if (market)
            discount = false; // MARKETSHOP: is_discount = 0, the items start at the first comma (CASHSHOP takes the default branch)
        else if (first.Comma() && first.UntilAny(",:", 31, out var pointStr) && first.Char(':') && first.Int(out _))
            discount = true;
        else
        {
            first = new Scan(p);
            first.Comma();
            first.UntilAny(",:", 31, out pointStr);
            if (pointStr.Equals("yes", StringComparison.OrdinalIgnoreCase)) discount = true;
            else if (pointStr.Equals("no", StringComparison.OrdinalIgnoreCase)) discount = false;
            else
            {
                log($"npc_parse_shop: unknown discount setting {pointStr}");
                return null;
            }
            var next = p.IndexOf(',', 1);
            p = next < 0 ? "" : p[next..];
        }
        var items = new List<(int, int)>();
        var qtys = new List<int>();
        while (p.Length > 0)
        {
            var s = new Scan(p);
            var qty = -1;
            if (!s.Comma() || !s.UInt(out var nameid) || !s.Char(':') || !s.Int(out var value) || (market && (!s.Char(':') || !s.Int(out qty))))
            {
                log(market
                    ? $"npc_parse_shop: (MARKETSHOP) Invalid item definition in file '{target.File}', line '{target.Line}'. Ignoring the rest of the line..."
                    : $"npc_parse_shop: Invalid item definition in file '{target.File}', line '{target.Line}'. Ignoring the rest of the line...");
                break;
            }
            items.Add(((int)nameid, value));
            qtys.Add(qty < -1 ? -1 : qty); // stocked with invalid value: changed to unlimited
            var next = p.IndexOf(',', 1);
            p = next < 0 ? "" : p[next..];
        }
        if (items.Count == 0)
        {
            log($"npc_parse_shop: Ignoring empty shop in file '{target.File}', line '{target.Line}'.");
            return null;
        }
        var (cls, view) = ParseView(d.W4, env, d, log);
        if (d.Map is null) (cls, view) = (-1, null); // m == -1 ? JT_FAKENPC : npc_parseview (npc.cpp:4209)
        return Base(d, NpcPlacementKind.Shop) with { Class = cls, ViewName = view, ShopItems = items, Discount = discount, ShopType = type, ShopQty = market ? qtys : [] };
    }

    /// <summary>npc_parse_script / the NPCTYPE_SCRIPT part of npc_parse_duplicate.</summary>
    private static NpcPlacement Script(NpcDefinition d, NpcDefinition? src, ScriptEnvironment env, Action<string> log)
    {
        int xs = -1, ys = -1;
        var s = new Scan(d.W4);
        if (s.SkipUntil(',') && s.Comma() && s.Int(out var a) && s.Comma() && s.Int(out var b))
        {
            // OnTouch area defined
            xs = (short)a;
            ys = (short)b;
        }
        var code = d.Script ?? src?.Script;
        var (cls, view) = ParseView(d.W4, env, d, log);
        return Base(d, NpcPlacementKind.Script) with
        {
            Class = cls, ViewName = view, Xs = xs, Ys = ys, Code = code,
            HasOnTouchFirst = code?.FindLabel(OnTouchFirstLabel) is not null,
            HasOnTouch = code?.FindLabel(OnTouchLabel) is not null,
            HasOnTouchNpc = code?.FindLabel(OnTouchNpcLabel) is not null,
        };
    }

    /// <summary>npc_parseview: a number, a constant, or (resolved later) a mob AegisName.</summary>
    public static (int? Class, string? ViewName) ParseView(string w4, ScriptEnvironment env, NpcDefinition d, Action<string> log)
    {
        var i = 0;
        while (i < w4.Length && !(char.IsWhiteSpace(w4[i]) || w4[i] == '/' || w4[i] == ',')) i++;
        var viewid = w4[..i];
        if (StrTol0(viewid, out var val)) return (val, null);
        if (env.TryGetConstant(Encoding.Latin1.GetBytes(viewid), out var c)) return ((int)c, null);
        return (null, viewid); // mobdb_search_aegisname, else JT_INVISIBLE with a warning
    }

    /// <summary>strtol(s, &amp;end, 0) consuming the whole string.</summary>
    private static bool StrTol0(string s, out int value)
    {
        value = 0;
        var t = s.TrimStart();
        if (t.Length == 0) return s.Length == 0; // "" -> 0 and *pid == '\0'
        var neg = false;
        var k = 0;
        if (t[0] is '+' or '-') { neg = t[0] == '-'; k++; }
        var radix = 10;
        if (k + 1 < t.Length && t[k] == '0' && t[k + 1] is 'x' or 'X') { radix = 16; k += 2; }
        else if (k < t.Length && t[k] == '0') radix = 8;
        if (k >= t.Length) return false;
        long acc = 0;
        for (; k < t.Length; k++)
        {
            var ch = char.ToLowerInvariant(t[k]);
            var dgt = ch is >= '0' and <= '9' ? ch - '0' : ch is >= 'a' and <= 'f' ? ch - 'a' + 10 : 99;
            if (dgt >= radix) return false;
            acc = Math.Min(acc * radix + dgt, (long)int.MaxValue + 1);
        }
        value = (int)Math.Clamp(neg ? -acc : acc, int.MinValue, int.MaxValue);
        return true;
    }

    /// <summary>A tiny sscanf for the w4 formats above.</summary>
    private ref struct Scan(string s)
    {
        private readonly string _s = s;
        private int _i;

        public bool Comma() => Char(',');

        public bool Char(char c)
        {
            if (_i < _s.Length && _s[_i] == c) { _i++; return true; }
            return false;
        }

        /// <summary>%d: optional spaces and sign, at least one digit.</summary>
        public bool Int(out int value)
        {
            value = 0;
            var j = _i;
            while (j < _s.Length && char.IsWhiteSpace(_s[j])) j++;
            var neg = false;
            if (j < _s.Length && _s[j] is '+' or '-') { neg = _s[j] == '-'; j++; }
            var start = j;
            long acc = 0;
            while (j < _s.Length && char.IsAsciiDigit(_s[j])) { acc = Math.Min(acc * 10 + (_s[j] - '0'), (long)int.MaxValue + 1); j++; }
            if (j == start) return false;
            value = (int)Math.Clamp(neg ? -acc : acc, int.MinValue, int.MaxValue);
            _i = j;
            return true;
        }

        public bool UInt(out uint value)
        {
            if (!Int(out var v)) { value = 0; return false; }
            value = unchecked((uint)v);
            return true;
        }

        /// <summary>%N[^c]: one or more characters up to c (at most max).</summary>
        public bool Until(char c, int max, out string value) => UntilAny(c.ToString(), max, out value);

        public bool UntilAny(string stops, int max, out string value)
        {
            var j = _i;
            while (j < _s.Length && j - _i < max && stops.IndexOf(_s[j]) < 0) j++;
            value = _s[_i..j];
            if (j == _i) return false;
            _i = j;
            return true;
        }

        /// <summary>%*[^c]</summary>
        public bool SkipUntil(char c) => Until(c, int.MaxValue, out _);
    }
}
