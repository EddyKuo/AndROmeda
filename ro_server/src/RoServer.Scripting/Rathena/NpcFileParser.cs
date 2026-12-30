// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/npc.cpp:5645-5821 npc_parsesrcfile
//   src/map/npc.cpp:3667-3750 npc_parsename
//   src/map/npc.cpp:3893-3960 npc_parse_warp (placement, destination, counting)
//   src/map/npc.cpp:4001-4215 npc_parse_shop (placement and the item list syntax)
//   src/map/npc.cpp:4310-4363 npc_skip_script
//   src/map/npc.cpp:4380-4460 npc_parse_script
//   src/map/npc.cpp:4520-4625 npc_parse_duplicate
//   src/map/npc.cpp:5156-5200 npc_parse_function
//   src/map/npc.cpp:5217-5260 npc_parse_mob (syntax and placement)
//   src/map/npc.cpp:5419      npc_parse_mapflag (the line only)
//   src/common/strlib.cpp:352-565 sv_parse_next, sv_parse (tab fields, no C escapes)
//   src/map/script.cpp:866-898 skip_space
//
// Differences on purpose:
// - Definitions become plain records (NpcDefinition); nothing is put on a map.
// - Item, mob and mapflag values are not checked against the item/mob databases
//   (the scripting module only sees the Game API); a shop counts when its item list
//   has the right syntax, a monster line when its syntax and placement are valid.
// - The OnTouch area, sprite and state suffix (script(...)) are read later, from w4 and w2 (NpcPlacements).
using System.Text;

namespace RoServer.Scripting.Rathena;

public enum NpcKind { Script, Function, Duplicate, Warp, Shop, Monster, Mapflag }

public sealed class NpcDefinition
{
    public required NpcKind Kind { get; init; }
    /// <summary>The w2 keyword in lower case: script, function, duplicate, warp, warp2, shop, cashshop, ..., boss_monster, mapflag.</summary>
    public required string Type { get; init; }
    public required string File { get; init; }
    public required int Line { get; init; }
    public required string W1 { get; init; }
    public required string W2 { get; init; }
    public required string W3 { get; init; }
    /// <summary>w4 up to the end of the first line.</summary>
    public required string W4 { get; init; }
    public string? Map { get; init; }
    public int MapId { get; init; } = -1;
    public int X { get; init; }
    public int Y { get; init; }
    public int Dir { get; init; }
    /// <summary>Display name (nd->name), Latin-1.</summary>
    public string Name { get; set; } = "";
    /// <summary>Unique name (nd->exname), Latin-1; duplicates are renamed as rAthena does.</summary>
    public string ExName { get; set; } = "";
    public ScriptCode? Script { get; set; }
    public string? ParseError { get; set; }
    public int ParseErrorLine { get; set; }
    /// <summary>For duplicate: the NPC it copies; Effective is that NPC's kind.</summary>
    public NpcDefinition? Source { get; init; }
    public NpcKind Effective => Source?.Effective ?? Kind;
    /// <summary>Whether rAthena counts it in "Done loading" (npc_warp/npc_shop/npc_script/npc_mob).</summary>
    public bool Counted { get; set; }
}

public sealed record NpcFileResult(string Path, int Definitions, int ScriptErrors, IReadOnlyList<string> Errors, bool Stopped);

public sealed class NpcFileParser(ScriptEnvironment env, MapCatalog maps)
{
    private const int NpcNameLength = 50;
    /// <summary>A parse function's nullptr that stops the file ("Skipping the rest of the file"), not the end of the buffer.</summary>
    private const int Stop = -2;
    private readonly ScriptParser _parser = new(env);
    private readonly Dictionary<string, NpcDefinition> _byExName = new(StringComparer.Ordinal); // npcname_db

    public List<NpcDefinition> Definitions { get; } = [];
    public List<NpcFileResult> Files { get; } = [];
    /// <summary>Lines skipped because the map is not loaded / unknown, by reason.</summary>
    public Dictionary<string, int> Skipped { get; } = new(StringComparer.Ordinal);

    public NpcDefinition? FindByExName(string exname) => _byExName.GetValueOrDefault(exname);

