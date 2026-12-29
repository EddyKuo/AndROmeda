// Settings from conf/ro_server.json (docs/2-dev/22-server/227-csharp-server-prd.md §4.4).
// Every field has a default, so the file only lists what differs.
using System.Text.Json;
using RoServer.Core.Data;

namespace RoServer.Bootstrap;

public sealed class ServerConfig
{
    public string BindIp { get; set; } = "127.0.0.1";
    /// <summary>The address the client is told to connect to for char and map.</summary>
    public string PublicIp { get; set; } = "127.0.0.1";
    public int LoginPort { get; set; } = 7900;
    public int CharPort { get; set; } = 7121;
    public int MapPort { get; set; } = 7122;
    public string ServerName { get; set; } = "ro_server";
    public string Database { get; set; } = "Host=127.0.0.1;Port=5440;Username=ro;Password=ro;Database=ro";
    /// <summary>rAthena checkout, read through the ro_server/rathena junction (F10).</summary>
    public string RathenaPath { get; set; } = "rathena";
    public string PacketLengths { get; set; } = "../protocol/packet_lengths_20260219.txt";
    public string StartMap { get; set; } = "prontera";
    public int StartX { get; set; } = 156;
    public int StartY { get; set; } = 191;
    public int PasswordIterations { get; set; } = 600_000;
    public int AutosaveSeconds { get; set; } = 60;
    /// <summary>
    /// Character slots of an account, 1..255 (the packets carry one byte). The default is rathena's MAX_CHARS for this
    /// PACKETVER (src/common/mmo.hpp:66-73); the client shows 15 a page. Lowering it hides no character that exists.
    /// </summary>
    public int MaxCharacters { get => _maxCharacters; set => _maxCharacters = Math.Clamp(value, 1, byte.MaxValue); }
    private int _maxCharacters = 15;
    /// <summary>
    /// Kinds of items in the account storage, 1..32767 (rathena MAX_STORAGE, 600; ServerLimits.StorageCap). Lowered, the items that are already
    /// there stay and can be taken out.
    /// </summary>
    public int MaxStorage { get => _maxStorage; set => _maxStorage = Math.Clamp(value, 1, ServerLimits.StorageCap); }
    private int _maxStorage = 600;
    /// <summary>The guild storage at skill level 5, 100..3000 (rathena MAX_GUILD_STORAGE, 600); each level gives a fifth of what is above 100.</summary>
    public int MaxGuildStorage { get => _maxGuildStorage; set => _maxGuildStorage = Math.Clamp(value, 100, ServerLimits.StorageCap); }
    private int _maxGuildStorage = 600;
    /// <summary>Friends of a character, 1..200 (rathena MAX_FRIENDS, 40). Lowered, nobody is removed.</summary>
    public int MaxFriends { get => _maxFriends; set => _maxFriends = Math.Clamp(value, 1, 200); }
    private int _maxFriends = 40;
    /// <summary>The highest number @exprate and @droprate take, 1..100000.</summary>
    public int MaxRateCommand { get => _maxRateCommand; set => _maxRateCommand = Math.Clamp(value, 1, 100_000); }
    private int _maxRateCommand = 1000;

