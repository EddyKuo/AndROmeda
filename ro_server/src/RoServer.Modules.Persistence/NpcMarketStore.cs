// Marketshop stock rows in table market (db/migrations/0017_market.sql), for RoServer.Core/Economy/NpcMarket.cs.
// Follows rathena (commit 1c33058), GPL-3.0: src/map/npc.cpp:4794-4819 (npc_market_tosql: REPLACE one row;
// npc_market_delfromsql_: one item or every row of the NPC), 4920-4966 (npc_market_fromsql: every row by name).
using Dapper;
using RoServer.Core.Economy;

namespace RoServer.Modules.Persistence;

public sealed class NpcMarketStore(Db db) : IMarketShopStore
{
    public async Task<IReadOnlyList<MarketShopRow>> LoadAllAsync()
    {
        await using var c = await db.OpenAsync();
        var rows = await c.QueryAsync<(string Name, int Nameid, int Price, int Amount, short Flag)>(
            "SELECT name, nameid, price, amount, flag FROM market ORDER BY name");
        return [.. rows.Select(r => new MarketShopRow(r.Name, r.Nameid, r.Price, r.Amount, r.Flag))];
    }

    public async Task SaveAsync(MarketShopRow row)
    {
        await using var c = await db.OpenAsync();
        await c.ExecuteAsync(
            "INSERT INTO market (name, nameid, price, amount, flag) VALUES (@name, @nameid, @price, @amount, @flag) " +
            "ON CONFLICT (name, nameid) DO UPDATE SET price = EXCLUDED.price, amount = EXCLUDED.amount, flag = EXCLUDED.flag",
            new { name = row.Name, nameid = row.ItemId, price = row.Price, amount = row.Amount, flag = (short)row.Flag });
    }

    public async Task DeleteAsync(string name, int? itemId)
    {
        await using var c = await db.OpenAsync();
        if (itemId is null) await c.ExecuteAsync("DELETE FROM market WHERE name = @name", new { name });
        else await c.ExecuteAsync("DELETE FROM market WHERE name = @name AND nameid = @nameid", new { name, nameid = itemId.Value });
    }
}
