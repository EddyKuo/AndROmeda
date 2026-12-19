// A8: events reach each subscriber once, in order, and a failing subscriber
// does not stop the others.
using RoServer.Core.Api;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class EventTests
{
    [Fact]
    public void DeliveredOnceInOrderWithSequenceNumbers()
    {
        var bus = new EventBus();
        var got = new List<GameEvent>();
        using var sub = bus.Subscribe<GameEvent>(got.Add);
        bus.Publish(new PlayerLogin(1, 2, "a"));
        bus.Publish(new PlayerMapLoaded(1, "prontera", 1, 2));
        bus.Publish(new PlayerLogout(1, 2, "a"));
        Assert.Equal([typeof(PlayerLogin), typeof(PlayerMapLoaded), typeof(PlayerLogout)], got.Select(e => e.GetType()));
        Assert.Equal([1L, 2L, 3L], got.Select(e => e.Seq));
    }

    [Fact]
    public void FilteredByTypeAndStoppedByDispose()
    {
        var bus = new EventBus();
        var logins = 0;
        var sub = bus.Subscribe<PlayerLogin>(_ => logins++);
        bus.Publish(new PlayerLogout(1, 2, "a"));
        bus.Publish(new PlayerLogin(1, 2, "a"));
        sub.Dispose();
        sub.Dispose();
        bus.Publish(new PlayerLogin(1, 2, "a"));
        Assert.Equal(1, logins);
    }

    [Fact]
    public void AThrowingSubscriberDoesNotStopTheOthers()
    {
        var bus = new EventBus();
        var failures = new List<Exception>();
        bus.SubscriberFailed += (_, ex) => failures.Add(ex);
        var after = 0;
        using var a = bus.Subscribe<PlayerLogin>(_ => throw new InvalidOperationException("boom"));
        using var b = bus.Subscribe<PlayerLogin>(_ => after++);
        bus.Publish(new PlayerLogin(1, 2, "a"));
        Assert.Equal(1, after);
        Assert.Single(failures);
    }
}
