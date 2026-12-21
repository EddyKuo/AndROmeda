// Loads new content and L2 game plugins (docs/2-dev/22-server/227-csharp-server-prd.md §3.2 #22, #31, §6.6;
// docs/9-archive/91-plans/917-plugin-platform-architecture.md §3-5; code review §5 Wave 3) and runs them (written for
// ro_server). Content modules (IContentModule) declare NPCs, event handlers and timers through IContentRegistry; plugins
// (IRoPlugin) also declare @ commands, item use and skill hooks, map watchers and background work through IPluginContext
// and read their config.json. This host checks the declarations, places the NPCs through IContentWorld, adds the commands
// and hooks through IPluginWorld, opens a Game API dialog session per click (the same session path rAthena NPCs use,
// §5.7) and keeps everything a load added, so an unload or a reload can take it all away again.
//
// What is loaded sits in slots, each replaced as a whole: the default slot (Load, LoadModules, LoadFolder: the built-in
// RoServer.Content or its hot reload folder) and one slot per plugin folder (plugins/<id>/: LoadPluginDirectory,
// LoadPlugin; LoadPluginTypes for tests). Names, commands and hooks are checked across all slots: two slots cannot take
// the same NPC name, command, item or skill.
//
// Hot reload (development only): assemblies of a folder are loaded into a collectible AssemblyLoadContext. When a file
// changes, the new load is built and checked first; only when it is valid are the old dialogs closed (client window
// cleared, waiting steps answer Cancelled), the old NPCs, commands, hooks, subscriptions and timers taken away, the new
// ones started and the old context unloaded. An invalid load leaves the running one as it was.
//
// Wave 0 P0-10: a click checks again, after its dialog session opened, that its NPC still belongs to the running load (a
// reload may have removed it meanwhile); switching waits for the old timers, clicks, commands, background work and hook
// calls to finish (bounded by StopWait) and disposes their token source; when the new load fails to start, what it
// placed or registered is taken away again and the old load is started again.
//
// Game API 0.55 (plugin-platform §7, §9 item 4): what a plugin slot runs (its plugins' and content modules' NPC clicks,
// commands, hooks, timers, events and background work) calls the Game API as Caller kind Plugin through PluginApiProxy,
// limited to the areas the plugin declared (PluginMetadata.Permissions, or config.json "Permissions"); the built-in slot
// keeps kind Content. IPluginContext.Store keeps values per plugin id in KeyValues (plugin_kv on a server).
using System.Reflection;
using System.Text;
using System.Text.Json;
using RoServer.GameApi;

namespace RoServer.Scripting.ContentHost;

/// <summary>Content or a plugin that cannot be loaded: every problem found, one per line.</summary>
public sealed class ContentLoadException(IReadOnlyList<string> errors)
    : Exception("content failed to load:" + Environment.NewLine + string.Join(Environment.NewLine, errors.Select(e => "  " + e)))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}

public class PluginHost : IDisposable
{
    /// <summary>rAthena NPC_NAME_LENGTH (src/map/npc.hpp): the longest display or unique name, in bytes.</summary>
    public const int NameLength = 50;
    /// <summary>ATCOMMAND_LENGTH (src/map/atcommand.hpp): the longest command name.</summary>
    public const int CommandLength = 50;

    /// <summary>Where IPluginContext.Store keeps its values (plugin_kv on a server); in memory unless set.</summary>
    public IPluginKeyValues KeyValues { get; init; } = new MemoryPluginKeyValues();

    /// <summary>The slot of Load, LoadModules and LoadFolder.</summary>
    private const string DefaultSlot = "";
    private const string PluginSlotPrefix = "plugins/";

    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();

    private readonly IGameApi _api;
    private readonly IContentWorld _world;
    private readonly Action<string> _log;
    private readonly object _gate = new();
    private readonly SemaphoreSlim _reloadGate = new(1, 1);
    private readonly Dictionary<int, ActiveClick> _active = []; // by char id: sd->npc_id of a content NPC
    private readonly Dictionary<string, Generation> _slots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, WeakReference> _unloaded = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Timer> _pluginDebounce = new(StringComparer.OrdinalIgnoreCase);
    private string? _folder;
    private FileSystemWatcher? _watcher;
    private Timer? _debounce;
    private string? _pluginDir;
    private HashSet<string> _disabled = new(StringComparer.OrdinalIgnoreCase);
    private FileSystemWatcher? _pluginWatcher;
    private int _loads;

    public PluginHost(IGameApi api, IContentWorld world, Action<string>? log = null)
    {
        _api = api;
        _world = world;
        _log = log ?? (_ => { });
    }

    /// <summary>How long file changes must settle before a reload (a build writes several files).</summary>
    public int DebounceMs { get; init; } = 500;