    /// <summary>npc_parsesrcfile.</summary>
    public NpcFileResult ParseFile(string fullPath, string displayPath)
    {
        var errors = new List<string>();
        var defs = 0;
        var scriptErrors = 0;
        var stopped = false;
        var content = System.IO.File.ReadAllBytes(fullPath);
        var src = new SourceText(displayPath, content);
        var buf = src.Bytes; // content + NUL
        var len = content.Length;
        void Err(int p, string msg) => errors.Add($"{displayPath}:{src.LineAt(p)}: {msg}");

        if (len >= 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF)
        {
            Err(0, "Detected unsupported UTF-8 BOM. Stopping");
            var bom = new NpcFileResult(displayPath, 0, 0, errors, true);
            Files.Add(bom);
            return bom;
        }

        // parse buffer
        for (var p = SkipSpace(buf, 0); p >= 0 && buf[p] != 0; p = SkipSpace(buf, p))
        {
            // w1<TAB>w2<TAB>w3<TAB>w4
            var pos = new long[9];
            var count = SvParse(buf, p, len, pos);
            string W(int a, int b) => pos[a] < 0 ? "" : CType.Latin1(buf.AsSpan(p + (int)pos[a], Math.Min((int)(pos[b] - pos[a]), 2047)));
            var w1 = W(2, 3);
            var w2 = W(4, 5);
            var w3 = W(6, 7);
            var w4 = pos[8] < 0 ? "" : CType.Latin1(buf.AsSpan(p + (int)pos[8], Math.Min((int)(pos[1] - pos[8]), 2047)));
            var line = src.LineAt(p);

            if (count < 3)
            {
                // Unknown syntax
                Err(p, $"npc_parsesrcfile: Unknown syntax. Stopping... w1={w1} w2={w2} w3={w3} w4={w4}");
                stopped = true;
                break;
            }

            // Whether w2 contains word "script"
            var hasScript = count > 3 && w2.StartsWith("script", StringComparison.OrdinalIgnoreCase);

            if (w1 != "-" && !w1.Equals("function", StringComparison.OrdinalIgnoreCase))
            {
                // check the data of w1 = <map name>,<x>,<y>,<facing>
                var sc = new Scan(w1);
                var count2 = sc.Str(15, out var mapname) ? 1 : 0;
                short x = 0, y = 0;
                if (count2 == 1 && sc.Lit(',') && sc.Short(6, out x)) count2++;
                if (count2 == 2 && sc.Lit(',') && sc.Short(6, out y)) count2++;
                if (count2 < 1)
                {
                    Err(p, "npc_parsesrcfile: Invalid script definition. Skipping line...");
                    if (hasScript && (p = SkipScript(buf, p, src, errors)) < 0) { stopped = true; break; }
                    p = NextLine(buf, p);
                    continue;
                }
                if (count2 < 3) x = y = 0; // If we were not able to parse any x and y coordinates(usually used by mapflags)

                string? skip = null;
                if (maps.IndexOf(mapname) == 0)
                {
                    Err(p, $"npc_parsesrcfile: Unknown map '{mapname}'. Skipping line...");
                    skip = "unknown map";
                }
                else if (maps.Find(mapname) is not { } md) skip = "map not loaded";
                else if (x < 0 || x >= md.Xs || y < 0 || y >= md.Ys)
                {
                    Err(p, $"npc_parsesrcfile: Unknown coordinates ('{x}', '{y}') for map '{mapname}'. Skipping line...");
                    skip = "coordinates out of map";
                }
                if (skip is not null)
                {
                    Skipped[skip] = Skipped.GetValueOrDefault(skip) + 1;
                    if (hasScript && (p = SkipScript(buf, p, src, errors)) < 0) { stopped = true; break; }
                    p = NextLine(buf, p);
                    continue;
                }
            }

            // parse the data according to w2
            var defsBefore = Definitions.Count;
            if (w2.StartsWith("warp", StringComparison.OrdinalIgnoreCase) && count > 3)
                p = ParseWarp(w1, w2, w3, w4, p, buf, line, displayPath, Err);
            else if (IsShop(w2) && count > 3)
                p = ParseShop(w1, w2, w3, w4, p, buf, line, displayPath, Err);
            else if (hasScript)
            {
                if (w1.Equals("function", StringComparison.OrdinalIgnoreCase))
                {
                    if (w2.Equals("script", StringComparison.OrdinalIgnoreCase))
                        p = ParseFunction(w1, w2, w3, w4, p, src, line, Err, errors, ref scriptErrors);
                    else
                    {
                        Err(p, "npc_parsesrcfile: Unable to parse, probably a missing or extra TAB. Skipping line...");
                        p = NextLine(buf, p);
                    }
                }
                else p = ParseScript(w1, w2, w3, w4, p, src, line, Err, errors, ref scriptErrors);
            }
            else if (w2.StartsWith("duplicate(", StringComparison.Ordinal) && count > 3)
                p = ParseDuplicate(w1, w2, w3, w4, p, buf, line, displayPath, Err);
            else if ((w2.Equals("monster", StringComparison.OrdinalIgnoreCase) || w2.Equals("boss_monster", StringComparison.OrdinalIgnoreCase)) && count > 3)
                p = ParseMob(w1, w2, w3, w4, p, buf, line, displayPath, Err);
            else if (w2.Equals("mapflag", StringComparison.OrdinalIgnoreCase) && count >= 3)
            {
                Add(new NpcDefinition { Kind = NpcKind.Mapflag, Type = "mapflag", File = displayPath, Line = line, W1 = w1, W2 = w2, W3 = w3.Trim(), W4 = w4.Trim(), Map = FirstField(w1) });
                p = NextLine(buf, p);
            }
            else
            {
                Err(p, $"npc_parsesrcfile: Unable to parse, probably a missing or extra TAB. Skipping line... w1={w1} w2={w2}");
                p = NextLine(buf, p);
            }
            defs += Definitions.Count - defsBefore;
            if (p == Stop) { stopped = true; break; }
            if (p < 0) break; // strchr found no more lines
        }

        var result = new NpcFileResult(displayPath, defs, scriptErrors, errors, stopped);
        Files.Add(result);
        return result;
    }

