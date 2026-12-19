using Dapper;
using RoServer.Bootstrap.Login;
using RoServer.Bootstrap;

namespace RoServer.Modules.Persistence;

public sealed class AccountStore(Db db) : IAccountStore
{
    public Task<AccountRow?> FindAsync(string userid) => db.ReadAsync(c =>
        c.QuerySingleOrDefaultAsync<AccountRow>(
            """
            SELECT account_id, userid, password_hash, password_salt, password_iter, sex, group_id, state,
                   unban_time, expiration_time, character_slots
            FROM account WHERE userid = @userid
            """, new { userid }));

    public Task<AccountRow?> GetAsync(int accountId) => db.ReadAsync(c =>
        c.QuerySingleOrDefaultAsync<AccountRow>(
            """
            SELECT account_id, userid, password_hash, password_salt, password_iter, sex, group_id, state,
                   unban_time, expiration_time, character_slots
            FROM account WHERE account_id = @accountId
            """, new { accountId }));

    public async Task<int> CreateAsync(string userid, string password, char sex, int iterations, int groupId = 0, int? accountId = null)
    {
        var (hash, salt) = PasswordHasher.Hash(password, iterations);
        await using var c = await db.OpenAsync();
        return await c.ExecuteScalarAsync<int>(
            accountId is null
                ? "INSERT INTO account (userid, password_hash, password_salt, password_iter, sex, group_id) VALUES (@userid, @hash, @salt, @iterations, @sex, @groupId) RETURNING account_id"
                : "INSERT INTO account (account_id, userid, password_hash, password_salt, password_iter, sex, group_id) VALUES (@accountId, @userid, @hash, @salt, @iterations, @sex, @groupId) RETURNING account_id",
            new { accountId, userid, hash, salt, iterations, sex = sex.ToString(), groupId });
    }

    public async Task<bool> SetStateAsync(int accountId, int state)
    {
        await using var c = await db.OpenAsync();
        return await c.ExecuteAsync("UPDATE account SET state = @state WHERE account_id = @accountId AND state <> @state",
            new { accountId, state }) > 0;
    }

    public async Task<DateTime?> BanAsync(int accountId, int seconds, DateTime now)
    {
        await using var c = await db.OpenAsync();
        var current = await c.QuerySingleOrDefaultAsync<(int Id, DateTime? Unban)?>(
            "SELECT account_id, unban_time FROM account WHERE account_id = @accountId", new { accountId });
        if (current is not { } row) return null;
        // add to an existing ban, else a new ban from now
        var from = row.Unban is { } u && u.ToUniversalTime() > now ? u.ToUniversalTime() : now;
        var until = from.AddSeconds(seconds);
        if (until <= now) return null; // the new date unbans the account
        await c.ExecuteAsync("UPDATE account SET unban_time = @until WHERE account_id = @accountId", new { accountId, until });
        return until;
    }

    public async Task RecordLoginAsync(int accountId, string ip)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("UPDATE account SET logincount = logincount + 1, lastlogin = now(), last_ip = @ip WHERE account_id = @accountId",
            new { accountId, ip });
    }
}
