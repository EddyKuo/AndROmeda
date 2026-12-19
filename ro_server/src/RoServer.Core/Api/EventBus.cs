// Game events (PRD §5.5): raised on the map queue that produced them,
// delivered once per subscriber in order; a throwing subscriber is logged
// and the others still run.
using RoServer.GameApi;

namespace RoServer.Core.Api;

public sealed class EventBus : IGameEvents
{
    private readonly object _gate = new();
    private readonly List<(Type Type, Action<GameEvent> Handler)> _subs = [];
    private long _seq;

    /// <summary>Errors thrown by subscribers (tests and the log read this).</summary>
    public event Action<GameEvent, Exception>? SubscriberFailed;

    public IDisposable Subscribe<T>(Action<T> handler) where T : GameEvent
    {
        var entry = (typeof(T), (Action<GameEvent>)(e => handler((T)e)));
        lock (_gate) _subs.Add(entry);
        return new Unsubscribe(() => { lock (_gate) _subs.Remove(entry); });
    }

    public T Publish<T>(T e) where T : GameEvent
    {
        var numbered = e with { Seq = Interlocked.Increment(ref _seq) };
        (Type Type, Action<GameEvent> Handler)[] subs;
        lock (_gate) subs = [.. _subs];
        foreach (var (type, handler) in subs)
        {
            if (!type.IsInstanceOfType(numbered)) continue;
            try { handler(numbered); }
            catch (Exception ex) { SubscriberFailed?.Invoke(numbered, ex); }
        }
        return (T)numbered;
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        private Action? _action = action;
        public void Dispose() => Interlocked.Exchange(ref _action, null)?.Invoke();
    }
}