    /// <summary>
    /// The npcname_db part of npc_unloadfile (npc.cpp:6155-6179): every NPC of the file (path compared with strcasecmp)
    /// and its duplicates in other files (npc_unload_duplicates) are forgotten; the file leaves the file list
    /// (npc_delsrcfile). Returns the definitions removed. The file's mob spawn lines are dropped too but not returned:
    /// npc_remove_mob_spawns compares spawn_data.filepath with strcmp (npc.cpp:6210, 6228), and Core frees their
    /// monsters (Spawner.ReloadFile).
    /// </summary>
    public List<NpcDefinition> UnloadFile(string displayPath)
    {
        bool InFile(NpcDefinition d) => string.Equals(d.File, displayPath, StringComparison.OrdinalIgnoreCase);
        var removed = Definitions.Where(d => InFile(d) && d.Kind is not NpcKind.Monster).ToList();
        var gone = new HashSet<NpcDefinition>(removed, ReferenceEqualityComparer.Instance);
        removed.AddRange(Definitions.Where(d => !gone.Contains(d) && d.Source is { } s && gone.Contains(s)));
        gone.UnionWith(removed);
        Definitions.RemoveAll(d => gone.Contains(d) || (d.Kind is NpcKind.Monster && string.Equals(d.File, displayPath, StringComparison.Ordinal)));
        foreach (var d in removed)
            if (_byExName.TryGetValue(d.ExName, out var cur) && ReferenceEquals(cur, d)) _byExName.Remove(d.ExName);
        Files.RemoveAll(f => string.Equals(f.Path, displayPath, StringComparison.OrdinalIgnoreCase));
        return removed;
    }

    private void Add(NpcDefinition d) => Definitions.Add(d);

    private static string FirstField(string w1)
    {
        var c = w1.IndexOf(',');
        return MapCatalog.NormalizeName(c >= 0 ? w1[..c] : w1);
    }

    private static bool IsShop(string w2) =>
        w2.Equals("shop", StringComparison.OrdinalIgnoreCase) || w2.Equals("cashshop", StringComparison.OrdinalIgnoreCase) ||
        w2.Equals("itemshop", StringComparison.OrdinalIgnoreCase) || w2.Equals("pointshop", StringComparison.OrdinalIgnoreCase) ||
        w2.Equals("marketshop", StringComparison.OrdinalIgnoreCase);

    private int MapId(string? map) => map is null ? -1 : maps.Find(map)?.Id ?? -1;

    // ------------------------------------------------------------------ script, function, duplicate