    /// <summary>
    /// Battle settings (rathena conf/battle/*.conf) of this server alone, over the conf files and data/import/conf:
    /// {"mob_count_rate": 300, "item_rate_mvp": "200"}. Read at start; a name that rathena does not know is warned about.
    /// </summary>
    public Dictionary<string, JsonElement> BattleConf { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string, string> BattleValues => BattleConf.ToDictionary(kv => kv.Key, kv => kv.Value.ToString());

    [System.Text.Json.Serialization.JsonIgnore]
    public ServerLimits Limits => new()
    {
        MaxStorage = MaxStorage, MaxGuildStorage = MaxGuildStorage, MaxFriends = MaxFriends, MaxRateCommand = MaxRateCommand,
    };
    /// <summary>Load and place the NPC files at start (M3).</summary>
    public bool LoadNpcs { get; set; } = true;
    /// <summary>§6.5: "dev" places NPCs that use commands without an adapter disabled; "strict" refuses to start.</summary>
    public string ScriptMode { get; set; } = "dev";
    /// <summary>New content (PRD §6.6): place the NPCs of RoServer.Content at start.</summary>
    public bool ContentEnabled { get; set; } = true;
    /// <summary>
    /// PRD §3.2 #31, development only (also turned on by --content-reload): load the content assemblies in ContentPath
    /// into a collectible context and reload them when a DLL there changes. Off: the RoServer.Content built with the server.
    /// </summary>
    public bool ContentHotReload { get; set; }
    /// <summary>Folder of the content DLLs for ContentHotReload (by default RoServer.Content's own build output).</summary>
    public string ContentPath { get; set; } = "../build/ro_server/bin/RoServer.Content/Debug/net10.0";
    /// <summary>Server MCP (PRD §11.1) on 127.0.0.1; also turned on by --mcp. Modules["mcp"], when given, decides instead.</summary>
    public bool McpEnabled { get; set; }
    /// <summary>
    /// L1 modules (plugin-platform §6.2) by id, on or off: {"mcp": true}. A module is an assembly with
    /// [assembly: RoServerModule(id, type)] next to the program (RoServer.Modules.*.dll) or in ModulesPath
    /// (Abstractions/ModuleLoader.cs). Ids not listed are off, except "mcp", which follows McpEnabled.
    /// </summary>
    public Dictionary<string, bool> Modules { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>A folder of extra L1 module DLLs (loaded for good, never unloaded); relative to ro_server/.</summary>
    public string ModulesPath { get; set; } = "modules";
    /// <summary>L2 game plugins (plugin-platform §6.2): plugins/&lt;id&gt;/*.dll and config.json.</summary>
    public PluginSettings Plugins { get; set; } = new();
    /// <summary>0 picks a free port; the port and tokens go to McpInfoFile.</summary>
    public int McpPort { get; set; }
    public string McpInfoFile { get; set; } = "../build/ro_server_mcp.json";
    /// <summary>db_snapshot / db_restore / db_diff: only on a test database (PRD §11.3, R6 §4.4).</summary>
    public bool McpDbTools { get; set; }
    /// <summary>The only folder MCP trace_export may write to (a relative path argument is taken inside it).</summary>
    public string McpTraceDir { get; set; } = "../build/ro_server_traces";
    /// <summary>
    /// Not rathena: a server-side fallback AI for homunculi and mercenaries (follow the master, attack its target) for
    /// clients without AI scripts (Core/Units/CompanionAi.cs). Off by default: the client's AI drives them, as in rathena.
    /// </summary>
    public bool CompanionServerAi { get; set; }
    /// <summary>
    /// Not rathena (user decision 2026-12-19, docs/4-status/42-coverage/426-rathena-diff.md §7.2): send every MVP and boss of the map to
    /// its players' minimaps all the time with ro_server's own packet ZC_ROSERVER_BOSS_MARKS (0x7f00,
    /// World/MapInstance.BossMarks.cs). On by default; false gives rathena's behaviour (and sends no custom packet, for
    /// clients that do not know it and for the rathena comparisons).
    /// </summary>
    public bool MinimapBossMarks { get; set; } = true;

    /// <summary>The L1 module ids to start: Modules' true entries, plus "mcp" from McpEnabled or --mcp unless Modules says no.</summary>
    public IReadOnlyList<string> EnabledModules(bool mcpFlag)
    {
        var on = Modules.Where(kv => kv.Value).Select(kv => kv.Key.ToLowerInvariant()).ToList();
        if (mcpFlag || (McpEnabled && !Modules.ContainsKey("mcp"))) on.Add("mcp");
        return [.. on.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>Directory the relative paths are resolved against (ro_server/).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string BaseDir { get; set; } = ".";

    public string Resolve(string path) => Path.GetFullPath(Path.Combine(BaseDir, path));

    /// <summary>
    /// Reads path, or conf/ro_server.json when it is null. A path that was asked for and is not there is an error: the
    /// built-in defaults would quietly run the tool or the server on the live database "ro".
    /// </summary>
    public static ServerConfig Load(string? path)
    {
        if (path is not null && !File.Exists(path))
            throw new FileNotFoundException($"configuration file not found: {Path.GetFullPath(path)}", path);
        var baseDir = FindServerRoot();
        path ??= Path.Combine(baseDir, "conf", "ro_server.json");
        var config = File.Exists(path)
            ? JsonSerializer.Deserialize<ServerConfig>(File.ReadAllText(path),
                  new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })
              ?? new ServerConfig()
            : new ServerConfig();
        config.BaseDir = baseDir;
        return config;
    }

    /// <summary>ro_server/ found upward from the program or the working directory.</summary>
    private static string FindServerRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "RoServer.slnx"))) return dir.FullName;
                var nested = Path.Combine(dir.FullName, "ro_server", "RoServer.slnx");
                if (File.Exists(nested)) return Path.GetDirectoryName(nested)!;
            }
        return Directory.GetCurrentDirectory();
    }
}

/// <summary>"Plugins" in conf/ro_server.json (plugin-platform §6.2).</summary>
public sealed class PluginSettings
{
    /// <summary>Load the plugins of Directory at start (when the folder exists).</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>One sub-folder per plugin; relative to ro_server/. Not in git.</summary>
    public string Directory { get; set; } = "plugins";
    /// <summary>Development: reload a plugin when a file in its folder changes (also turned on by --content-reload).</summary>
    public bool HotReload { get; set; }
    /// <summary>Folder names not to load.</summary>
    public List<string> Disabled { get; set; } = [];
}
