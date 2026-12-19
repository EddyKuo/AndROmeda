// Test hook for the permission sync guard (GameApi.Tests PermissionSyncTests): the operation names the Game API checks
// with Permissions.Allowed (ApiServiceBase.Denied) while a recording is open on the current async flow. With no
// recording open nothing is kept, so the server never pays more than one AsyncLocal read per check.
namespace RoServer.Core.Api;

public static class PermissionTrace
{
    private static readonly AsyncLocal<List<string>?> Current = new();

    /// <summary>Starts recording the checked operation names on this async flow; dispose to stop.</summary>
    public static Recording Record() => new();

    internal static void Checked(string operation)
    {
        if (Current.Value is { } list)
            lock (list) list.Add(operation);
    }

    public sealed class Recording : IDisposable
    {
        private readonly List<string>? _outer = Current.Value;
        private readonly List<string> _list = [];

        internal Recording() => Current.Value = _list;

        /// <summary>The names checked so far, in order.</summary>
        public IReadOnlyList<string> Checks
        {
            get { lock (_list) return _list.ToList(); }
        }

        public void Dispose() => Current.Value = _outer;
    }
}
