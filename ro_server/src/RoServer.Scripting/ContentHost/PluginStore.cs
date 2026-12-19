// The key / value store of the L2 plugins (IPluginContext.Store, Game API 0.55; 917-plugin-platform-architecture.md §9 item 4):
// one backend for the host (IPluginKeyValues: plugin_kv in PostgreSQL on a server, MemoryPluginKeyValues in tests and
// without a database), and per plugin a PluginStore that checks the arguments and adds the plugin id. The backend lives
// in the host, not in the plugin's AssemblyLoadContext, so the values outlive a reload and an unload. Written for ro_server.
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using RoServer.GameApi;

namespace RoServer.Scripting.ContentHost;

/// <summary>Where the plugins' values are kept (RoServer.Modules.Persistence's PluginKvStore on a server).</summary>
public interface IPluginKeyValues
{
    Task<string?> GetAsync(string pluginId, PluginStoreScope scope, int ownerId, string key);
    Task SetAsync(string pluginId, PluginStoreScope scope, int ownerId, string key, string json);
    Task<bool> DeleteAsync(string pluginId, PluginStoreScope scope, int ownerId, string key);
    Task<IReadOnlyList<KeyValuePair<string, string>>> ListAsync(string pluginId, PluginStoreScope scope, int ownerId);
}

/// <summary>Values in memory, for tests and a host without a database (gone with the process).</summary>
public sealed class MemoryPluginKeyValues : IPluginKeyValues
{
    private readonly ConcurrentDictionary<(string Plugin, PluginStoreScope Scope, int Owner, string Key), string> _values = new();

    private static string Plugin(string id) => id.ToLowerInvariant(); // plugin ids are compared without case (PluginHost.Check)

    public Task<string?> GetAsync(string pluginId, PluginStoreScope scope, int ownerId, string key) =>
        Task.FromResult(_values.TryGetValue((Plugin(pluginId), scope, ownerId, key), out var v) ? v : null);

    public Task SetAsync(string pluginId, PluginStoreScope scope, int ownerId, string key, string json)
    {
        _values[(Plugin(pluginId), scope, ownerId, key)] = json;
        return Task.CompletedTask;
    }

    public Task<bool> DeleteAsync(string pluginId, PluginStoreScope scope, int ownerId, string key) =>
        Task.FromResult(_values.TryRemove((Plugin(pluginId), scope, ownerId, key), out _));

    public Task<IReadOnlyList<KeyValuePair<string, string>>> ListAsync(string pluginId, PluginStoreScope scope, int ownerId)
    {
        var id = Plugin(pluginId);
        IReadOnlyList<KeyValuePair<string, string>> list = [.. _values.Where(kv => kv.Key.Plugin == id && kv.Key.Scope == scope && kv.Key.Owner == ownerId)
            .Select(kv => KeyValuePair.Create(kv.Key.Key, kv.Value)).OrderBy(kv => kv.Key, StringComparer.Ordinal)];
        return Task.FromResult(list);
    }

    /// <summary>A character's values go with the character (PluginKvStore does it in the character's delete).</summary>
    public void DeleteCharacter(int charId)
    {
        foreach (var k in _values.Keys.Where(k => k.Scope == PluginStoreScope.Character && k.Owner == charId)) _values.TryRemove(k, out _);
    }
}

/// <summary>One plugin's view of the backend: checks the key, the owner and the value, and adds the plugin id.</summary>
public sealed class PluginStore(IPluginKeyValues backend, string pluginId) : IPluginStore
{
    public const int KeyLength = 64;
    public const int ValueBytes = 65_536;

    public static void CheckKey(PluginStoreScope scope, int ownerId, string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length > KeyLength) throw new ArgumentException($"a key is 1..{KeyLength} characters", nameof(key));
        if (!Enum.IsDefined(scope)) throw new ArgumentException($"unknown scope {scope}", nameof(scope));
        if (scope == PluginStoreScope.Server ? ownerId != 0 : ownerId <= 0)
            throw new ArgumentException(scope == PluginStoreScope.Server ? "a server value has owner 0" : $"a {scope} value needs its id as owner", nameof(ownerId));
    }

    public static void CheckValue(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (Encoding.UTF8.GetByteCount(json) > ValueBytes) throw new ArgumentException($"a value is at most {ValueBytes} bytes", nameof(json));
        try { using var _ = JsonDocument.Parse(json); }
        catch (JsonException ex) { throw new ArgumentException($"the value is not JSON: {ex.Message}", nameof(json), ex); }
    }

    public Task<string?> GetAsync(PluginStoreScope scope, int ownerId, string key)
    {
        CheckKey(scope, ownerId, key);
        return backend.GetAsync(pluginId, scope, ownerId, key);
    }

    public Task SetAsync(PluginStoreScope scope, int ownerId, string key, string json)
    {
        CheckKey(scope, ownerId, key);
        CheckValue(json);
        return backend.SetAsync(pluginId, scope, ownerId, key, json);
    }

    public Task<bool> DeleteAsync(PluginStoreScope scope, int ownerId, string key)
    {
        CheckKey(scope, ownerId, key);
        return backend.DeleteAsync(pluginId, scope, ownerId, key);
    }

    public Task<IReadOnlyList<KeyValuePair<string, string>>> ListAsync(PluginStoreScope scope, int ownerId)
    {
        CheckKey(scope, ownerId, "-");
        return backend.ListAsync(pluginId, scope, ownerId);
    }
}
