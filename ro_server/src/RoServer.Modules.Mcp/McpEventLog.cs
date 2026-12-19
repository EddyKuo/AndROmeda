// The event side of the server MCP (PRD §11.1 wait_event): every Game API event
// goes into a bounded log so a tool call can wait for the next one after a cursor,
// the same model as the client's wait_event (docs/2-dev/21-client/214-mcp-control.md §3).
using System.Reflection;
using System.Text.Json.Serialization;
using RoServer.GameApi;

namespace RoServer.Modules.Mcp;

public sealed class McpEventLog : IDisposable
{
    public sealed record Waited(string Status, GameEvent? Event, long LastSeq);

    private static readonly Dictionary<Type, string> Names = typeof(GameEvent)
        .GetCustomAttributes<JsonDerivedTypeAttribute>()
        .ToDictionary(a => a.DerivedType, a => (string)a.TypeDiscriminator!);

    private readonly object _gate = new();
    private readonly LinkedList<GameEvent> _events = new();
    private readonly int _capacity;
    private readonly IDisposable _sub;
    private TaskCompletionSource _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _evictedUpTo;

    public McpEventLog(IGameEvents events, int capacity = 4096)
    {
        _capacity = capacity;
        _sub = events.Subscribe<GameEvent>(Add);
    }

    /// <summary>The API name of an event ("Player.Died").</summary>
    public static string NameOf(GameEvent e) => Names.GetValueOrDefault(e.GetType(), e.GetType().Name);

    public static IReadOnlyCollection<string> KnownTypes => Names.Values;

    public long LastSeq { get { lock (_gate) return _events.Last?.Value.Seq ?? _evictedUpTo; } }

    private void Add(GameEvent e)
    {
        TaskCompletionSource wake;
        lock (_gate)
        {
            _events.AddLast(e);
            while (_events.Count > _capacity)
            {
                _evictedUpTo = _events.First!.Value.Seq;
                _events.RemoveFirst();
            }
            wake = _changed;
            _changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        wake.TrySetResult();
    }

    /// <summary>
    /// The first event after afterSeq whose type is in types (all when empty) and, when charId is set, that
    /// concerns that character. Status: found, timeout, or evicted (the cursor is older than the log).
    /// </summary>
    public async Task<Waited> WaitAsync(long afterSeq, IReadOnlyCollection<string>? types, int? charId, TimeSpan timeout, CancellationToken ct = default)
    {
        var until = DateTime.UtcNow + timeout;
        while (true)
        {
            Task changed;
            lock (_gate)
            {
                if (afterSeq < _evictedUpTo) return new("evicted", null, _events.Last?.Value.Seq ?? _evictedUpTo);
                foreach (var e in _events)
                    if (e.Seq > afterSeq && (types is null || types.Count == 0 || types.Contains(NameOf(e))) && (charId is null || Concerns(e, charId.Value)))
                        return new("found", e, e.Seq);
                changed = _changed.Task;
            }
            var left = until - DateTime.UtcNow;
            if (left <= TimeSpan.Zero) return new("timeout", null, LastSeq);
            await Task.WhenAny(changed, Task.Delay(left, ct));
            ct.ThrowIfCancellationRequested();
        }
    }

    private static bool Concerns(GameEvent e, int charId) => e switch
    {
        PlayerLogin x => x.CharId == charId,
        PlayerLogout x => x.CharId == charId,
        PlayerMapLoaded x => x.CharId == charId,
        PlayerDied x => x.CharId == charId,
        PlayerKilledPlayer x => x.CharId == charId || x.VictimCharId == charId,
        PlayerKilledMonster x => x.CharId == charId,
        PlayerBaseLevelUp x => x.CharId == charId,
        PlayerJobLevelUp x => x.CharId == charId,
        _ => e.GetType().GetProperty("CharId")?.GetValue(e) is int id && id == charId,
    };

    public void Dispose() => _sub.Dispose();
}
