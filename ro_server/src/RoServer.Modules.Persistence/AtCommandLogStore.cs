// GM command log rows in table atcommandlog (db/migrations/0021_atcommandlog.sql), for RoServer.Core/World/AtCommandLog.cs.
// Follows rathena (commit 1c33058), GPL-3.0: src/map/log.cpp:349-360 (the INSERT of log_atcommand).
using Dapper;
using RoServer.Core.World;

namespace RoServer.Modules.Persistence;

public sealed class AtCommandLogStore(Db db) : IAtCommandLogStore
{
    public async Task WriteAsync(AtCommandLogRow row)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync(
            "INSERT INTO atcommandlog (atcommand_date, account_id, char_id, char_name, map, command) " +
            "VALUES (@Date, @AccountId, @CharId, @CharName, @Map, @Command)", row);
    }
}
