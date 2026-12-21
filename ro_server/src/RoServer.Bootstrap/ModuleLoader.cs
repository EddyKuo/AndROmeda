// Finds and creates the L1 modules the configuration turns on (docs/9-archive/91-plans/917-plugin-platform-architecture.md
// §3.2, §6.2, §9 item 2; code review §5 Wave 3), so RoServer.Host no longer names RoServer.Modules.Mcp. A module is an
// assembly with [assembly: RoServerModule(id, type)]: the RoServer.Modules.*.dll the program was built with (in its
// deps.json; a build with -p:EnableMcp=false has no RoServer.Modules.Mcp.dll, so "mcp" is then reported missing) and the
// DLLs of ServerConfig.ModulesPath. L1 modules load into the default context and stay until the process ends. A module
// that is turned on but fails to load or construct stops the start (fail fast); one that is not there is reported.
// Written for ro_server.
using System.Reflection;
using System.Runtime.Loader;

namespace RoServer.Bootstrap;

public static class ModuleLoader
{
    /// <summary>The module ids found and where they come from (assembly name).</summary>
    public static IReadOnlyDictionary<string, RoServerModuleAttribute> Discover(string baseDirectory, string? extraDirectory, Action<string>? log = null)
    {
        var found = new Dictionary<string, RoServerModuleAttribute>(StringComparer.OrdinalIgnoreCase);
        foreach (var asm in Candidates(baseDirectory, extraDirectory, log))
            foreach (var a in asm.GetCustomAttributes<RoServerModuleAttribute>())
                if (!found.TryAdd(a.Id, a))
                    throw new InvalidOperationException($"module '{a.Id}' is declared by {found[a.Id].Type.Assembly.GetName().Name} and {asm.GetName().Name}");
        return found;
    }

    /// <summary>Creates the enabled modules (in the order given). Missing ones are logged and left out.</summary>
    public static IReadOnlyList<IRoServerModule> Create(ServerConfig config, IEnumerable<string> enabled, Action<string> log)
    {
        var ids = enabled.ToList();
        return ids.Count == 0 ? [] : Create(config, ids, Discover(AppContext.BaseDirectory, config.Resolve(config.ModulesPath), log), log);
    }

    public static IReadOnlyList<IRoServerModule> Create(ServerConfig config, IEnumerable<string> enabled,
        IReadOnlyDictionary<string, RoServerModuleAttribute> available, Action<string> log)
    {
        var modules = new List<IRoServerModule>();
        try
        {
            foreach (var id in enabled) Add(id);
        }
        catch
        {
            // R7-5: the ones made before the failing one are disposed (the MCP module installs its console log ring)
            modules.Reverse();
            HostLifetime.DisposeAllAsync(modules.Select(m => (m.Id, (IAsyncDisposable)m)), log).GetAwaiter().GetResult();
            throw;
        }
        return modules;

        void Add(string id)
        {
            if (!available.TryGetValue(id, out var a))
            {
                log(id == "mcp"
                    ? "mcp: not in this build (published with -p:EnableMcp=false)"
                    : $"module {id}: turned on but no assembly declares it");
                return;
            }
            if (!typeof(IRoServerModule).IsAssignableFrom(a.Type))
                throw new InvalidOperationException($"module '{id}': {a.Type.FullName} is not an IRoServerModule");
            var withConfig = a.Type.GetConstructor([typeof(ServerConfig)]);
            var module = withConfig is not null
                ? (IRoServerModule)withConfig.Invoke([config])
                : (IRoServerModule)(Activator.CreateInstance(a.Type)
                    ?? throw new InvalidOperationException($"module '{id}': {a.Type.FullName} has no (ServerConfig) or parameterless constructor"));
            modules.Add(module);
        }
    }

    private static IEnumerable<Assembly> Candidates(string baseDirectory, string? extraDirectory, Action<string>? log)
    {
        // the program's own modules: resolved by name through its deps.json, like any referenced assembly
        foreach (var file in Directory.Exists(baseDirectory) ? Directory.GetFiles(baseDirectory, "RoServer.Modules.*.dll").Order(StringComparer.OrdinalIgnoreCase) : Enumerable.Empty<string>())
        {
            Assembly? asm = null;
            try { asm = AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(Path.GetFileNameWithoutExtension(file))); }
            catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException)
            {
                log?.Invoke($"modules: {Path.GetFileName(file)} is not part of this build ({ex.GetType().Name}); skipped");
            }
            if (asm is not null) yield return asm;
        }
        if (extraDirectory is null || !Directory.Exists(extraDirectory)) yield break;
        foreach (var file in Directory.GetFiles(extraDirectory, "*.dll").Order(StringComparer.OrdinalIgnoreCase))
            yield return AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(file)); // fail fast: a broken L1 DLL stops the start
    }
}
