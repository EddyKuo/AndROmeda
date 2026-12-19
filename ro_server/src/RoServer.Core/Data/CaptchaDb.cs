// db/captcha_db.yml (and its import), the images of the macro detector (Units/MacroDetector.cs). Ported from rathena
// src/map/pc.cpp:15976-16097 (pc_macro_read_captcha_db_loadbmp, CaptchaDatabase::parseBodyNode) and src/map/pc.hpp:131-186
// (CAPTCHA_* sizes, s_captcha_data) (commit 1c33058), GPL-3.0.
// Each entry is a 220x90 24-bit BMP of exactly CAPTCHA_BMP_SIZE bytes read from Filename (relative to the rAthena folder,
// as rAthena's fopen from its working directory), kept zlib-compressed (encode_zip = compress(), grfio.cpp:252-255), with
// its Answer and an optional Bonus script run on a right answer (default: Blessing and Increase AGI level 10 for 10 min).
// Images uploaded by /macro_register (pc_macro_captcha_register_upload, pc.cpp:15778-15812) are added at run time and
// not written to disk, as in rAthena ("TODO: write YAML and BMP file?").
// Inference: .NET's ZLibStream (zlib-ng) may compress to other bytes than rAthena's zlib; the client inflates either.
using System.IO.Compression;

namespace RoServer.Core.Data;

/// <summary>s_captcha_data: one image, compressed, with its answer and bonus script.</summary>
public sealed class CaptchaData
{
    public int Index { get; init; }
    /// <summary>image_data[0..image_size): the compressed image.</summary>
    public byte[] Image { get; set; } = [];
    /// <summary>captcha_answer (at most CAPTCHA_ANSWER_SIZE_MAX - 1 characters).</summary>
    public string Answer { get; set; } = "";
    /// <summary>bonus_script; null for none.</summary>
    public string? Bonus { get; set; }
}

public sealed class CaptchaDb
{
    /// <summary>pc.hpp:131-142.</summary>
    public const int AnswerSizeMin = 1, AnswerSizeMax = 16, BmpSize = 2 + 52 + 3 * 220 * 90, MaxChunkSize = 1024;

    /// <summary>parseBodyNode's default Bonus for a new entry (pc.cpp:16090-16091).</summary>
    public const string DefaultBonus = "specialeffect2 EF_BLESSING; sc_start SC_BLESSING,600000,10; specialeffect2 EF_INCAGILITY; sc_start SC_INCREASEAGI,600000,10;";

    public static CaptchaDb Empty => new();

    private readonly Lock _gate = new();
    private readonly SortedDictionary<int, CaptchaData> _byId = [];

    public bool IsEmpty { get { lock (_gate) return _byId.Count == 0; } }
    public int Count { get { lock (_gate) return _byId.Count; } }

    /// <summary>captcha_db.find.</summary>
    public CaptchaData? Find(int id) { lock (_gate) return _byId.GetValueOrDefault(id); }

    /// <summary>
    /// captcha_db.random(): rathena::util::umap_random over an std::unordered_map. Inference: ids in ascending order here,
    /// the map's own iteration order in rAthena; with one image (the usual case) both pick it.
    /// </summary>
    public CaptchaData? Random(IRandom rnd)
    {
        lock (_gate)
        {
            if (_byId.Count == 0) return null;
            return _byId.Values.ElementAt(rnd.Next(_byId.Count));
        }
    }

    /// <summary>pc_macro_captcha_register_upload (pc.cpp:15790-15805): the first free id below UINT16_MAX; -1 when none.</summary>
    public int Add(byte[] image, string answer, string? bonus)
    {
        lock (_gate)
        {
            int index;
            for (index = 0; index < ushort.MaxValue; index++)
                if (!_byId.ContainsKey(index)) break;
            if (index == ushort.MaxValue) return -1;
            _byId[index] = new CaptchaData { Index = index, Image = image, Answer = answer, Bonus = bonus };
            return index;
        }
    }

    public static CaptchaDb Load(RathenaPaths paths, Action<string>? warn = null)
    {
        warn ??= Console.Error.WriteLine;
        var db = new CaptchaDb();
        foreach (var node in RathenaYaml.Bodies(paths, "db/captcha_db.yml", "CAPTCHA_DB"))
        {
            if (!int.TryParse(RathenaYaml.Str(node, "Id"), out var index) || index is < 0 or > ushort.MaxValue) continue; // asUInt16
            var cd = db._byId.GetValueOrDefault(index);
            var exists = cd is not null;
            if (!exists)
            {
                if (!RathenaYaml.Has(node, "Filename") || !RathenaYaml.Has(node, "Answer")) continue; // nodesExist
                cd = new CaptchaData { Index = index };
            }
            if (RathenaYaml.Str(node, "Filename") is { } filename)
            {
                if (LoadBmp(paths.Resolve(filename), warn) is not { } image)
                {
                    warn($"captcha_db: Failed to parse BMP image, skipping... ({filename})");
                    continue;
                }
                cd!.Image = image;
            }
            if (RathenaYaml.Str(node, "Answer") is { } answer)
            {
                if (answer.Length < AnswerSizeMin || answer.Length > AnswerSizeMax)
                {
                    warn($"captcha_db: The captcha answer must be between 4~{AnswerSizeMax} characters, skipping... (id {index})");
                    continue;
                }
                cd!.Answer = answer.Length >= AnswerSizeMax ? answer[..(AnswerSizeMax - 1)] : answer; // safestrncpy into 16 bytes
            }
            if (RathenaYaml.Has(node, "Bonus"))
            {
                var bonus = RathenaYaml.Str(node, "Bonus");
                cd!.Bonus = bonus is null or "" or "~" or "null" or "Null" or "NULL" ? null : bonus; // val_is_null drops it
            }
            else if (!exists) cd!.Bonus = DefaultBonus;
            if (!exists) db._byId[index] = cd!;
        }
        return db;
    }

    /// <summary>pc_macro_read_captcha_db_loadbmp (pc.cpp:15980-16014): CAPTCHA_BMP_SIZE bytes starting with "BM", compressed.</summary>
    public static byte[]? LoadBmp(string file, Action<string> warn)
    {
        byte[] data;
        try
        {
            using var fs = File.OpenRead(file);
            data = new byte[BmpSize];
            if (fs.ReadAtLeast(data, BmpSize, throwOnEndOfStream: false) != BmpSize)
            {
                warn($"pc_macro_read_captcha_db_loadbmp: Failed to read data from \"{file}\"");
                return null;
            }
        }
        catch (IOException)
        {
            warn($"pc_macro_read_captcha_db_loadbmp: Failed to open file \"{file}\"");
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            warn($"pc_macro_read_captcha_db_loadbmp: Failed to open file \"{file}\"");
            return null;
        }
        if (data[0] != 'B' || data[1] != 'M')
        {
            warn($"pc_macro_read_captcha_db_loadbmp: Invalid BMP file header given at \"{file}\"");
            return null;
        }
        return Compress(data);
    }

    /// <summary>encode_zip: zlib compress() at its default level.</summary>
    public static byte[] Compress(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(data);
        return ms.ToArray();
    }
}