    /// <summary>npc_parse_script.</summary>
    private int ParseScript(string w1, string w2, string w3, string w4, int start, SourceText src, int line, Action<int, string> err, List<string> errors, ref int scriptErrors)
    {
        var buf = src.Bytes;
        short x = 0, y = 0, dir = 0;
        string? mapname = null;
        if (w1 != "-")
        {
            // npc in a map
            if (!ScanPlacement(w1, out mapname, out x, out y, out dir))
            {
                err(start, "npc_parse_script: Invalid placement format for a script. Skipping the rest of file...");
                return Stop;
            }
        }

        var scriptStart = IndexOf(buf, start, ",{"u8);
        var end = Array.IndexOf(buf, (byte)'\n', start);
        if (!w4.Contains(",{", StringComparison.Ordinal) || scriptStart < 0 || (end >= 0 && scriptStart > end))
        {
            err(start, "npc_parse_script: Missing left curly ',{'. Skipping the rest of the file.");
            return Stop;
        }
        ++scriptStart;

        var skipEnd = SkipScript(buf, scriptStart, src, errors);
        if (skipEnd < 0) return Stop; // (simple) parse error, don't continue

        var d = new NpcDefinition
        {
            Kind = NpcKind.Script, Type = "script", File = src.Path, Line = line, W1 = w1, W2 = w2, W3 = w3, W4 = FirstLine(w4),
            Map = mapname is null ? null : MapCatalog.NormalizeName(mapname), MapId = MapId(mapname), X = x, Y = y, Dir = dir,
        };
        var r = _parser.Parse(src, scriptStart, ParseOptions.UseLabelDb);
        foreach (var w in r.Warnings) errors.Add($"{src.Path}:{line}: script warning: {w}");
        d.Script = r.Code;
        if (r.Error is not null)
        {
            d.ParseError = r.Error.Message;
            d.ParseErrorLine = r.Error.SourceLine;
            errors.Add($"{src.Path}:{r.Error.SourceLine}: script error: {r.Error.Message}: {r.Error.LineText}");
            scriptErrors++;
        }
        ParseName(d, w3, err, start);
        d.Counted = true; // ++npc_script
        Add(d);
        _byExName[d.ExName] = d;
        return skipEnd;
    }

    /// <summary>npc_parse_function.</summary>
    private int ParseFunction(string w1, string w2, string w3, string w4, int start, SourceText src, int line, Action<int, string> err, List<string> errors, ref int scriptErrors)
    {
        var buf = src.Bytes;
        var scriptStart = IndexOf(buf, start, "\t{"u8);
        var end = Array.IndexOf(buf, (byte)'\n', start);
        if (w4.Length == 0 || w4[0] != '{' || scriptStart < 0 || (end >= 0 && scriptStart > end))
        {
            err(start, "npc_parse_function: Missing left curly '%TAB%{'. Skipping the rest of the file.");
            return Stop;
        }
        ++scriptStart;

        var skipEnd = SkipScript(buf, scriptStart, src, errors);
        if (skipEnd < 0) return Stop;

        var d = new NpcDefinition { Kind = NpcKind.Function, Type = "function", File = src.Path, Line = line, W1 = w1, W2 = w2, W3 = w3, W4 = FirstLine(w4), Name = w3, ExName = w3 };
        var r = _parser.Parse(src, scriptStart, ParseOptions.ReturnEmptyScript);
        foreach (var w in r.Warnings) errors.Add($"{src.Path}:{line}: function warning: {w}");
        Add(d);
        if (r.Error is not null || r.Code is null)
        {
            // parse error, continue
            d.ParseError = r.Error?.Message ?? "empty";
            d.ParseErrorLine = r.Error?.SourceLine ?? line;
            errors.Add($"{src.Path}:{d.ParseErrorLine}: function error: {d.ParseError}: {r.Error?.LineText}");
            scriptErrors++;
            return skipEnd;
        }
        d.Script = r.Code;
        env.UserFunctions[w3] = r.Code; // overwriting is allowed
        return skipEnd;
    }