    /// <summary>How long switching waits for the old timers, click handlers, commands and hook calls to finish.</summary>
    public TimeSpan StopWait { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Number of successful loads (every slot: the first load and every reload).</summary>
    public int Loads => Volatile.Read(ref _loads);

    /// <summary>The context of the last load an unload or reload dropped (any slot); dead once it is unloaded and collected.</summary>
    public WeakReference? LastUnloaded { get; private set; }

    /// <summary>The context the last unload or reload of this plugin folder dropped; null when there was none.</summary>
    public WeakReference? UnloadedContext(string pluginFolder)
    {
        lock (_gate) return _unloaded.GetValueOrDefault(PluginSlot(pluginFolder));
    }

    /// <summary>Raised after every reload attempt of the default slot: null on success, otherwise the errors.</summary>
    public event Action<IReadOnlyList<string>?>? Reloaded;

    /// <summary>Raised after every load, reload or unload attempt of a plugin folder: the folder name and null or the errors.</summary>
    public event Action<string, IReadOnlyList<string>?>? PluginReloaded;

    /// <summary>Unique name to unit id of every content and plugin NPC placed now.</summary>
    public IReadOnlyDictionary<string, int> Npcs
    {
        get
        {
            lock (_gate) return _slots.Values.SelectMany(g => g.Npcs).ToDictionary(kv => kv.Value.Unique!, kv => kv.Key);
        }
    }

    /// <summary>The folder LoadPluginDirectory loads from (full path); null before it ran (no plugin folder).</summary>
    public string? PluginDirectory => _pluginDir;

    /// <summary>The plugin folders loaded now (folder name, lower case) and the PluginMetadata of their plugins.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<PluginMetadata>> Plugins
    {
        get
        {
            lock (_gate)
                return _slots.Where(kv => kv.Key.StartsWith(PluginSlotPrefix, StringComparison.Ordinal))
                    .ToDictionary(kv => kv.Key[PluginSlotPrefix.Length..],
                        kv => (IReadOnlyList<PluginMetadata>)[.. kv.Value.Plugins.Select(p => p.Meta)], StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>The NPC unit is a content or plugin NPC (its click goes to Click).</summary>
    public bool Owns(int npcId)
    {
        lock (_gate) return _slots.Values.Any(g => g.Npcs.ContainsKey(npcId));
    }

    /// <summary>
    /// The world unloaded the NPC (a GM's /kick on it, unloadnpc): a content or plugin NPC is no longer the host's to
    /// click or to remove at the next reload (R6-7).
    /// </summary>
    public void Unloaded(int npcId)
    {
        lock (_gate)
            foreach (var g in _slots.Values)
                if (g.Npcs.Remove(npcId)) return;
    }

    /// <summary>The player talks to a content NPC.</summary>
    public bool IsBusy(int charId) { lock (_gate) return _active.ContainsKey(charId); }

    // ------------------------------------------------------------------ loading: the default slot

    /// <summary>Loads content from assemblies of the server's own context (production). Throws ContentLoadException.</summary>
    public void Load(IEnumerable<Assembly> assemblies, string source)
    {
        _reloadGate.Wait();
        try { Swap(Build(DefaultSlot, [.. assemblies], null, source, Empty)); }
        finally { _reloadGate.Release(); }
    }

    /// <summary>Loads the given module and plugin types (tests, or a host that lists its modules). Throws ContentLoadException.</summary>
    public void LoadModules(IEnumerable<Type> modules, string source)
    {
        _reloadGate.Wait();
        try { Swap(BuildTypes(DefaultSlot, modules, source, Empty)); }
        finally { _reloadGate.Release(); }
    }

    /// <summary>Loads every content assembly of folder into a collectible context (development). Throws ContentLoadException.</summary>
    public void LoadFolder(string folder)
    {
        _folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(_folder);
        _reloadGate.Wait();
        try { Swap(BuildFolder(DefaultSlot, _folder)); }
        finally { _reloadGate.Release(); }
    }

    /// <summary>Reloads the folder given to LoadFolder; on errors the running content stays. Returns the errors, or null.</summary>
    public IReadOnlyList<string>? Reload()
    {
        if (_folder is null) throw new InvalidOperationException("no content folder: call LoadFolder first");
        IReadOnlyList<string>? errors = null;
        _reloadGate.Wait();
        try
        {
            Swap(BuildFolder(DefaultSlot, _folder));
            _log($"content: reloaded from {_folder}: {Npcs.Count} NPCs");
        }
        catch (ContentLoadException ex)
        {
            errors = ex.Errors;
            _log($"content: reload refused, the running content stays. {ex.Message}");
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException)
        {
            errors = [$"{ex.GetType().Name}: {ex.Message}"]; // a file still being written: the next change event tries again
            _log($"content: reload failed ({ex.Message}); waiting for the next change");
        }
        finally { _reloadGate.Release(); }
        Reloaded?.Invoke(errors);
        return errors;
    }

    /// <summary>Reloads when a DLL in the content folder changes (development only, §3.2 #31).</summary>
    public void Watch()
    {
        if (_folder is null) throw new InvalidOperationException("no content folder: call LoadFolder first");
        _debounce = new Timer(_ => Reload(), null, Timeout.Infinite, Timeout.Infinite);
        _watcher = new FileSystemWatcher(_folder, "*.dll")
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
        };
        FileSystemEventHandler changed = (_, _) => _debounce?.Change(DebounceMs, Timeout.Infinite);
        _watcher.Changed += changed;
        _watcher.Created += changed;
        _watcher.Deleted += changed;
        _watcher.Renamed += (_, _) => _debounce?.Change(DebounceMs, Timeout.Infinite);
        _watcher.EnableRaisingEvents = true;
        _log($"content: watching {_folder} for changes");
    }

    // ------------------------------------------------------------------ loading: plugin folders

    /// <summary>
    /// Loads every sub-folder of directory (plugins/&lt;id&gt;/: its DLLs and config.json) as its own plugin, except the
    /// disabled folder names. A plugin that fails is left out and logged; the others load (an L2 failure never stops
    /// the server). Returns the errors by folder name (empty when all loaded).
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> LoadPluginDirectory(string directory, IEnumerable<string>? disabled = null)
    {
        _pluginDir = Path.GetFullPath(directory);
        _disabled = new HashSet<string>(disabled ?? [], StringComparer.OrdinalIgnoreCase);
        Directory.CreateDirectory(_pluginDir);
        var failed = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in Directory.GetDirectories(_pluginDir).Order(StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(folder);
            if (_disabled.Contains(name)) { _log($"plugin {name}: disabled in the configuration"); continue; }
            if (!HasAssemblies(folder)) continue;
            if (LoadPlugin(folder) is { } errors) failed[name] = errors;
        }
        return failed;
    }

    /// <summary>Loads (or reloads) one plugin folder as the slot of its folder name. Null on success, otherwise the errors (the running version stays).</summary>
    public IReadOnlyList<string>? LoadPlugin(string folder)
    {
        var full = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var name = Path.GetFileName(full);
        IReadOnlyList<string>? errors = null;
        _reloadGate.Wait();
        try
        {
            Swap(BuildFolder(PluginSlot(name), full));
            _log($"plugin {name}: loaded from {full}");
        }
        catch (ContentLoadException ex) { errors = ex.Errors; }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException)
        {
            errors = [$"{ex.GetType().Name}: {ex.Message}"]; // a file still being written: the next change event tries again
        }
        finally { _reloadGate.Release(); }
        if (errors is not null)
            _log($"plugin {name}: refused, the running version (if any) stays:{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", errors)}");
        PluginReloaded?.Invoke(name, errors);
        return errors;
    }

    /// <summary>
    /// Loads plugin and content types of this process as the plugin slot name (tests, or a host that lists its plugins).
    /// config stands for config.json. Throws ContentLoadException; the running version of the slot then stays.
    /// </summary>
    public void LoadPluginTypes(string name, IEnumerable<Type> types, IReadOnlyDictionary<string, string>? config = null)
    {
        _reloadGate.Wait();
        try { Swap(BuildTypes(PluginSlot(name), types, $"plugin {name}", config ?? Empty)); }
        finally { _reloadGate.Release(); }
    }

    /// <summary>
    /// Takes a plugin away: its dialogs close, its NPCs, commands, hooks, watchers, subscriptions and timers go, the host
    /// waits (StopWait) for its running work, calls IRoPlugin.Unload and unloads its context. False when not loaded.
    /// </summary>
    public bool UnloadPlugin(string name)
    {
        _reloadGate.Wait();
        try
        {
            Generation? gen;
            lock (_gate)
            {
                if (!_slots.Remove(PluginSlot(name), out gen)) return false;
            }
            Deactivate(gen);
            Forget(gen);
            Unload(gen);
            _log($"plugin {name}: unloaded");
        }
        finally { _reloadGate.Release(); }
        PluginReloaded?.Invoke(name, null);
        return true;
    }

    /// <summary>UnloadPlugin off the caller's thread: completes once the running work ended (or StopWait passed).</summary>
    public Task<bool> UnloadPluginAsync(string name) => Task.Run(() => UnloadPlugin(name));

    /// <summary>
    /// Reloads a folder of the plugin directory: loads it again when it has DLLs, unloads it when they are gone or it is
    /// disabled. Null on success, otherwise the errors (the running version stays).
    /// </summary>
    public IReadOnlyList<string>? ReloadPlugin(string name)
    {
        if (_pluginDir is null) throw new InvalidOperationException("no plugin directory: call LoadPluginDirectory first");
        var folder = Path.Combine(_pluginDir, name);
        if (_disabled.Contains(name) || !HasAssemblies(folder))
        {
            UnloadPlugin(name);
            return null;
        }
        return LoadPlugin(folder);
    }

    public Task<IReadOnlyList<string>?> ReloadPluginAsync(string name) => Task.Run(() => ReloadPlugin(name));

    /// <summary>Reloads a plugin when a file in its folder changes, config.json included (development only).</summary>
    public void WatchPlugins()
    {
        if (_pluginDir is not { } root) throw new InvalidOperationException("no plugin directory: call LoadPluginDirectory first");
        _pluginWatcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
        };
        void Changed(string path)
        {
            var name = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (name.Length == 0 || name is "." or "..") return;
            lock (_pluginDebounce)
            {
                if (!_pluginDebounce.TryGetValue(name, out var timer))
                    _pluginDebounce[name] = timer = new Timer(_ => ReloadPlugin(name), null, Timeout.Infinite, Timeout.Infinite);
                timer.Change(DebounceMs, Timeout.Infinite);
            }
        }
        _pluginWatcher.Changed += (_, e) => Changed(e.FullPath);
        _pluginWatcher.Created += (_, e) => Changed(e.FullPath);
        _pluginWatcher.Deleted += (_, e) => Changed(e.FullPath);
        _pluginWatcher.Renamed += (_, e) => { Changed(e.OldFullPath); Changed(e.FullPath); };
        _pluginWatcher.EnableRaisingEvents = true;
        _log($"plugins: watching {root} for changes");
    }

