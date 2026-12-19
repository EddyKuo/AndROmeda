// Plugin item use (Wave 2, docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §4.3 axis B 3). A plugin claims an
// item id; pc_useitem (Items/ItemUsePort.cs ItemUse.Use) then calls the hook where it would run the item's script, after
// every check, the use ack and the consume, which stay as they are. A hook that returns false lets the script run as
// usual. With no hook ItemUse.Use is unchanged. Written for ro_server.
using System.Collections.Frozen;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Items;

/// <summary>Runs on the player's map actor. True when the hook handled the use (the item script does not run).</summary>
public delegate bool ItemUseHook(MapInstance map, Player player, ItemData item);

public sealed class ItemUseHooks
{
    private readonly Lock _gate = new();
    /// <summary>Copy-on-write; null while empty so ItemUse.Use pays one field read.</summary>
    private volatile FrozenDictionary<int, ItemUseHook>? _hooks;

    /// <summary>One hook per item id; a second one is refused (InvalidOperationException). Dispose the result to remove it.</summary>
    public IDisposable AddHook(int itemId, ItemUseHook hook)
    {
        ArgumentNullException.ThrowIfNull(hook);
        lock (_gate)
        {
            var current = _hooks ?? FrozenDictionary<int, ItemUseHook>.Empty;
            if (current.ContainsKey(itemId)) throw new InvalidOperationException($"item {itemId} already has a plugin hook");
            _hooks = current.Append(KeyValuePair.Create(itemId, hook)).ToFrozenDictionary();
        }
        return new Registration(this, itemId, hook);
    }

    public bool IsEmpty => _hooks is null;

    /// <summary>The item has a plugin hook now.</summary>
    public bool Has(int itemId) => _hooks?.ContainsKey(itemId) == true;

    /// <summary>Calls the item's hook, if any; false when there is none or it declined.</summary>
    public bool TryRun(MapInstance map, Player player, ItemData item) =>
        _hooks is { } h && h.TryGetValue(item.Id, out var hook) && hook(map, player, item);

    private void Remove(int itemId, ItemUseHook hook)
    {
        lock (_gate)
        {
            if (_hooks is not { } h || !h.TryGetValue(itemId, out var cur) || cur != hook) return;
            var rest = h.Where(kv => kv.Key != itemId).ToList();
            _hooks = rest.Count == 0 ? null : rest.ToFrozenDictionary();
        }
    }

    private sealed class Registration(ItemUseHooks owner, int itemId, ItemUseHook hook) : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) owner.Remove(itemId, hook); }
    }
}