    /// <summary>npc_parse_duplicate.</summary>
    private int ParseDuplicate(string w1, string w2, string w3, string w4, int start, byte[] buf, int line, string file, Action<int, string> err)
    {
        var end = NextLine(buf, start);
        var length = w2.Length;
        // get the npc being duplicated
        if (w2[length - 1] != ')' || length <= 11 || length - 11 >= 128)
        {
            err(start, $"npc_parse_script: bad duplicate name : {w2}");
            return end;
        }
        var srcname = w2.Substring(10, length - 11);
        if (!_byExName.TryGetValue(srcname, out var dnd))
        {
            err(start, $"npc_parse_script: original npc not found for duplicate : {srcname}");
            return end;
        }
        var type = dnd.Effective;

        short x = 0, y = 0, dir = 0;
        string? mapname = null;
        if ((type is NpcKind.Shop or NpcKind.Script) && w1 == "-") { }
        else if (!ScanPlacement(w1, out mapname, out x, out y, out dir))
        {
            err(start, "npc_parse_duplicate: Invalid placement format for duplicate. Skipping line...");
            return end;
        }

        if (type == NpcKind.Warp)
        {
            var sc = new Scan(w4);
            if (!(sc.Short(6, out _) && sc.Lit(',') && sc.Short(6, out _)))
            {
                err(start, "npc_parse_duplicate: Invalid span format for duplicate warp. Skipping line...");
                return end;
            }
        }

        var d = new NpcDefinition
        {
            Kind = NpcKind.Duplicate, Type = "duplicate", File = file, Line = line, W1 = w1, W2 = w2, W3 = w3, W4 = FirstLine(w4),
            Map = mapname is null ? null : MapCatalog.NormalizeName(mapname), MapId = MapId(mapname), X = x, Y = y, Dir = dir, Source = dnd,
            Script = dnd.Script,
        };
        ParseName(d, w3, err, start);
        d.Counted = true; // ++npc_script / ++npc_shop / ++npc_warp
        Add(d);
        _byExName[d.ExName] = d;
        return end;
    }

    // ------------------------------------------------------------------ warp, shop, monster

    /// <summary>npc_parse_warp.</summary>
    private int ParseWarp(string w1, string w2, string w3, string w4, int start, byte[] buf, int line, string file, Action<int, string> err)
    {
        // w1=<from map name>,<fromX>,<fromY>,<facing>; w4=<spanx>,<spany>,<to map name>,<toX>,<toY>
        var a = new Scan(w1);
        var b = new Scan(w4);
        if (!(a.Str(15, out var mapname) && a.Lit(',') && a.Short(6, out var x) && a.Lit(',') && a.Short(6, out var y)) ||
            !(b.Short(6, out _) && b.Lit(',') && b.Short(6, out _) && b.Lit(',') && b.Str(15, out var toMap) && b.Lit(',') && b.Short(6, out _) && b.Lit(',') && b.Short(6, out _)))
        {
            err(start, $"npc_parse_warp: Invalid warp definition. w1={w1} w4={w4}");
            return NextLine(buf, start);
        }
        if (maps.IndexOf(toMap) == 0)
        {
            err(start, $"npc_parse_warp: Unknown destination map : {toMap}");
            return NextLine(buf, start);
        }
        var type = w2.StartsWith("warp2", StringComparison.OrdinalIgnoreCase) ? "warp2" : "warp";
        var d = new NpcDefinition
        {
            Kind = NpcKind.Warp, Type = type, File = file, Line = line, W1 = w1, W2 = w2, W3 = w3, W4 = w4,
            Map = MapCatalog.NormalizeName(mapname), MapId = MapId(mapname), X = x, Y = y,
        };
        ParseName(d, w3, err, start);
        d.Counted = true; // npc_warp++
        Add(d);
        _byExName[d.ExName] = d;
        return NextLine(buf, start);
    }

