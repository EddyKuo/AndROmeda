// conf/battle_athena.conf and its imports (conf/battle/*.conf, then
// conf/import/battle_conf.txt -> ro_server/data/import/conf/). Values are read
// like rathena's battle_set_value / config_switch (src/map/battle.cpp,
// src/common/strlib.cpp): yes/on/true = 1, no/off/false = 0, else a number.
// Conversions rathena applies after loading (battle.cpp:8966-8968) are done here.
namespace RoServer.Core.Data;

public sealed class BattleConfig
{
    // Concurrent: setbattleflag changes a value at run time while every map actor reads them.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _values = new(StringComparer.OrdinalIgnoreCase);

    public int this[string key] => _values.TryGetValue(key, out var v) ? v : throw new KeyNotFoundException($"battle config '{key}' not set");
    public int Get(string key, int fallback) => _values.GetValueOrDefault(key, fallback);
    public bool Has(string key) => _values.ContainsKey(key);

    /// <summary>
    /// battle_set_value for a setting the configuration set (setbattleflag): value is config_switch(text). False for a
    /// name this server does not know (rathena: not in battle_data). The min / max check of battle_data is left out.
    /// </summary>
    public bool Set(string key, string text)
    {
        if (!_values.ContainsKey(key)) return false;
        _values[key] = Switch(text);
        return true;
    }

    /// <summary>
    /// battle_data entries the conf files leave out or comment out, with their RENEWAL defaults (battle_set_defaults), so
    /// setbattleflag / @setbattleflag knows them as rathena does. Every other battle_data entry is in conf/battle/*.conf.
    /// </summary>
    // Ported from rathena src/map/battle.cpp:8274-8278, 8314-8318, 8356, 8390-8396, 8685-8689, 8896-8904 (commit 1c33058), GPL-3.0
    private static readonly (string Key, int Value)[] UnlistedDefaults =
    [
        ("traps_setting", 2), ("guild_skill_relog_type", 0), ("pet_hungry_friendly_decrease", 5),
        ("natural_heal_weight_rate", 70), ("open_box_weight_rate", 90), ("item_enabled_npc", 0),
        ("hom_delay_reset_vaporize", 0), ("hom_delay_reset_warp", 0), ("alchemist_summon_setting", 12),
    ];

    /// <summary>
    /// ro_server's own setting, not in rathena: the drops of db/map_drops.yml in percent (Items/MobRewards.cs). rathena has no
    /// rate for them (item_rate_* leaves them alone); 100 is rathena's behaviour, @droprate raises it with the others.
    /// </summary>
    public const string MapDropRate = "map_drop_rate";

    /// <summary>
    /// ro_server's own setting, not in rathena: the drops that worn items add (bAddMonsterDropItem, bAddMonsterIdDropItem,
    /// bAddClassDropItem and the item group forms) in percent. rathena takes the rate of the script as it is (mob.cpp:3273-3312);
    /// 100 is that, @droprate raises it with the others.
    /// </summary>
    public const string BonusDropRate = "bonus_drop_rate";

    /// <param name="own">Values of this one server (BattleConf in conf/ro_server.json); they win over the conf files.</param>
    public static BattleConfig Load(RathenaPaths paths, IReadOnlyDictionary<string, string>? own = null)
    {
        var c = new BattleConfig();
        c._values[MapDropRate] = c._values[BonusDropRate] = 100;
        foreach (var (key, value) in UnlistedDefaults) c._values[key] = value;
        c.Read(paths, "conf/battle_athena.conf", 0);
        foreach (var (key, value) in own ?? new Dictionary<string, string>())
            if (!c.Set(key, value)) Console.Error.WriteLine($"BattleConf: unknown setting '{key}'"); // as battle_set_value's warning
        // battle_adjust_conf (battle.cpp:8966): ASPD limits are stored as amotion.
        foreach (var key in new[] { "max_aspd", "max_third_aspd", "max_extended_aspd", "max_summoner_aspd" })
            if (c._values.TryGetValue(key, out var aspd)) c._values[key] = (2000 - aspd * 10) * 2;
        return c;
    }

    public static BattleConfig FromValues(IReadOnlyDictionary<string, int> values)
    {
        var c = new BattleConfig();
        foreach (var (k, v) in values) c._values[k] = v;
        return c;
    }

    private void Read(RathenaPaths paths, string path, int depth)
    {
        var file = paths.Resolve(path);
        if (depth > 10 || !File.Exists(file)) return;
        foreach (var raw in File.ReadLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            var comment = value.IndexOf("//", StringComparison.Ordinal);
            if (comment >= 0) value = value[..comment].Trim();
            if (key.Equals("import", StringComparison.OrdinalIgnoreCase)) { Read(paths, value, depth + 1); continue; }
            _values[key] = Switch(value);
        }
    }

    /// <summary>config_switch: yes/on/true/no/off/false, else the leading integer (atoi).</summary>
    public static int Switch(string s)
    {
        switch (s.ToLowerInvariant())
        {
            case "on" or "yes" or "true": return 1;
            case "off" or "no" or "false": return 0;
        }
        var i = 0;
        var neg = false;
        if (i < s.Length && (s[i] == '-' || s[i] == '+')) neg = s[i++] == '-';
        if (s.Length > i + 1 && s[i] == '0' && (s[i + 1] == 'x' || s[i + 1] == 'X'))
            return int.TryParse(s[(i + 2)..], System.Globalization.NumberStyles.HexNumber, null, out var h) ? (neg ? -h : h) : 0;
        long n = 0;
        while (i < s.Length && char.IsAsciiDigit(s[i])) n = n * 10 + (s[i++] - '0');
        return (int)(neg ? -n : n);
    }
}
