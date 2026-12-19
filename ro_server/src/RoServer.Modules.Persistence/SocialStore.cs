// Parties and friend lists in PostgreSQL (db/migrations/0007_parties_and_friends.sql).
// Ported from rathena src/char/int_party.cpp (commit 1c33058), GPL-3.0:
// inter_party_tosql 118-189 (PS_CREATE, PS_BASIC, PS_LEADER, PS_ADDMEMBER, PS_DELMEMBER,
// PS_BREAK), inter_party_fromsql 192-261, search_partyname 282-298; friends as
// char.cpp char_mmo_char_fromsql / char_mmo_char_tosql keep them and chrif_removefriend.
using Dapper;
using RoServer.Core.Social;

namespace RoServer.Modules.Persistence;

public sealed class SocialStore(Db db) : ISocialStore
{
    private sealed record PartyRow(int PartyId, string Name, short Exp, short Item, int LeaderId, int LeaderChar);
    private sealed record MemberRow(int AccountId, int CharId, string Name, short BaseLevel, string LastMap, short Class);
    private sealed record FriendRow(int AccountId, int CharId, string Name);

    public async Task<int?> CreatePartyAsync(string name, int exp, int item, int leaderAccountId, int leaderCharId)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        var id = await c.ExecuteScalarAsync<int?>(
            """
            INSERT INTO party (name, exp, item, leader_id, leader_char) VALUES (@name, @exp, @item, @leaderAccountId, @leaderCharId)
            ON CONFLICT (name) DO NOTHING RETURNING party_id
            """, new { name, exp = (short)exp, item = (short)item, leaderAccountId, leaderCharId }, tx);
        if (id is null) return null;
        await c.ExecuteAsync("UPDATE \"char\" SET party_id = @id WHERE account_id = @leaderAccountId AND char_id = @leaderCharId",
            new { id, leaderAccountId, leaderCharId }, tx);
        await tx.CommitAsync();
        return id;
    }

    public async Task<StoredParty?> LoadPartyAsync(int partyId)
    {
        await using var c = await db.OpenAsync();
        var p = await c.QuerySingleOrDefaultAsync<PartyRow>(
            "SELECT party_id, name, exp, item, leader_id, leader_char FROM party WHERE party_id = @partyId", new { partyId });
        if (p is null) return null;
        var members = (await c.QueryAsync<MemberRow>(
            "SELECT account_id, char_id, name, base_level, last_map, class FROM \"char\" WHERE party_id = @partyId ORDER BY char_id",
            new { partyId })).Select(m => new StoredPartyMember(m.AccountId, m.CharId, m.Name, m.Class, m.BaseLevel, m.LastMap)).ToList();
        return new StoredParty(p.PartyId, p.Name, p.Exp != 0 ? 1 : 0, p.Item, p.LeaderId, p.LeaderChar, members);
    }

    public async Task<bool> PartyNameExistsAsync(string name)
    {
        await using var c = await db.OpenAsync();
        return await c.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM party WHERE name = @name)", new { name });
    }

    public async Task SetCharPartyAsync(int charId, int partyId)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("UPDATE \"char\" SET party_id = @partyId WHERE char_id = @charId", new { charId, partyId });
    }

    public async Task SavePartyOptionsAsync(int partyId, int exp, int item)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("UPDATE party SET exp = @exp, item = @item WHERE party_id = @partyId",
            new { partyId, exp = (short)exp, item = (short)item });
    }

    public async Task SavePartyLeaderAsync(int partyId, int leaderAccountId, int leaderCharId)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("UPDATE party SET leader_id = @leaderAccountId, leader_char = @leaderCharId WHERE party_id = @partyId",
            new { partyId, leaderAccountId, leaderCharId });
    }

    public async Task BreakPartyAsync(int partyId)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        await c.ExecuteAsync("UPDATE \"char\" SET party_id = 0 WHERE party_id = @partyId", new { partyId }, tx);
        await c.ExecuteAsync("DELETE FROM party WHERE party_id = @partyId", new { partyId }, tx);
        await tx.CommitAsync();
    }

    public async Task SetDisablePartyInviteAsync(int charId, bool disabled)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("UPDATE \"char\" SET disable_partyinvite = @disabled WHERE char_id = @charId", new { charId, disabled });
    }

    public async Task<bool> GetDisablePartyInviteAsync(int charId)
    {
        await using var c = await db.OpenAsync();
        return await c.ExecuteScalarAsync<bool?>("SELECT disable_partyinvite FROM \"char\" WHERE char_id = @charId", new { charId }) ?? false;
    }

    public async Task<IReadOnlyList<FriendEntry>> LoadFriendsAsync(int charId)
    {
        await using var c = await db.OpenAsync();
        return (await c.QueryAsync<FriendRow>(
            """
            SELECT c.account_id, c.char_id, c.name FROM friends f JOIN "char" c ON c.char_id = f.friend_id
            WHERE f.char_id = @charId ORDER BY f.friend_id
            """, new { charId })).Select(f => new FriendEntry(f.AccountId, f.CharId, f.Name)).ToList();
    }

    public async Task AddFriendAsync(int charId, int friendCharId)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("INSERT INTO friends (char_id, friend_id) VALUES (@charId, @friendCharId) ON CONFLICT DO NOTHING",
            new { charId, friendCharId });
    }

    public async Task RemoveFriendAsync(int charId, int friendCharId)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("DELETE FROM friends WHERE char_id = @charId AND friend_id = @friendCharId", new { charId, friendCharId });
    }
}
