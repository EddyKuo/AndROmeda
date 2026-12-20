// The guild storages the map side holds (rathena guild_storage_db, src/map/storage.cpp:32, 514-552) and
// their loading (intif_request_guild_storage -> mapif_parse_LoadGuildStorage -> intif_parse_LoadGuildStorage,
// src/map/intif.cpp:1500-1532, src/char/int_storage.cpp:106-109), commit 1c33058, GPL-3.0.
// The moves themselves are in Items/GuildStorage.cs.
using RoServer.Core.Items;
using RoServer.Core.Units;

namespace RoServer.Core.Social;

public sealed partial class GuildService
{
    private readonly Dictionary<int, GuildStorageBox> _storages = new(); // guild_storage_db
    private readonly HashSet<int> _storageLoading = new();

    /// <summary>Where guild storages and their logs are saved; the host sets its PostgreSQL store.</summary>
    public IGuildStorageStore StorageStore { get; set; } = new MemoryGuildStorageStore();

    /// <summary>guild2storage2: the storage when it was loaded. Call under the lock.</summary>
    internal GuildStorageBox? StorageBox(int guildId) => _storages.GetValueOrDefault(guildId);

    /// <summary>The loaded storage of a guild (tests and tools), null when not loaded.</summary>
    public GuildStorageBox? FindStorage(int guildId)
    {
        lock (Sync) return _storages.GetValueOrDefault(guildId);
    }

    /// <summary>
    /// intif_request_guild_storage: reads the storage, then opens it for sd on its map queue
    /// (intif_parse_LoadGuildStorage calls storage_guild_storageopen again). Call under the lock.
    /// </summary>
    internal void LoadStorage(Player sd, int guildId)
    {
        if (!_storageLoading.Add(guildId)) return; // already asked; the first answer opens it for that member
        var store = StorageStore;
        _ = Task.Run(async () =>
        {
            List<InventoryItem>? items = null;
            try { items = await store.LoadAsync(guildId); }
            catch (Exception e) { OnError(e); }
            lock (Sync)
            {
                _storageLoading.Remove(guildId);
                if (items is null || MapSearch(guildId) is not { } g) return;
                if (!_storages.ContainsKey(guildId))
                {
                    var box = new GuildStorageBox { GuildId = guildId, MaxAmount = GuildStorage.MaxFor(g, world.Data.Limits.MaxGuildStorage) };
                    for (var i = 0; i < items.Count; i++) items[i].Index = i;
                    box.Items.AddRange(items);
                    _storages[guildId] = box;
                }
            }
            OnActor(sd, _ =>
            {
                if (sd.OnMap && (sd.Character.GuildId ?? 0) == guildId) GuildStorage.Open(sd, world);
            });
        });
    }

    /// <summary>
    /// guild2storage for guild_retrieveitembound: the loaded storage, else the one read now from StorageStore. null when the
    /// guild is gone. rathena makes an empty entry with max_amount 0 when the storage was never loaded (storage.cpp:514-530),
    /// so the bound items it then hands over are lost; this reads the storage instead (deliberate deviation, local batch 29).
    /// Throws when the read failed. Never call while holding the lock.
    /// </summary>
    internal GuildStorageBox? EnsureStorage(int guildId)
    {
        lock (Sync)
        {
            if (MapSearch(guildId) is null) return null;
            if (_storages.TryGetValue(guildId, out var loaded)) return loaded;
        }
        var items = StorageStore.LoadAsync(guildId).GetAwaiter().GetResult();
        lock (Sync)
        {
            if (MapSearch(guildId) is not { } g) return null;
            if (_storages.TryGetValue(guildId, out var loaded)) return loaded; // loaded meanwhile (LoadStorage)
            var box = new GuildStorageBox { GuildId = guildId, MaxAmount = GuildStorage.MaxFor(g, world.Data.Limits.MaxGuildStorage) };
            for (var i = 0; i < items.Count; i++) items[i].Index = i;
            box.Items.AddRange(items);
            _storages[guildId] = box;
            return box;
        }
    }

    /// <summary>guild_search for code outside the lock: the guild's members with the storage open are closed (CloseStorageUsers).</summary>
    internal void CloseStorageUsers(int guildId)
    {
        lock (Sync) if (MapSearch(guildId) is { } g) CloseStorageUsers(g);
    }

    /// <summary>storage_guild_delete (guild_broken); the rows go with the guild (GuildStore.DeleteAsync). Call under the lock.</summary>
    private void DeleteStorage(int guildId) => _storages.Remove(guildId);
}