    private static string PluginSlot(string name) => PluginSlotPrefix + name.ToLowerInvariant();

    private static bool HasAssemblies(string folder) =>
        Directory.Exists(folder)
        && Directory.EnumerateFiles(folder, "*.dll").Any(f => !ContentLoadContext.Shared.Contains(Path.GetFileNameWithoutExtension(f)));

    // ------------------------------------------------------------------ building a load (nothing is placed yet)

    private Generation BuildFolder(string slot, string folder)
    {
        var config = ReadConfig(folder);
        var alc = new ContentLoadContext(folder);
        try
        {
            var assemblies = Directory.GetFiles(folder, "*.dll").Order(StringComparer.OrdinalIgnoreCase)
                .Where(f => !ContentLoadContext.Shared.Contains(Path.GetFileNameWithoutExtension(f)))
                .Select(f => alc.LoadFromAssemblyName(new AssemblyName(Path.GetFileNameWithoutExtension(f))))
                .ToList();
            return Build(slot, assemblies, alc, folder, config);
        }
        catch
        {
            alc.Unload();
            throw;
        }
    }

    /// <summary>config.json of the folder as IPluginContext.Config; empty without the file.</summary>
    private static IReadOnlyDictionary<string, string> ReadConfig(string folder)
    {
        var file = Path.Combine(folder, "config.json");
        if (!File.Exists(file)) return Empty;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new ContentLoadException([$"{file}: the top level must be an object"]);
            var config = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in doc.RootElement.EnumerateObject())
                config[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText();
            return config;
        }
        catch (JsonException ex) { throw new ContentLoadException([$"{file}: {ex.Message}"]); }
    }

    private Generation BuildTypes(string slot, IEnumerable<Type> types, string source, IReadOnlyDictionary<string, string> config)
    {
        var errors = new List<string>();
        var gen = new Generation(slot, null, source, config);
        foreach (var t in types)
        {
            if (IsPlugin(t)) RegisterPlugin(gen, t, errors);
            else if (IsModule(t)) Register(gen, t, errors);
            else errors.Add($"{t.FullName}: not a content module (public, non-abstract, IContentModule, parameterless constructor)");
        }
        return Checked(gen, errors);
    }

    /// <summary>Creates every module and plugin, lets it declare, and checks the declarations. Nothing is placed yet.</summary>
    private Generation Build(string slot, IReadOnlyList<Assembly> assemblies, ContentLoadContext? alc, string source, IReadOnlyDictionary<string, string> config)
    {
        var gen = new Generation(slot, alc, source, config);
        var errors = new List<string>();
        foreach (var asm in assemblies)
        {
            if (alc is not null) // DLLs of a folder are not built with the server: only the Game API is theirs (plugin-platform §6.3)
            {
                var server = asm.GetReferencedAssemblies().Select(a => a.Name!)
                    .Where(n => n.StartsWith("RoServer.", StringComparison.Ordinal) && !ContentLoadContext.Shared.Contains(n)).ToList();
                if (server.Count > 0)
                {
                    errors.Add($"{asm.GetName().Name}: references {string.Join(", ", server)}; content and plugins may only reference RoServer.GameApi");
                    continue;
                }
            }
            Type[] types;
            try { types = asm.GetExportedTypes(); }
            catch (Exception ex) when (ex is ReflectionTypeLoadException or FileNotFoundException or FileLoadException)
            {
                errors.Add($"{asm.GetName().Name}: {ex.Message}");
                continue;
            }
            foreach (var t in types.Where(t => IsModule(t) || IsPlugin(t)).OrderBy(t => t.FullName, StringComparer.Ordinal))
            {
                if (IsPlugin(t)) RegisterPlugin(gen, t, errors);
                else Register(gen, t, errors);
            }
        }
        return Checked(gen, errors);
    }

    private Generation Checked(Generation gen, List<string> errors)
    {
        Check(gen, errors);
        if (errors.Count == 0) return gen;
        Forget(gen); // the plugins that declared get their Unload; nothing was started
        throw new ContentLoadException(errors);
    }

    private void Register(Generation gen, Type t, List<string> errors)
    {
        // a content module in a plugin folder runs as that folder's plugin, with config.json "Permissions" (none: Dialog only)
        var callers = gen.Slot == DefaultSlot ? null : Callers(gen, gen.Slot[PluginSlotPrefix.Length..], [], errors);
        var registry = new Registry(this, gen, t.FullName!, "", callers);
        try { ((IContentModule)Activator.CreateInstance(t)!).Register(registry); }
        catch (Exception ex) { errors.Add($"{t.FullName}.Register: {(ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message}"); }
        gen.Modules++;
    }

    private void RegisterPlugin(Generation gen, Type t, List<string> errors)
    {
        gen.Modules++;
        IRoPlugin plugin;
        PluginMetadata? meta;
        try
        {
            plugin = (IRoPlugin)Activator.CreateInstance(t)!;
            meta = plugin.Meta;
        }
        catch (Exception ex)
        {
            errors.Add($"{t.FullName}: {(ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message}");
            return;
        }
        if (meta is null || string.IsNullOrWhiteSpace(meta.Id))
        {
            errors.Add($"{t.FullName}: Meta.Id is empty");
            return;
        }
        // plugin_kv.plugin_id is varchar(64) (db/migrations/0022_plugin_kv.sql): a longer id would load and then fail
        // at its first Store call (R6-4)
        if (meta.Id.Length > PluginStore.KeyLength)
        {
            errors.Add($"{t.FullName}: Meta.Id '{meta.Id[..16]}...' is {meta.Id.Length} characters (at most {PluginStore.KeyLength})");
            return;
        }
        gen.Plugins.Add(new PluginDecl(plugin, meta, t.FullName!));
        var callers = Callers(gen, meta.Id, meta.Permissions ?? [], errors);
        try { plugin.Load(new Registry(this, gen, t.FullName!, meta.Id, callers)); }
        catch (Exception ex) { errors.Add($"{t.FullName}.Load: {(ex as TargetInvocationException)?.InnerException?.Message ?? ex.Message}"); }
    }

    /// <summary>
    /// The callers of a plugin: config.json "Permissions" (a JSON array of strings) when the file has it, else what the
    /// plugin declared; an entry that names no Game API group is an error.
    /// </summary>
    private static PluginCallers Callers(Generation gen, string pluginId, IReadOnlyList<string> declared, List<string> errors)
    {
        var grants = declared;
        if (gen.Config.TryGetValue("Permissions", out var json))
        {
            try { grants = JsonSerializer.Deserialize<string[]>(json) ?? []; }
            catch (JsonException ex)
            {
                errors.Add($"{gen.Source}: config.json Permissions: [\"Group\", \"Group.Operation\"...] expected ({ex.Message})");
                grants = [];
            }
        }
        foreach (var g in grants)
            if (Permissions.CheckGrant(g ?? "") is { } why) errors.Add($"plugin {pluginId}: permission {why}");
        return new PluginCallers(pluginId, [.. grants]);
    }

    /// <summary>What the host creates as content: public, non-abstract, IContentModule, with a public parameterless constructor.</summary>
    public static bool IsModule(Type t) =>
        typeof(IContentModule).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false, IsVisible: true }
        && t.GetConstructor(Type.EmptyTypes) is not null;

    /// <summary>What the host creates as a plugin: the same shape, implementing IRoPlugin (taken as a plugin when it is both).</summary>
    public static bool IsPlugin(Type t) =>
        typeof(IRoPlugin).IsAssignableFrom(t) && t is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false, IsVisible: true }
        && t.GetConstructor(Type.EmptyTypes) is not null;

    /// <summary>npc_parsename: "Display::Unique", or the whole name is both.</summary>
    public static (string Display, string Unique) ParseName(string name)
    {
        var p = name.IndexOf("::", StringComparison.Ordinal);
        return p >= 0 ? (name[..p], name[(p + 2)..]) : (name, name);
    }

    private void Check(Generation gen, List<string> errors)
    {
        // what the other slots hold now; the slot being replaced does not count (its load goes)
        Generation[] others;
        Generation? replaced;
        lock (_gate)
        {
            others = [.. _slots.Where(kv => kv.Key != gen.Slot).Select(kv => kv.Value)];
            replaced = _slots.GetValueOrDefault(gen.Slot);
        }
        static string Holder(Generation g) => g.Source;

        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var n in gen.Declared)
        {
            var (display, unique) = ParseName(n.Spec.Name);
            var where = $"{n.Module}: NPC '{n.Spec.Name}'";
            if (unique.Length == 0 || unique.Contains("::", StringComparison.Ordinal)) errors.Add($"{where}: invalid unique name");
            if (Encoding.UTF8.GetByteCount(display) > NameLength || Encoding.UTF8.GetByteCount(unique) > NameLength)
                errors.Add($"{where}: name longer than {NameLength} bytes");
            if (n.Spec.Dir is < 0 or > 7) errors.Add($"{where}: Dir must be 0..7");
            if (_world.CheckPlacement(n.Spec) is { } bad) errors.Add($"{where}: {bad}");
            if (_world.LegacyNpc(unique) is { } legacy)
                errors.Add($"{where}: the unique name '{unique}' is already defined by the rAthena NPC at {legacy}; an NPC name can be defined by scripts or by content, not both (PRD §6.6)");
            if (!seen.TryAdd(unique, n.Module)) errors.Add($"{where}: the unique name '{unique}' is also defined by {seen[unique]}");
            foreach (var o in others)
                if (o.Declared.Any(d => d.Unique == unique)) errors.Add($"{where}: the unique name '{unique}' is also defined by {Holder(o)}");
            n.Display = Encoding.UTF8.GetBytes(display);
            n.Unique = unique;
        }

        var pluginWorld = _world as IPluginWorld;
        void NeedsPluginWorld(string where, string what)
        {
            if (pluginWorld is null) errors.Add($"{where}: this server takes no plugin {what}");
        }

        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in gen.Plugins)
        {
            if (!ids.TryAdd(p.Meta.Id, p.Type)) errors.Add($"{p.Type}: plugin id '{p.Meta.Id}' is also used by {ids[p.Meta.Id]}");
            foreach (var o in others)
                if (o.Plugins.Any(q => string.Equals(q.Meta.Id, p.Meta.Id, StringComparison.OrdinalIgnoreCase)))
                    errors.Add($"{p.Type}: plugin id '{p.Meta.Id}' is also used by {Holder(o)}");
        }

        var groups = GroupOverride(gen, "CommandGroups", errors);
        var charGroups = GroupOverride(gen, "CharCommandGroups", errors);
        var commands = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in gen.Commands)
        {
            var name = c.Spec.Name;
            var where = $"{c.Module}: command '@{name}'";
            NeedsPluginWorld(where, "commands");
            if (name.Length is 0 or > CommandLength || !name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_'))
            {
                errors.Add($"{where}: a command name is 1..{CommandLength} letters, digits or _");
                continue;
            }
            if (!commands.TryAdd(name, c.Module)) errors.Add($"{where}: also registered by {commands[name]}");
            foreach (var o in others)
                if (o.Commands.Any(d => string.Equals(d.Spec.Name, name, StringComparison.OrdinalIgnoreCase)))
                    errors.Add($"{where}: also registered by {Holder(o)}");
            var ownedBefore = replaced?.Commands.Any(d => string.Equals(d.Spec.Name, name, StringComparison.OrdinalIgnoreCase)) == true;
            if (!ownedBefore && pluginWorld?.CheckCommand(name) is { } why) errors.Add($"{where}: {why}");
            c.Groups = groups?.GetValueOrDefault(name) ?? [.. c.Spec.DefaultGroups];
            c.CharGroups = charGroups?.GetValueOrDefault(name) ?? [.. c.Spec.CharGroups];
        }

        var items = new Dictionary<int, string>();
        foreach (var h in gen.ItemHooks)
        {
            var where = $"{h.Module}: item use hook {h.ItemId}";
            NeedsPluginWorld(where, "item hooks");
            if (!items.TryAdd(h.ItemId, h.Module)) errors.Add($"{where}: also hooked by {items[h.ItemId]}");
            foreach (var o in others)
                if (o.ItemHooks.Any(d => d.ItemId == h.ItemId)) errors.Add($"{where}: also hooked by {Holder(o)}");
            var ownedBefore = replaced?.ItemHooks.Any(d => d.ItemId == h.ItemId) == true;
            if (!ownedBefore && pluginWorld?.CheckItemHook(h.ItemId) is { } why) errors.Add($"{where}: {why}");
        }

        var skills = new Dictionary<int, string>();
        foreach (var h in gen.SkillHooks)
        {
            var where = $"{h.Module}: skill hook {h.SkillId}";
            NeedsPluginWorld(where, "skill hooks");
            if (h.Hook.Before is null && h.Hook.After is null) errors.Add($"{where}: neither Before nor After");
            if (!skills.TryAdd(h.SkillId, h.Module)) errors.Add($"{where}: also hooked by {skills[h.SkillId]}");
            foreach (var o in others)
                if (o.SkillHooks.Any(d => d.SkillId == h.SkillId)) errors.Add($"{where}: also hooked by {Holder(o)}");
            var ownedBefore = replaced?.SkillHooks.Any(d => d.SkillId == h.SkillId) == true;
            if (!ownedBefore && pluginWorld?.CheckSkillHook(h.SkillId) is { } why) errors.Add($"{where}: {why}");
        }

        foreach (var w in gen.MapWatchers) NeedsPluginWorld($"{w.Module}: map watcher", "map watchers");
    }

    /// <summary>config.json "CommandGroups" / "CharCommandGroups": {"name": [group ids]}; null when absent.</summary>
    private static Dictionary<string, int[]>? GroupOverride(Generation gen, string key, List<string> errors)
    {
        if (!gen.Config.TryGetValue(key, out var json)) return null;
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, int[]>>(json) is { } map
                ? new Dictionary<string, int[]>(map, StringComparer.OrdinalIgnoreCase)
                : null;
        }
        catch (JsonException ex)
        {
            errors.Add($"{gen.Source}: config.json {key}: {{\"command\": [group ids]}} expected ({ex.Message})");
            return null;
        }
    }

    // ------------------------------------------------------------------ switching

    private void Swap(Generation next)
    {
        Generation? old;
        lock (_gate) old = _slots.GetValueOrDefault(next.Slot);
        if (old is not null) Deactivate(old);
        try { Activate(next); }
        catch (Exception ex)
        {
            // rollback: take away what the new load placed or registered and start the old load again
            _log($"content: starting {next.Source} failed ({ex.Message}); the running content stays");
            Deactivate(next);
            Forget(next);
            next.Context?.Unload();
            if (old is not null)
            {
                try { Activate(old); }
                catch (Exception again)
                {
                    _log($"content: restarting {old.Source} failed too: {again.Message}");
                    Deactivate(old);
                    lock (_gate) _slots.Remove(next.Slot);
                }
            }
            throw new ContentLoadException([$"{next.Source}: starting the content failed: {ex.Message}"]);
        }
        lock (_gate) _slots[next.Slot] = next;
        Interlocked.Increment(ref _loads);
        if (old is not null)
        {
            Forget(old);
            Unload(old);
        }
    }

    /// <summary>Unloads a dropped load's context and keeps a weak reference to watch it go (plugin-platform §5.3 rule 5).</summary>
    private void Unload(Generation gen)
    {
        if (gen.Context is not { } alc) return;
        var weak = new WeakReference(alc);
        lock (_gate) _unloaded[gen.Slot] = weak;
        LastUnloaded = weak;
        alc.Unload();
    }

    private void Activate(Generation gen)
    {
        lock (_gate)
        {
            gen.Retired = false;
            gen.Stop = new CancellationTokenSource();
        }
        foreach (var n in gen.Declared)
        {
            var id = _world.PlaceNpc(n.Spec, n.Display!, n.Unique!, $"content:{n.Module}");
            lock (_gate) gen.Npcs[id] = n;
        }
        foreach (var subscribe in gen.Subscriptions) gen.Disposables.Add(subscribe(_api.Events));
        if (_world is IPluginWorld pw)
        {
            foreach (var c in gen.Commands)
                gen.Disposables.Add(pw.AddCommand(new PluginCommandRegistration(c.Spec.Name, c.Groups, c.CharGroups, c.Module, TrackCommand(gen, c))));
            foreach (var h in gen.ItemHooks)
            {
                var (handler, module, callers) = (h.Handler, h.Module, h.Callers);
                gen.Disposables.Add(pw.AddItemUseHook(h.ItemId, call => Guard(gen, module, "item hook",
                    () => handler(callers is null ? call : call with { Context = callers.Hook(call.Context) }))));
            }
            foreach (var h in gen.SkillHooks)
            {
                var (before, after, module, callers) = (h.Hook.Before, h.Hook.After, h.Module, h.Callers);
                SkillCast Own(SkillCast cast) => callers is null ? cast : cast with { Context = callers.Hook(cast.Context) };
                gen.Disposables.Add(pw.AddSkillHook(h.SkillId, new SkillHook(
                    before is null ? null : cast => Guard(gen, module, "skill hook", () => before(Own(cast))),
                    after is null ? null : cast => Guard(gen, module, "skill hook", () => { after(Own(cast)); return true; }))));
            }
            foreach (var w in gen.MapWatchers)
            {
                var (entered, leaving, module) = (w.Entered, w.Leaving, w.Module);
                gen.Disposables.Add(pw.AddMapListener(
                    entered is null ? null : e => Guard(gen, module, "map watcher", () => { entered(e); return true; }),
                    leaving is null ? null : e => Guard(gen, module, "map watcher", () => { leaving(e); return true; })));
            }
        }
        foreach (var (interval, tick, module) in gen.Timers) gen.Running.Add(TimerLoop(interval, tick, module, gen.Stop.Token));
        foreach (var (work, module) in gen.Background) gen.Running.Add(RunBackground(work, module, gen.Stop.Token));
        var plugin = gen.Plugins.Count + gen.Commands.Count + gen.ItemHooks.Count + gen.SkillHooks.Count + gen.MapWatchers.Count + gen.Background.Count > 0
            ? $", {gen.Plugins.Count} plugins, {gen.Commands.Count} commands, {gen.ItemHooks.Count} item hooks, {gen.SkillHooks.Count} skill hooks, {gen.MapWatchers.Count} map watchers, {gen.Background.Count} background tasks"
            : "";
        _log($"content: {gen.Modules} modules, {gen.Npcs.Count} NPCs, {gen.Subscriptions.Count} event handlers, {gen.Timers.Count} timers{plugin} from {gen.Source}");
    }

    /// <summary>
    /// Stops a load: no new click, command or hook call starts on it (Retired), its commands, hooks, watchers, event
    /// handlers and timers stop, open dialogs close, its NPCs go, and the timers, click handlers, commands, background
    /// work and hook calls still running are waited for (StopWait). Its declarations stay, so Activate can start it
    /// again (rollback).
    /// </summary>
    private void Deactivate(Generation gen)
    {
        List<ActiveClick> talking;
        lock (_gate)
        {
            gen.Retired = true;
            talking = [.. _active.Values.Where(a => gen.Npcs.ContainsKey(a.NpcId))];
        }
        gen.Stop.Cancel();
        foreach (var d in gen.Disposables)
        {
            try { d.Dispose(); } // one failing registration does not keep the others (plugin-platform §5.3 rule 1)
            catch (Exception ex) { _log($"content: {gen.Source}: taking a registration away: {ex.Message}"); }
        }
        gen.Disposables.Clear();
        foreach (var a in talking)
        {
            try { _world.CloseDialog(a.CharId, a.NpcId); }
            catch (Exception ex) { _log($"content: closing the dialog of {a.CharId}: {ex.Message}"); }
        }
        foreach (var id in gen.Npcs.Keys.ToList()) _world.RemoveNpc(id);
        Task[] running;
        lock (_gate)
        {
            foreach (var a in talking) if (_active.GetValueOrDefault(a.CharId) == a) _active.Remove(a.CharId);
            gen.Npcs.Clear();
            running = [.. gen.Running, .. talking.Select(a => a.Handler).OfType<Task>(), .. gen.InFlight];
            gen.Running.Clear();
        }
        var waited = System.Diagnostics.Stopwatch.StartNew();
        var stopped = false;
        try
        {
            stopped = Task.WaitAll(running, StopWait);
            if (!stopped) _log($"content: {gen.Source}: timers, dialogs or commands still running after {StopWait.TotalSeconds} s");
        }
        catch (AggregateException) { stopped = true; } // all ended; a handler's own failure was logged where it ran
        // hook calls on the map actors: the tables no longer hand the hooks out, wait for the calls already inside
        var left = StopWait - waited.Elapsed;
        if (Volatile.Read(ref gen.SyncCalls) > 0
            && !SpinWait.SpinUntil(() => Volatile.Read(ref gen.SyncCalls) == 0, left > TimeSpan.Zero ? left : TimeSpan.Zero))
        {
            stopped = false;
            _log($"content: {gen.Source}: hook calls still running after {StopWait.TotalSeconds} s");
        }
        if (stopped) gen.Stop.Dispose(); // a loop still running may still look at its token
    }

    /// <summary>The load will not run again: its plugins' Unload runs and its declarations go (its context can then be collected).</summary>
    private void Forget(Generation gen)
    {
        foreach (var p in gen.Plugins)
        {
            try { p.Plugin.Unload(); }
            catch (Exception ex) { _log($"plugin {p.Meta.Id}: Unload: {ex.Message}"); }
        }
        gen.Plugins.Clear();
        gen.Declared.Clear();
        gen.Subscriptions.Clear();
        gen.Timers.Clear();
        gen.Commands.Clear();
        gen.ItemHooks.Clear();
        gen.SkillHooks.Clear();
        gen.MapWatchers.Clear();
        gen.Background.Clear();
    }

    private async Task TimerLoop(TimeSpan interval, Func<ValueTask> tick, string module, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stop))
            {
                try { await tick(); }
                catch (Exception ex) { _log($"content {module}: timer: {ex}"); }
            }
        }
        catch (OperationCanceledException) { }
    }

    private Task RunBackground(Func<CancellationToken, Task> work, string module, CancellationToken stop) => Task.Run(async () =>
    {
        try { await work(stop); }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception ex) { _log($"plugin {module}: background: {ex}"); }
    });

    /// <summary>A command call: refused once the load retired, tracked while it runs, failures logged and answered.</summary>
    private Func<PluginCommand, Task<CommandResult>> TrackCommand(Generation gen, CommandDecl c) => async call =>
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (gen.Retired) return CommandResult.Fail($"@{c.Spec.Name}: the plugin is being reloaded.");
            gen.InFlight.Add(done.Task);
        }
        try { return await c.Run(c.Callers is { } callers ? call with { Context = callers.Command(call.Context) } : call); }
        catch (Exception ex)
        {
            _log($"plugin {c.Module}: @{c.Spec.Name}: {ex}");
            return CommandResult.Fail($"@{c.Spec.Name} failed.");
        }
        finally
        {
            lock (_gate) gen.InFlight.Remove(done.Task);
            done.TrySetResult();
        }
    };

    /// <summary>A hook call on a map actor: skipped (false) once the load retired, counted while it runs, failures logged (false).</summary>
    private bool Guard(Generation gen, string module, string what, Func<bool> call)
    {
        Interlocked.Increment(ref gen.SyncCalls);
        try
        {
            if (Volatile.Read(ref gen.Retired)) return false;
            return call();
        }
        catch (Exception ex)
        {
            _log($"plugin {module}: {what}: {ex}");
            return false;
        }
        finally { Interlocked.Decrement(ref gen.SyncCalls); }
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        _watcher?.Dispose();
        _debounce?.Dispose();
        _pluginWatcher?.Dispose();
        lock (_pluginDebounce)
        {
            foreach (var t in _pluginDebounce.Values) t.Dispose();
            _pluginDebounce.Clear();
        }
        _reloadGate.Wait();
        try
        {
            List<Generation> all;
            lock (_gate)
            {
                all = [.. _slots.OrderBy(kv => kv.Key == DefaultSlot).Select(kv => kv.Value)]; // plugins first, built-in content last
                _slots.Clear();
            }
            foreach (var gen in all)
            {
                Deactivate(gen);
                Forget(gen);
                gen.Context?.Unload();
            }
        }
        finally { _reloadGate.Release(); }
    }

    // ------------------------------------------------------------------ clicks

    /// <summary>npc_click for a content NPC: opens the dialog session and runs the handler (on the player's map queue).</summary>
    public bool Click(int npcId, int charId)
    {
        NpcDecl? npc = null;
        Generation? gen = null;
        lock (_gate)
        {
            if (_active.ContainsKey(charId)) return false;
            foreach (var g in _slots.Values)
                if (g.Npcs.TryGetValue(npcId, out npc)) { gen = g; break; }
            if (gen is null || npc is null) return false;
        }
        var caller = npc.Callers?.Npc(npcId) ?? new Caller(CallerKind.Content, NpcId: npcId);
        var open = _api.Dialog.Open(new CallContext(caller, charId), npcId);
        if (!open.Ok) return false; // the player talks to someone else already
        ActiveClick? active = new(charId, npcId, new CallContext(caller, charId, open.Value));
        lock (_gate)
        {
            // checked again: a reload may have taken the NPC away, or another click of this player came first
            if (gen.Retired || gen.Npcs.GetValueOrDefault(npcId) != npc || _active.ContainsKey(charId)) active = null;
            else _active[charId] = active;
        }
        if (active is null)
        {
            _api.Dialog.Release(new CallContext(caller, charId, open.Value)); // the session ends, nothing is sent
            return false;
        }
        active.Handler = Run(npc, active);
        return true;
    }

    private async Task Run(NpcDecl npc, ActiveClick a)
    {
        try { await npc.OnClick(new ContentClick(a.NpcId, a.CharId, a.Context)); }
        catch (DialogEndedException) { } // cancelled, left, or reloaded
        catch (Exception ex) { _log($"content {npc.Module}: NPC '{npc.Spec.Name}': {ex}"); }
        finally
        {
            lock (_gate) if (_active.GetValueOrDefault(a.CharId) == a) _active.Remove(a.CharId);
            _api.Dialog.Release(a.Context); // script end: the session ends, nothing is sent
        }
    }

    // ------------------------------------------------------------------ what one load declared

    private sealed record ActiveClick(int CharId, int NpcId, CallContext Context)
    {
        /// <summary>The running click handler (Deactivate waits for it).</summary>
        public Task? Handler { get; set; }
    }

    private sealed class NpcDecl(ContentNpcSpec spec, Func<ContentClick, ValueTask> onClick, string module, PluginCallers? callers)
    {
        /// <summary>The plugin's callers; null for the built-in content (Caller kind Content).</summary>
        public PluginCallers? Callers { get; } = callers;
        public ContentNpcSpec Spec { get; } = spec;
        public Func<ContentClick, ValueTask> OnClick { get; } = onClick;
        public string Module { get; } = module;
        public byte[]? Display;
        public string? Unique;
    }

    private sealed record PluginDecl(IRoPlugin Plugin, PluginMetadata Meta, string Type);

    private sealed class CommandDecl(CommandSpec spec, Func<PluginCommand, ValueTask<CommandResult>> handler, string module, PluginCallers? callers)
    {
        public PluginCallers? Callers { get; } = callers;
        public CommandSpec Spec { get; } = spec;
        public string Module { get; } = module;
        /// <summary>The groups after config.json (set by Check).</summary>
        public IReadOnlyList<int> Groups { get; set; } = [];
        public IReadOnlyList<int> CharGroups { get; set; } = [];

        public async Task<CommandResult> Run(PluginCommand call) => await handler(call);
    }

    private sealed record ItemHookDecl(int ItemId, Func<ItemUseCall, bool> Handler, string Module, PluginCallers? Callers);
    private sealed record SkillHookDecl(int SkillId, SkillHook Hook, string Module, PluginCallers? Callers);
    private sealed record MapWatcherDecl(Action<MapUnitEvent>? Entered, Action<MapUnitEvent>? Leaving, string Module);

    private sealed class Generation(string slot, ContentLoadContext? context, string source, IReadOnlyDictionary<string, string> config)
    {
        public string Slot { get; } = slot;
        public ContentLoadContext? Context { get; } = context;
        public string Source { get; } = source;
        public IReadOnlyDictionary<string, string> Config { get; } = config;
        public int Modules;
        public readonly List<NpcDecl> Declared = [];
        public readonly List<Func<IGameEvents, IDisposable>> Subscriptions = [];
        public readonly List<(TimeSpan Interval, Func<ValueTask> Tick, string Module)> Timers = [];
        public readonly List<PluginDecl> Plugins = [];
        public readonly List<CommandDecl> Commands = [];
        public readonly List<ItemHookDecl> ItemHooks = [];
        public readonly List<SkillHookDecl> SkillHooks = [];
        public readonly List<MapWatcherDecl> MapWatchers = [];
        public readonly List<(Func<CancellationToken, Task> Work, string Module)> Background = [];
        public readonly List<IDisposable> Disposables = [];
        public readonly Dictionary<int, NpcDecl> Npcs = [];
        /// <summary>The timer loops and background work of the current activation.</summary>
        public readonly List<Task> Running = [];
        /// <summary>Command calls running now (under the host's gate).</summary>
        public readonly HashSet<Task> InFlight = [];
        /// <summary>Hook and watcher calls running now on map actors.</summary>
        public int SyncCalls;
        /// <summary>Set under the host's gate when Deactivate starts: clicks, commands and hook calls no longer start on it.</summary>
        public bool Retired;
        public CancellationTokenSource Stop = new();
    }

    private sealed class Registry(PluginHost host, Generation gen, string module, string pluginId, PluginCallers? callers) : IPluginContext
    {
        private IGameApi? _api;
        private PluginStore? _store;

        /// <summary>The server's API for the built-in content; for a plugin slot the API with the plugin's callers.</summary>
        public IGameApi Api => callers is null ? host._api : _api ??= PluginApiProxy.Wrap(host._api, callers);

        public string PluginId => pluginId;

        public IPluginStore Store => pluginId.Length == 0
            ? throw new InvalidOperationException("only a plugin (IRoPlugin) has a store")
            : _store ??= new PluginStore(host.KeyValues, pluginId);

        public IReadOnlyDictionary<string, string> Config => gen.Config;

        public void Npc(ContentNpcSpec npc, Func<ContentClick, ValueTask> onClick)
        {
            ArgumentNullException.ThrowIfNull(npc);
            ArgumentNullException.ThrowIfNull(onClick);
            gen.Declared.Add(new NpcDecl(npc, onClick, module, callers));
        }

        public void On<T>(Action<T> handler) where T : GameEvent
        {
            ArgumentNullException.ThrowIfNull(handler);
            gen.Subscriptions.Add(events => events.Subscribe(handler));
        }

        public void Every(TimeSpan interval, Func<ValueTask> tick)
        {
            ArgumentNullException.ThrowIfNull(tick);
            ArgumentOutOfRangeException.ThrowIfLessThan(interval, TimeSpan.FromMilliseconds(1));
            gen.Timers.Add((interval, tick, module));
        }

        public void Command(CommandSpec spec, Func<PluginCommand, ValueTask<CommandResult>> handler)
        {
            ArgumentNullException.ThrowIfNull(spec);
            ArgumentNullException.ThrowIfNull(handler);
            gen.Commands.Add(new CommandDecl(spec, handler, module, callers));
        }

        public void HookItemUse(int itemId, Func<ItemUseCall, bool> handler)
        {
            ArgumentNullException.ThrowIfNull(handler);
            gen.ItemHooks.Add(new ItemHookDecl(itemId, handler, module, callers));
        }

        public void HookSkill(int skillId, SkillHook hook)
        {
            ArgumentNullException.ThrowIfNull(hook);
            gen.SkillHooks.Add(new SkillHookDecl(skillId, hook, module, callers));
        }

        public void OnMapUnit(Action<MapUnitEvent>? entered, Action<MapUnitEvent>? leaving)
        {
            if (entered is null && leaving is null) throw new ArgumentException("entered and leaving are both null");
            gen.MapWatchers.Add(new MapWatcherDecl(entered, leaving, module));
        }

        public void Background(Func<CancellationToken, Task> work)
        {
            ArgumentNullException.ThrowIfNull(work);
            gen.Background.Add((work, module));
        }

        public void Log(string message) => host._log($"content {module}: {message}");
    }
}

/// <summary>The content host under its first name (PRD §3.2 #31): the same host as PluginHost.</summary>
public sealed class ContentRuntime(IGameApi api, IContentWorld world, Action<string>? log = null) : PluginHost(api, world, log);
