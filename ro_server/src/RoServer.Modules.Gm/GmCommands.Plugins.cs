// @plugins, @loadplugin, @reloadplugin, @unloadplugin (Game API 0.55, 917-plugin-platform-architecture.md §11): the L2 plugin
// folders of plugins/ through IPluginAdmin (PluginHost.ReloadPluginAsync / UnloadPluginAsync on the server). rathena has
// no plugins, so these are ro_server's own commands: AtCommandNames.RoServerOnly lets groups.yml grant them by name, and
// who may use them is checked like @reloadnpcfile (NpcFileAllowed: the GM's group in groups.yml, GM 99 without it, the server, MCP admin). They are not
// listed by @commands. Written for ro_server.
using RoServer.Bootstrap;
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>The plugin folders of the server; null when the server loads no plugins (set by GameServer).</summary>
    public IPluginAdmin? Plugins { get; set; }

    private async Task<Result> PluginCommandAsync(CallContext ctx, string command, string typed, string message)
    {
        if (!NpcFileAllowed(ctx, command, typed)) return new(false, M(246)); // Your GM level doesn't authorize you to perform this action.
        if (Plugins is not { Directory: not null } plugins) return new(false, "Plugins are off on this server (Plugins.Enabled, plugins folder).");
        var loaded = plugins.Loaded;
        if (command == "plugins")
        {
            if (loaded.Count == 0) return new(true, $"No plugin is loaded from {plugins.Directory}.");
            return new(true, string.Join('\n', [$"Plugins loaded from {plugins.Directory}:",
                .. loaded.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => $"{kv.Key}: {string.Join(", ", kv.Value)}")]));
        }
        var folder = message.Trim();
        if (folder.Length == 0) return new(false, $"Usage: @{command} <plugin folder>");
        if (folder.IndexOfAny(['/', '\\', ':']) >= 0 || folder is "." or "..") return new(false, $"'{folder}' is not a folder of {plugins.Directory}.");
        var isLoaded = loaded.ContainsKey(folder);
        switch (command)
        {
            case "unloadplugin":
                return await plugins.UnloadAsync(folder) ? new(true, $"Plugin '{folder}' unloaded.") : new(false, $"Plugin '{folder}' is not loaded.");
            case "loadplugin" when isLoaded:
                return new(false, $"Plugin '{folder}' is already loaded (use @reloadplugin).");
            case "reloadplugin" when !isLoaded:
                return new(false, $"Plugin '{folder}' is not loaded (use @loadplugin).");
        }
        var errors = await plugins.LoadAsync(folder);
        if (errors is not null)
            return new(false, string.Join('\n', [$"Plugin '{folder}' could not be {(isLoaded ? "reloaded; the running version stays" : "loaded")}:", .. errors]));
        if (!plugins.Loaded.ContainsKey(folder)) return new(isLoaded, isLoaded ? $"Plugin '{folder}' has no DLL any more and was unloaded." : $"Plugin '{folder}' has no DLL.");
        return new(true, $"Plugin '{folder}' {(isLoaded ? "reloaded" : "loaded")}.");
    }
}
