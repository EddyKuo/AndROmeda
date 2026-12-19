// Plugin skill classes (Wave 2, docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §4.3 axis B 3). A plugin puts
// its own SkillImpl in front of the built-in one (Skills/SkillImpl.cs SkillImpls); SkillImpls.Get returns it until the
// registration is disposed. With no hook the lookup is the frozen built-in table, unchanged. Written for ro_server.
using System.Collections.Frozen;

namespace RoServer.Core.Skills;

public static class SkillHooks
{
    private static readonly Lock Gate = new();
    /// <summary>Copy-on-write; null while no plugin has a hook, so the map actors read the built-in table directly.</summary>
    private static volatile FrozenDictionary<int, SkillImpl>? _hooks;

    /// <summary>
    /// Makes SkillImpls.Get(impl.SkillId) return impl. One hook per skill: a second one for the same id is refused
    /// (InvalidOperationException) so two plugins cannot silently take the same skill. Dispose the result to remove it.
    /// The built-in class stays reachable through SkillImpls.BuiltIn.
    /// </summary>
    public static IDisposable Add(SkillImpl impl)
    {
        ArgumentNullException.ThrowIfNull(impl);
        lock (Gate)
        {
            var current = _hooks ?? FrozenDictionary<int, SkillImpl>.Empty;
            if (current.ContainsKey(impl.SkillId)) throw new InvalidOperationException($"skill {impl.SkillId} already has a plugin hook");
            _hooks = current.Append(KeyValuePair.Create(impl.SkillId, impl)).ToFrozenDictionary();
        }
        return new Registration(impl);
    }

    /// <summary>The ids that have a plugin hook now.</summary>
    public static IReadOnlyCollection<int> Hooked => (IReadOnlyCollection<int>?)_hooks?.Keys ?? [];

    internal static bool TryGet(int skillId, out SkillImpl impl)
    {
        if (_hooks is { } h && h.TryGetValue(skillId, out impl!)) return true;
        impl = null!;
        return false;
    }

    private static void Remove(SkillImpl impl)
    {
        lock (Gate)
        {
            if (_hooks is not { } h || !h.TryGetValue(impl.SkillId, out var cur) || !ReferenceEquals(cur, impl)) return;
            var rest = h.Where(kv => kv.Key != impl.SkillId).ToList();
            _hooks = rest.Count == 0 ? null : rest.ToFrozenDictionary();
        }
    }

    private sealed class Registration(SkillImpl impl) : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) Remove(impl); }
    }
}
