// Hand-off between login, char and map inside one process: login issues two
// random ids, char checks them on CH_ENTER; char issues a map ticket that the
// map server checks on CZ_ENTER2. rathena does the same through auth_db
// (upstream/rathena/src/login/login.cpp login_add_auth_node,
// upstream/rathena/src/char/char.cpp char_auth_ok). A ticket nobody took is dropped by Purge, which
// GameServer runs every 30 seconds like rathena's auth_db_cleanup timer (src/map/chrif.cpp:743-769, 1968).
using System.Collections.Concurrent;
using System.Security.Cryptography;
using RoServer.Bootstrap;

namespace RoServer.Modules.Network;

public sealed record LoginTicket(int AccountId, uint LoginId1, uint LoginId2, byte Sex, int GroupId, DateTimeOffset Expires);
public sealed record MapTicket(int AccountId, int CharId, uint LoginId1, uint LoginId2, byte Sex, int GroupId, DateTimeOffset Expires);

public sealed class AuthRegistry(TimeProvider? clock = null)
{
    /// <summary>How long a ticket stays valid; also how often GameServer purges (rathena's AUTH_TIMEOUT is 30 s, char.hpp:222).</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    /// <summary>The wall clock of the tickets, also the login and char servers' time(nullptr).</summary>
    public TimeProvider Clock => _clock;
    private readonly ConcurrentDictionary<int, LoginTicket> _login = new();
    private readonly ConcurrentDictionary<int, MapTicket> _map = new();

    public LoginTicket IssueLogin(int accountId, byte sex, int groupId)
    {
        var ticket = new LoginTicket(accountId, NonZero(), NonZero(), sex, groupId, Now + Lifetime);
        _login[accountId] = ticket;
        return ticket;
    }

    public LoginTicket? TakeLogin(int accountId, uint id1, uint id2, byte sex)
    {
        if (!_login.TryRemove(accountId, out var t)) return null;
        return t.LoginId1 == id1 && t.LoginId2 == id2 && t.Sex == sex && t.Expires > Now ? t : null;
    }

    public MapTicket IssueMap(LoginTicket login, int charId)
    {
        var ticket = new MapTicket(login.AccountId, charId, login.LoginId1, login.LoginId2, login.Sex, login.GroupId, Now + Lifetime);
        _map[login.AccountId] = ticket;
        return ticket;
    }

    public MapTicket? TakeMap(int accountId, int charId, uint loginId1, byte sex)
    {
        if (!_map.TryRemove(accountId, out var t)) return null;
        return t.CharId == charId && t.LoginId1 == loginId1 && t.Sex == sex && t.Expires > Now ? t : null;
    }

    /// <summary>A returning map player (CZ_RESTART to char select) re-enters char without logging in again.</summary>
    public LoginTicket Reissue(MapTicket map)
    {
        var ticket = new LoginTicket(map.AccountId, map.LoginId1, map.LoginId2, map.Sex, map.GroupId, Now + Lifetime);
        _login[map.AccountId] = ticket;
        return ticket;
    }

    private DateTimeOffset Now => _clock.GetUtcNow();

    /// <summary>Tickets waiting to be taken (login and map).</summary>
    public int Count => _login.Count + _map.Count;

    /// <summary>
    /// Drops the tickets that ran out without being taken (a client that never came on to char or map). A ticket
    /// issued again meanwhile has another value and stays (TryRemove of the pair). Returns how many went.
    /// </summary>
    public int Purge()
    {
        var now = Now;
        var removed = 0;
        foreach (var kv in _login)
            if (kv.Value.Expires <= now && _login.TryRemove(kv)) removed++;
        foreach (var kv in _map)
            if (kv.Value.Expires <= now && _map.TryRemove(kv)) removed++;
        return removed;
    }

    private static uint NonZero()
    {
        uint v;
        do v = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4)); while (v == 0);
        return v;
    }
}
