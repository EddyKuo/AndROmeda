// AuthRegistry's purge (code review RFC P0-10, optional item; local batch 33): tickets nobody took go after their 30
// seconds, as rathena's auth_db_cleanup timer drops the auth nodes that timed out (src/map/chrif.cpp:743-769).
// No server needed.
using RoServer.Modules.Network;

namespace RoServer.Integration.Tests;

public sealed class AuthRegistryTests
{
    private sealed class Clock(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void PurgeDropsOnlyTheTicketsThatRanOut()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero));
        var auth = new AuthRegistry(clock);
        var stale = auth.IssueLogin(1, 0, 0);
        auth.IssueMap(auth.IssueLogin(2, 1, 0), 20); // the map ticket and a login ticket of account 2
        Assert.Equal(3, auth.Count);
        Assert.Equal(0, auth.Purge()); // nothing ran out yet

        clock.Now += TimeSpan.FromSeconds(20);
        var fresh = auth.IssueLogin(3, 0, 0);
        clock.Now += AuthRegistry.Lifetime - TimeSpan.FromSeconds(10); // 30 s after the first three, 20 s after the last
        Assert.Equal(3, auth.Purge());
        Assert.Equal(1, auth.Count);
        Assert.Null(auth.TakeLogin(1, stale.LoginId1, stale.LoginId2, 0)); // gone
        Assert.NotNull(auth.TakeLogin(3, fresh.LoginId1, fresh.LoginId2, 0)); // still there and valid
        Assert.Equal(0, auth.Count);
    }

    [Fact]
    public void ATicketIssuedAgainIsNotPurgedWithTheOldOne()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero));
        var auth = new AuthRegistry(clock);
        auth.IssueLogin(1, 0, 0);
        clock.Now += AuthRegistry.Lifetime;
        var again = auth.IssueLogin(1, 0, 0); // the account logged in again: a new ticket under the same key
        Assert.Equal(0, auth.Purge());
        Assert.NotNull(auth.TakeLogin(1, again.LoginId1, again.LoginId2, 0));
    }
}