    /// <summary>npc_parse_shop: placement and the syntax of the item list.</summary>
    private int ParseShop(string w1, string w2, string w3, string w4, int start, byte[] buf, int line, string file, Action<int, string> err)
    {
        short x = 0, y = 0, dir = 0;
        string? mapname = null;
        if (w1 != "-")
        {
            if (!ScanPlacement(w1, out mapname, out x, out y, out dir) || !w4.Contains(','))
            {
                err(start, "npc_parse_shop: Invalid shop definition.");
                return NextLine(buf, start);
            }
        }
        var type = w2.ToLowerInvariant();
        var p = w4.IndexOf(',');
        if (p < 0)
        {
            err(start, "npc_parse_shop: Invalid shop definition.");
            return NextLine(buf, start);
        }
        var rest = w4[p..];
        string? Next(string r)
        {
            var n = r.IndexOf(',', 1); // strchr(p+1, ',')
            return n >= 0 ? r[n..] : null;
        }
        switch (type)
        {
            case "itemshop":
                {
                    var sc = new Scan(rest);
                    if (!(sc.Lit(',') && sc.UInt(11, out _)))
                    {
                        err(start, "npc_parse_shop: Invalid item cost definition. Ignoring the rest of the line...");
                        return NextLine(buf, start);
                    }
                    rest = Next(rest)!;
                    break;
                }
            case "pointshop":
                {
                    var sc = new Scan(rest);
                    if (!(sc.Lit(',') && sc.StrUntil(31, ",:", out var pointStr)))
                    {
                        err(start, "npc_parse_shop: Invalid item cost definition. Ignoring the rest of the line...");
                        return NextLine(buf, start);
                    }
                    if (pointStr[0] is '$' or '.' or '\'' || pointStr[^1] == '$')
                    {
                        err(start, "npc_parse_shop: Invalid item cost variable type. Ignoring the rest of the line...");
                        return NextLine(buf, start);
                    }
                    rest = Next(rest)!;
                    break;
                }
            case "marketshop":
                break;
            default:
                {
                    var sc = new Scan(rest);
                    var pointStr = "";
                    if (sc.Lit(',') && sc.StrUntil(31, ",:", out pointStr) && sc.Lit(':') && sc.Int(11, out _)) { } // is_discount = 1
                    else if (pointStr.Equals("yes", StringComparison.OrdinalIgnoreCase) || pointStr.Equals("no", StringComparison.OrdinalIgnoreCase))
                        rest = Next(rest)!;
                    else
                    {
                        err(start, $"npc_parse_shop: unknown discount setting {pointStr}");
                        return NextLine(buf, start);
                    }
                    break;
                }
        }
        // ,<item id>:<price>{:<stock>}
        var items = 0;
        var market = type == "marketshop";
        for (var r = rest; r is not null; r = Next(r))
        {
            var sc = new Scan(r);
            var ok = sc.Lit(',') && sc.UInt(11, out _) && sc.Lit(':') && sc.Int(11, out _) && (!market || (sc.Lit(':') && sc.Int(11, out _)));
            if (!ok)
            {
                err(start, "npc_parse_shop: Invalid item definition. Ignoring the rest of the line...");
                break;
            }
            items++; // the item id is not checked against item_db
        }
        if (items == 0)
        {
            err(start, "npc_parse_shop: Ignoring empty shop.");
            return NextLine(buf, start);
        }
        var d = new NpcDefinition
        {
            Kind = NpcKind.Shop, Type = type, File = file, Line = line, W1 = w1, W2 = w2, W3 = w3, W4 = w4,
            Map = mapname is null ? null : MapCatalog.NormalizeName(mapname), MapId = MapId(mapname), X = x, Y = y, Dir = dir,
        };
        ParseName(d, w3, err, start);
        d.Counted = true; // ++npc_shop
        Add(d);
        _byExName[d.ExName] = d;
        return NextLine(buf, start);
    }

    /// <summary>npc_parse_mob: syntax and placement (the mob id is not checked).</summary>
    private int ParseMob(string w1, string w2, string w3, string w4, int start, byte[] buf, int line, string file, Action<int, string> err)
    {
        // w1=<map name>{,<x>,<y>{,<xs>,<ys>}}  w3=<mob name>{,<mob level>}  w4=<mob id>,<amount>{,...}
        var a = new Scan(w1);
        var ok1 = a.Str(15, out var mapname);
        short x = 0, y = 0;
        if (ok1 && a.Lit(',') && a.Short(6, out x) && a.Lit(',')) a.Short(6, out y);
        var ok3 = new Scan(w3).Str(23, out _);
        var c = new Scan(w4);
        var ok4 = c.Str(23, out _) && c.Lit(',') && c.Int(11, out _);
        if (!ok1 || !ok3 || !ok4)
        {
            err(start, $"npc_parse_mob: Invalid mob definition. w1={w1} w3={w3} w4={w4}");
            return NextLine(buf, start);
        }
        if (maps.IndexOf(mapname) == 0)
        {
            err(start, $"npc_parse_mob: Unknown map '{mapname}'.");
            return NextLine(buf, start);
        }
        if (maps.Find(mapname) is not { } md) return NextLine(buf, start); // Not loaded on this map-server instance.
        if (x < 0 || x >= md.Xs || y < 0 || y >= md.Ys)
        {
            err(start, $"npc_parse_mob: Spawn coordinates out of range: {mapname} ({x},{y})");
            return NextLine(buf, start);
        }
        var d = new NpcDefinition
        {
            Kind = NpcKind.Monster, Type = w2.ToLowerInvariant(), File = file, Line = line, W1 = w1, W2 = w2, W3 = w3, W4 = w4,
            Map = md.Name, MapId = md.Id, X = x, Y = y, Name = w3,
        };
        d.Counted = true; // npc_mob++ (rAthena also rejects unknown mob ids, not checked here)
        Add(d);
        return NextLine(buf, start);
    }

