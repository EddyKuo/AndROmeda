// The L2 plugins' key / value store in table plugin_kv (db/migrations/0022_plugin_kv.sql), for the plugin host's
// IPluginContext.Store (RoServer.Scripting/ContentHost/PluginStore.cs, Game API 0.55). Written for ro_server: rathena
// has no plugins. PluginStore has checked the key, the owner and the JSON before a call gets here.
using Dapper;
using RoServer.GameApi;
using RoServer.Scripting.ContentHost;

namespace RoServer.Modules.Persistence;

public sealed class PluginKvStore(Db db) : IPluginKeyValues
{
    /// <summary>Plugin ids are compared without case (PluginHost), so the rows use the lower-case id.</summary>
    private static string Id(string pluginId) => pluginId.ToLowerInvariant();

    public async Task<string?> GetAsync(string pluginId, PluginStoreScope scope, int ownerId, string key)
    {
        await using var c = await db.OpenAsync();
        return await c.QuerySingleOrDefaultAsync<string?>(
            "SELECT value::text FROM plugin_kv WHERE plugin_id = @id AND scope = @scope AND owner_id = @ownerId AND key = @key",
            new { id = Id(pluginId), scope = (short)scope, ownerId, key });
    }

    public async Task SetAsync(string pluginId, PluginStoreScope scope, int ownerId, string key, string json)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync(
            "INSERT INTO plugin_kv (plugin_id, scope, owner_id, key, value) VALUES (@id, @scope, @ownerId, @key, @json::json) " +
            "ON CONFLICT (plugin_id, scope, owner_id, key) DO UPDATE SET value = EXCLUDED.value, updated_at = now()",
            new { id = Id(pluginId), scope = (short)scope, ownerId, key, json });
    }

    public async Task<bool> DeleteAsync(string pluginId, PluginStoreScope scope, int ownerId, string key)
    {
        await using var c = await db.OpenAsync();
        return await c.ExecuteAsync(
            "DELETE FROM plugin_kv WHERE plugin_id = @id AND scope = @scope AND owner_id = @ownerId AND key = @key",
            new { id = Id(pluginId), scope = (short)scope, ownerId, key }) > 0;
    }

    public async Task<IReadOnlyList<KeyValuePair<string, string>>> ListAsync(string pluginId, PluginStoreScope scope, int ownerId)
    {
        await using var c = await db.OpenAsync();
        var rows = await c.QueryAsync<(string Key, string Value)>(
            "SELECT key, value::text FROM plugin_kv WHERE plugin_id = @id AND scope = @scope AND owner_id = @ownerId ORDER BY key COLLATE \"C\"",
            new { id = Id(pluginId), scope = (short)scope, ownerId });
        return [.. rows.Select(r => KeyValuePair.Create(r.Key, r.Value))];
    }
}
