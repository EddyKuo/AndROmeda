// Where parties and friend lists are saved: the char server's part of
// int_party.cpp (inter_party_tosql, inter_party_fromsql) and char.cpp friends
// (char_mmo_char_fromsql/tosql friends, chrif_removefriend), rathena commit
// 1c33058. Host implements it with PostgreSQL (Persistence/SocialStore.cs);
// InMemorySocialStore serves tests and servers without a database.
using System.Collections.Concurrent;

namespace RoServer.Core.Social;

/// <summary>A party as stored: the party row and its member characters.</summary>
public sealed record StoredParty(int PartyId, string Name, int Exp, int Item, int LeaderAccountId, int LeaderCharId,
    IReadOnlyList<StoredPartyMember> Members);

/// <summary>A member as inter_party_fromsql reads it from the char table.</summary>
public sealed record StoredPartyMember(int AccountId, int CharId, string Name, int Class, int BaseLevel, string LastMap);

public interface ISocialStore
{
    /// <summary>PS_CREATE | PS_ADDMEMBER: a new party with its leader; null when the name is taken.</summary>
    Task<int?> CreatePartyAsync(string name, int exp, int item, int leaderAccountId, int leaderCharId);
    /// <summary>inter_party_fromsql; null when there is no such party.</summary>
    Task<StoredParty?> LoadPartyAsync(int partyId);
    /// <summary>search_partyname: true when a party with this name exists.</summary>
    Task<bool> PartyNameExistsAsync(string name);
    /// <summary>PS_ADDMEMBER / PS_DELMEMBER: "char".party_id of one character (0 leaves).</summary>
    Task SetCharPartyAsync(int charId, int partyId);
    /// <summary>PS_BASIC: exp and item options.</summary>
    Task SavePartyOptionsAsync(int partyId, int exp, int item);
    /// <summary>PS_LEADER.</summary>
    Task SavePartyLeaderAsync(int partyId, int leaderAccountId, int leaderCharId);
    /// <summary>PS_BREAK: every member leaves, the row is deleted.</summary>
    Task BreakPartyAsync(int partyId);
    /// <summary>"char".disable_partyinvite (clif_parse_PartyTick).</summary>
    Task SetDisablePartyInviteAsync(int charId, bool disabled);
    Task<bool> GetDisablePartyInviteAsync(int charId);

    /// <summary>The friend list of a character, in list order.</summary>
    Task<IReadOnlyList<FriendEntry>> LoadFriendsAsync(int charId);
    Task AddFriendAsync(int charId, int friendCharId);
    /// <summary>Removes friendCharId from the list of charId (chrif_removefriend when charId is offline).</summary>
    Task RemoveFriendAsync(int charId, int friendCharId);
}

/// <summary>Keeps everything in memory (unit tests, servers started without a database).</summary>
public sealed class InMemorySocialStore : ISocialStore
{
    private readonly object _gate = new();
    private int _nextParty;
    private readonly Dictionary<int, (string Name, int Exp, int Item, int LeaderAid, int LeaderCid)> _parties = new();
    private readonly Dictionary<int, int> _charParty = new();
    private readonly Dictionary<int, StoredPartyMember> _chars = new();
    private readonly ConcurrentDictionary<int, bool> _refuse = new();
    private readonly Dictionary<int, List<int>> _friends = new();

    /// <summary>Tells the store about a character (name, class, level, map) so party loads can list it.</summary>
    public void RememberChar(StoredPartyMember c) { lock (_gate) _chars[c.CharId] = c; }

    public Task<int?> CreatePartyAsync(string name, int exp, int item, int leaderAccountId, int leaderCharId)
    {
        lock (_gate)
        {
            if (_parties.Values.Any(p => p.Name == name)) return Task.FromResult<int?>(null);
            var id = ++_nextParty;
            _parties[id] = (name, exp, item, leaderAccountId, leaderCharId);
            _charParty[leaderCharId] = id;
            return Task.FromResult<int?>(id);
        }
    }

    public Task<StoredParty?> LoadPartyAsync(int partyId)
    {
        lock (_gate)
        {
            if (!_parties.TryGetValue(partyId, out var p)) return Task.FromResult<StoredParty?>(null);
            var members = _charParty.Where(kv => kv.Value == partyId)
                .Select(kv => _chars.TryGetValue(kv.Key, out var c) ? c : new StoredPartyMember(0, kv.Key, "", 0, 1, ""))
                .ToList();
            return Task.FromResult<StoredParty?>(new StoredParty(partyId, p.Name, p.Exp, p.Item, p.LeaderAid, p.LeaderCid, members));
        }
    }

    public Task<bool> PartyNameExistsAsync(string name) { lock (_gate) return Task.FromResult(_parties.Values.Any(p => p.Name == name)); }

    public Task SetCharPartyAsync(int charId, int partyId)
    {
        lock (_gate)
        {
            if (partyId == 0) _charParty.Remove(charId);
            else _charParty[charId] = partyId;
        }
        return Task.CompletedTask;
    }

    public Task SavePartyOptionsAsync(int partyId, int exp, int item)
    {
        lock (_gate) if (_parties.TryGetValue(partyId, out var p)) _parties[partyId] = p with { Exp = exp, Item = item };
        return Task.CompletedTask;
    }

    public Task SavePartyLeaderAsync(int partyId, int leaderAccountId, int leaderCharId)
    {
        lock (_gate) if (_parties.TryGetValue(partyId, out var p)) _parties[partyId] = p with { LeaderAid = leaderAccountId, LeaderCid = leaderCharId };
        return Task.CompletedTask;
    }

    public Task BreakPartyAsync(int partyId)
    {
        lock (_gate)
        {
            foreach (var cid in _charParty.Where(kv => kv.Value == partyId).Select(kv => kv.Key).ToList()) _charParty.Remove(cid);
            _parties.Remove(partyId);
        }
        return Task.CompletedTask;
    }

    public Task SetDisablePartyInviteAsync(int charId, bool disabled) { _refuse[charId] = disabled; return Task.CompletedTask; }
    public Task<bool> GetDisablePartyInviteAsync(int charId) => Task.FromResult(_refuse.GetValueOrDefault(charId));

    public Task<IReadOnlyList<FriendEntry>> LoadFriendsAsync(int charId)
    {
        lock (_gate)
        {
            IReadOnlyList<FriendEntry> list = _friends.TryGetValue(charId, out var ids)
                ? ids.Select(id => _chars.TryGetValue(id, out var c) ? new FriendEntry(c.AccountId, c.CharId, c.Name) : null)
                    .OfType<FriendEntry>().ToList()
                : [];
            return Task.FromResult(list);
        }
    }

    public Task AddFriendAsync(int charId, int friendCharId)
    {
        lock (_gate)
        {
            if (!_friends.TryGetValue(charId, out var ids)) _friends[charId] = ids = [];
            if (!ids.Contains(friendCharId)) ids.Add(friendCharId);
        }
        return Task.CompletedTask;
    }

    public Task RemoveFriendAsync(int charId, int friendCharId)
    {
        lock (_gate) if (_friends.TryGetValue(charId, out var ids)) ids.Remove(friendCharId);
        return Task.CompletedTask;
    }
}