    // ------------------------------------------------------------------ names

    /// <summary>npc_parsename.</summary>
    private void ParseName(NpcDefinition nd, string name, Action<int, string> err, int start)
    {
        var p = name.IndexOf("::", StringComparison.Ordinal);
        if (p >= 0)
        {
            // <Display name>::<Unique name>
            nd.Name = p > NpcNameLength ? name[..NpcNameLength] : name[..p];
            nd.ExName = Cut(name[(p + 2)..]);
        }
        else
        {
            nd.Name = Cut(name);
            nd.ExName = Cut(name);
        }

        if (nd.ExName.Length == 0 || nd.ExName.Contains("::", StringComparison.Ordinal))
        {
            // invalid
            var newname = Cut($"0_{nd.MapId}_{nd.X}_{nd.Y}");
            err(start, $"npc_parsename: Invalid unique name. Renaming '{nd.ExName}' to '{newname}'.");
            nd.ExName = newname;
        }

        if (_byExName.ContainsKey(nd.ExName))
        {
            // duplicate unique name, generate new one
            string newname;
            var i = 0;
            do
            {
                ++i;
                newname = Cut($"{i}_{nd.MapId}_{nd.X}_{nd.Y}");
            } while (_byExName.ContainsKey(newname));
            err(start, $"npc_parsename: Duplicate unique name. Renaming '{nd.ExName}' to '{newname}'.");
            nd.ExName = newname;
        }

        static string Cut(string s)
        {
            var nul = s.IndexOf('\0');
            if (nul >= 0) s = s[..nul];
            return s.Length > NpcNameLength ? s[..NpcNameLength] : s;
        }
    }

    // ------------------------------------------------------------------ text helpers

    /// <summary>"%15[^,],%6hd,%6hd,%4hd" == 4.</summary>
    private static bool ScanPlacement(string w1, out string map, out short x, out short y, out short dir)
    {
        var s = new Scan(w1);
        x = y = dir = 0;
        return s.Str(15, out map) && s.Lit(',') && s.Short(6, out x) && s.Lit(',') && s.Short(6, out y) && s.Lit(',') && s.Short(4, out dir);
    }

    private static string FirstLine(string s)
    {
        var n = s.IndexOfAny(['\r', '\n']);
        return n >= 0 ? s[..n] : s;
    }

    private static int IndexOf(byte[] buf, int start, ReadOnlySpan<byte> what)
    {
        var end = Array.IndexOf(buf, (byte)0, start);
        var i = buf.AsSpan(start, (end < 0 ? buf.Length : end) - start).IndexOf(what);
        return i < 0 ? -1 : start + i;
    }

    /// <summary>strchr(p, '\n'): the newline, or -1 (nullptr) at the end of the buffer.</summary>
    private static int NextLine(byte[] buf, int p)
    {
        if (p < 0) return -1;
        for (; buf[p] != 0; p++)
            if (buf[p] == '\n') return p;
        return -1;
    }

    /// <summary>skip_space (script.cpp:866): white space, // and /* */ comments.</summary>
    public static int SkipSpace(byte[] b, int p)
    {
        if (p < 0) return -1;
        for (; ; )
        {
            while (CType.IsSpace(b[p])) ++p;
            if (b[p] == '/' && b[p + 1] == '/')
            {
                // line comment
                while (b[p] != 0 && b[p] != '\n') ++p;
            }
            else if (b[p] == '/' && b[p + 1] == '*')
            {
                // block comment
                p += 2;
                for (; ; )
                {
                    if (b[p] == 0) return p;
                    if (b[p] == '*' && b[p + 1] == '/')
                    {
                        p += 2;
                        break;
                    }
                    ++p;
                }
            }
            else break;
        }
        return p;
    }

