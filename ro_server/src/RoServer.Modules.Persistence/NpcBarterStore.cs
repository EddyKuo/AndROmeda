// Barter stock rows in table barter (db/migrations/0020_barter.sql), for RoServer.Core/Economy/NpcBarter.cs.
// Follows rathena (commit 1c33058), GPL-3.0: src/map/npc.cpp:844-871 (BarterDatabase::loadingFinished: SELECT the
// amount of one item, REPLACE it, DELETE the row of an item without a stock limit) and 3355-3363 (npc_barter_purchase:
// REPLACE the stock left).
using Dapper;
using RoServer.Core.Economy;

namespace RoServer.Modules.Persistence;

public sealed class NpcBarterStore(Db db) : IBarterStore
{
    public async Task<IReadOnlyList<BarterStockRow>> LoadAllAsync()
    {
        await using var c = await db.OpenAsync();
        var rows = await c.QueryAsync<(string Name, int Index, int Amount)>("SELECT name, \"index\", amount FROM barter ORDER BY name, \"index\"");
        return [.. rows.Select(r => new BarterStockRow(r.Name, r.Index, r.Amount))];
    }

    public async Task SaveAsync(BarterStockRow row)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync(
            "INSERT INTO barter (name, \"index\", amount) VALUES (@name, @index, @amount) " +
            "ON CONFLICT (name, \"index\") DO UPDATE SET amount = EXCLUDED.amount",
            new { name = row.Name, index = row.Index, amount = row.Amount });
    }

    public async Task DeleteAsync(string name, int index)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync("DELETE FROM barter WHERE name = @name AND \"index\" = @index", new { name, index });
    }
}
