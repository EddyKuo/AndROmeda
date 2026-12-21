// The char server's settings ro_server uses: conf/char_athena.conf and conf/inter_athena.conf with their imports
// (ro_server/data/import/conf/char_conf.txt and inter_conf.txt). Formats: char_config_read and
// char_config_split_startpoint / char_config_split_startitem (rathena src/char/char.cpp), inter_config_read.
// A missing key keeps the default below; an entry that cannot be read, or names a map or item that does not exist, is
// reported and left out, so a typing error cannot make a character that is unable to enter the game.
using System.Text.RegularExpressions;

namespace RoServer.Core.Data;

public sealed record StartPoint(string Map, short X, short Y);

/// <summary>EquipPos: the position it is worn at, 0 for the bag.</summary>
public sealed record StartItemSetting(int NameId, int Amount, int EquipPos);

public sealed class CharConf
{
    private const int MaxNameLength = 23; // NAME_LENGTH - 1

    public static readonly CharConf Default = new();

    /// <summary>start_point (renewal); one of them at random.</summary>
    public IReadOnlyList<StartPoint> StartPoints { get; init; } = [new("iz_int", 18, 26)];
    public IReadOnlyList<StartPoint> StartPointsDoram { get; init; } = [new("lasa_fild01", 48, 297)];
    public IReadOnlyList<StartItemSetting> StartItems { get; init; } = [new(1201, 1, 2), new(2301, 1, 16)];
    public IReadOnlyList<StartItemSetting> StartItemsDoram { get; init; } = [new(1681, 1, 2), new(2301, 1, 16)];
    public int StartZeny { get; init; }
    /// <summary>start_status_points of inter_athena.conf.</summary>
    public int StartStatusPoints { get; init; } = 48;
    /// <summary>char_name_min_length, in bytes: a Chinese character is three in UTF-8.</summary>
    public int NameMinLength { get; init; } = 4;
    /// <summary>char_del_delay: seconds between asking for a deletion and being able to delete.</summary>
    public int DeleteDelaySeconds { get; init; } = 86400;
    /// <summary>mail_return_days: an unread mail goes back to its sender; 0 never.</summary>
    public int MailReturnDays { get; init; } = 15;
    /// <summary>mail_delete_days: a returned mail is deleted; 0 never.</summary>
    public int MailDeleteDays { get; init; } = 15;
    /// <summary>party_share_level of inter_athena.conf: the widest level range that may share experience.</summary>
    public int PartyShareLevel { get; init; } = 15;

    private static readonly string[] CharFiles = ["conf/char_athena.conf", "conf/import/char_conf.txt"];
    private static readonly string[] InterFiles = ["conf/inter_athena.conf", "conf/import/inter_conf.txt"];

    /// <summary>mapExists / itemExists: what start points and start items may name; null accepts all.</summary>
    public static CharConf Load(RathenaPaths paths, Func<string, bool>? mapExists = null, Func<int, bool>? itemExists = null,
        Action<string>? warn = null)
    {
        var d = Default;
        int Number(string[] files, string key, int fallback, int min, int max)
        {
            if (Read(paths, files, key) is not { } text) return fallback;
            if (long.TryParse(text.Trim(), out var v) && v >= min && v <= max) return (int)v;
            warn?.Invoke($"{key}: '{text}' is not a number from {min} to {max}; using {fallback}");
            return fallback;
        }
        IReadOnlyList<T> Entries<T>(string key, IReadOnlyList<T> fallback, Func<string[], T?> parse) where T : class
        {
            if (Read(paths, CharFiles, key) is not { } text) return fallback;
            var list = new List<T>();
            foreach (var entry in text.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (parse(entry.Split(',', StringSplitOptions.TrimEntries)) is { } e) list.Add(e);
                else warn?.Invoke($"{key}: entry '{entry}' left out (bad format, or no such map or item)");
            }
            return list;
        }
        StartPoint? Point(string[] f) =>
            f.Length == 3 && f[0].Length > 0 && (mapExists?.Invoke(f[0]) ?? true)
            && short.TryParse(f[1], out var x) && short.TryParse(f[2], out var y) && x >= 0 && y >= 0 ? new(f[0], x, y) : null;
        StartItemSetting? Item(string[] f) =>
            f.Length == 3 && int.TryParse(f[0], out var id) && id > 0 && (itemExists?.Invoke(id) ?? true)
            && int.TryParse(f[1], out var n) && n is > 0 and <= 30000 && int.TryParse(f[2], out var pos) && pos >= 0 ? new(id, n, pos) : null;
        // a character has to start somewhere; having no items is a choice
        IReadOnlyList<StartPoint> Points(string key, IReadOnlyList<StartPoint> fallback) =>
            Entries(key, fallback, Point) is { Count: > 0 } points ? points : fallback;

        return new CharConf
        {
            StartPoints = Points("start_point", d.StartPoints),
            StartPointsDoram = Points("start_point_doram", d.StartPointsDoram),
            StartItems = Entries("start_items", d.StartItems, Item),
            StartItemsDoram = Entries("start_items_doram", d.StartItemsDoram, Item),
            StartZeny = Number(CharFiles, "start_zeny", d.StartZeny, 0, int.MaxValue),
            StartStatusPoints = Number(InterFiles, "start_status_points", d.StartStatusPoints, 0, short.MaxValue),
            NameMinLength = Number(CharFiles, "char_name_min_length", d.NameMinLength, 1, MaxNameLength),
            DeleteDelaySeconds = Number(CharFiles, "char_del_delay", d.DeleteDelaySeconds, 0, int.MaxValue),
            MailReturnDays = Number(CharFiles, "mail_return_days", d.MailReturnDays, 0, 36500),
            MailDeleteDays = Number(CharFiles, "mail_delete_days", d.MailDeleteDays, 0, 36500),
            PartyShareLevel = Number(InterFiles, "party_share_level", d.PartyShareLevel, 0, JobInfo.MaxLevel),
        };
    }

    /// <summary>
    /// A "key: value" setting of rathena conf files (the last one wins). Like config_read's sscanf("%[^:]: %[^\r\n]"):
    /// spaces after the colon are skipped, the rest of the line is the value.
    /// </summary>
    internal static string? Read(RathenaPaths paths, string[] files, string key)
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

/// <summary>Sizes rathena fixes when it is compiled (src/common/mmo.hpp), settings in conf/ro_server.json here.</summary>
public sealed record ServerLimits
{
    /// <summary>
    /// The largest storage that can be set. The item packets carry the slot as int16 index = slot + 1
    /// (rathena packets_struct.hpp NORMALITEM_INFO/EQUIPITEM_INFO "int16 index"), so slot 32766 is the last one
    /// the client can be told about. The whole list goes to the client each time the window opens.
    /// </summary>
    public const int StorageCap = short.MaxValue;

    /// <summary>MAX_STORAGE: kinds of items in the account storage.</summary>
    public int MaxStorage { get; init; } = 600;
    /// <summary>MAX_GUILD_STORAGE: the guild storage at the highest level of its guild skill.</summary>
    public int MaxGuildStorage { get; init; } = 600;
    /// <summary>MAX_FRIENDS.</summary>
    public int MaxFriends { get; init; } = 40;
    /// <summary>The highest number @exprate and @droprate take (ro_server's own commands).</summary>
    public int MaxRateCommand { get; init; } = 1000;
}