    /// <summary>npc_skip_script: the position after the closing '}', or -1.</summary>
    private static int SkipScript(byte[] buf, int start, SourceText src, List<string> errors)
    {
        if (start < 0) return -1;
        var p = Array.IndexOf(buf, (byte)'{', start);
        var nul = Array.IndexOf(buf, (byte)0, start);
        if (p < 0 || (nul >= 0 && p > nul))
        {
            errors.Add($"{src.Path}:{src.LineAt(start)}: npc_skip_script: Missing left curly");
            return -1;
        }
        for (var curly = 1; curly > 0;)
        {
            p = SkipSpace(buf, p + 1);
            if (buf[p] == '}') --curly;
            else if (buf[p] == '{') ++curly;
            else if (buf[p] == '"')
            {
                for (++p; buf[p] != '"'; ++p)
                {
                    if (buf[p] == '\\' && buf[p - 1] <= 0x7e) ++p; // escape sequence (not part of a multibyte character)
                    else if (buf[p] == 0)
                    {
                        errors.Add($"{src.Path}:{src.LineAt(p)}: Unexpected end of string.");
                        return -1;
                    }
                    else if (buf[p] == '\n')
                    {
                        errors.Add($"{src.Path}:{src.LineAt(p)}: Unexpected newline at string.");
                        return -1;
                    }
                }
            }
            else if (buf[p] == 0)
            {
                errors.Add($"{src.Path}:{src.LineAt(p)}: Missing {curly} right curlys.");
                return -1;
            }
        }
        return p + 1;
    }

    /// <summary>
    /// sv_parse(p, len, 0, '\t', pos, 9, SV_TERMINATE_LF|SV_TERMINATE_CRLF): positions relative to
    /// <paramref name="p"/>; pos[1] is the end of the line, pos[2k..2k+1] field k (up to 3, pos[8] the start of the 4th).
    /// </summary>
    private static int SvParse(byte[] buf, int p, int len, long[] pos)
    {
        Array.Fill(pos, -1);
        var n = len - p;
        pos[0] = 0;
        var count = 0;
        var off = 0;
        var done = false;
        while (!done)
        {
            ++count;
            var i = off;
            var fieldStart = i;
            while (!(i >= n || buf[p + i] == '\t' || buf[p + i] == '\n' || (i + 1 < n && buf[p + i] == '\r' && buf[p + i + 1] == '\n'))) ++i;
            var fieldEnd = i;
            if (i >= n) done = true;
            else if (buf[p + i] == '\t') ++i;
            else done = true; // terminator (not consumed)
            if (i >= n) done = true;
            off = i;
            if (9 > count * 2) pos[count * 2] = fieldStart;
            if (9 > count * 2 + 1) pos[count * 2 + 1] = fieldEnd;
        }
        pos[1] = off;
        return count;
    }

    /// <summary>A tiny sscanf for the npc.cpp formats (%Ns, %N[^...], %Nhd, %Nd, %Nu and literals).</summary>
    private ref struct Scan(string s)
    {
        private readonly string _s = s;
        private int _i;

        private void Ws()
        {
            while (_i < _s.Length && CType.IsSpace((byte)_s[_i])) _i++;
        }

        public bool Lit(char c)
        {
            if (_i < _s.Length && _s[_i] == c) { _i++; return true; }
            return false;
        }

        /// <summary>%N[^,]</summary>
        public bool Str(int width, out string value) => StrUntil(width, ",", out value);

        public bool StrUntil(int width, string stop, out string value)
        {
            var st = _i;
            while (_i < _s.Length && _i - st < width && stop.IndexOf(_s[_i]) < 0) _i++;
            value = _s[st.._i];
            return _i > st;
        }

        private bool Number(int width, out long value)
        {
            Ws();
            var st = _i;
            var neg = false;
            if (_i < _s.Length && _i - st < width && (_s[_i] == '-' || _s[_i] == '+')) { neg = _s[_i] == '-'; _i++; }
            var ds = _i;
            long v = 0;
            while (_i < _s.Length && _i - st < width && char.IsAsciiDigit(_s[_i])) { v = unchecked(v * 10 + (_s[_i] - '0')); _i++; }
            value = neg ? -v : v;
            return _i > ds;
        }

        public bool Short(int width, out short value)
        {
            var ok = Number(width, out var v);
            value = unchecked((short)v);
            return ok;
        }

        public bool Int(int width, out int value)
        {
            var ok = Number(width, out var v);
            value = unchecked((int)v);
            return ok;
        }

        public bool UInt(int width, out uint value)
        {
            var ok = Number(width, out var v);
            value = unchecked((uint)v);
            return ok;
        }
    }
}
