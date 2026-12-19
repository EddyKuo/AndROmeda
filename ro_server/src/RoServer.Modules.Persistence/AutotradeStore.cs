// Player shops kept for @autotrade (tables vendings / vending_items, db/migrations/0014). Follows rathena (commit
// 1c33058), GPL-3.0: src/map/vending.cpp:58-73 vending_closevending (delete the rows), 390-412 vending_openvending (insert
// them), 738-746 vending_update and 595-690 do_init_vending_autotrade (read the autotrade = 1 shops that have items,
// then empty both tables). Here the rows are written with the character's save (PlayerStore), see
// RoServer.Core/Items/Autotrade.cs.
// Buying stores (tables buyingstores / buyingstore_items, db/migrations/0015): src/map/buyingstore.cpp:224-262
// buyingstore_create (insert), 446-450 buyingstore_trade (the limit), buyingstore_close (delete) and 660-760
// do_init_buyingstore_autotrade (read the autotrade = 1 stores with a limit and items, then empty both tables).
using System.Text;
using Dapper;
using Npgsql;
using RoServer.Bootstrap;
using RoServer.Core.Items;

namespace RoServer.Modules.Persistence;

public static class AutotradeStore
{
    /// <summary>The character's shop as it is now: the old rows go, an open shop is written again.</summary>
    public static async Task WriteAsync(NpgsqlConnection c, NpgsqlTransaction tx, int charId, AutotradeShop? shop)
    {
        // vending_items go with their shop (ON DELETE CASCADE)
        await c.ExecuteAsync("DELETE FROM vendings WHERE char_id = @cid OR id = @id", new { cid = charId, id = shop?.Id ?? 0 }, tx);
        if (shop is null) return;
        await c.ExecuteAsync(
            """
            INSERT INTO vendings (id, account_id, char_id, sex, map, x, y, title, autotrade, body_direction, head_direction, sit)
            VALUES (@Id, @AccountId, @CharId, @Sex, @Map, @x, @y, @title, @autotrade, @body, @head, @sit)
            """,
            new
            {
                shop.Id, shop.AccountId, shop.CharId, shop.Sex, shop.Map, x = (short)shop.X, y = (short)shop.Y, title = Text(shop.Title),
                autotrade = (short)shop.Autotrade, body = (short)shop.BodyDirection, head = (short)shop.HeadDirection, sit = (short)shop.Sit,
            }, tx);
        foreach (var it in shop.Items)
            await c.ExecuteAsync(
                "INSERT INTO vending_items (vending_id, \"index\", cartinventory_id, amount, price) VALUES (@id, @index, @CartDbId, @amount, @Price)",
                new { id = shop.Id, index = (short)it.Index, it.CartDbId, amount = (short)it.Amount, it.Price }, tx);
    }

    /// <summary>
    /// do_init_vending_autotrade: the autotrade = 1 shops that have items, with their items by index; then both tables
    /// are emptied (the shops are written again once they are open). load false only empties the tables
    /// (feature.autotrade off).
    /// </summary>
    public static async Task<List<AutotradeShop>> TakeAllAsync(Db db, bool load)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        var shops = new List<AutotradeShop>();
        if (load)
        {
            var rows = await c.QueryAsync<VendingRow>(
                """
                SELECT id, account_id, char_id, sex, map, x, y, title, body_direction, head_direction, sit FROM vendings v
                WHERE autotrade = 1 AND (SELECT COUNT(vending_id) FROM vending_items WHERE vending_id = v.id) > 0
                ORDER BY id
                """, transaction: tx);
            foreach (var r in rows.ToList())
            {
                var items = (await c.QueryAsync<(short Index, long CartDbId, short Amount, int Price)>(
                        "SELECT \"index\", cartinventory_id, amount, price FROM vending_items WHERE vending_id = @id ORDER BY \"index\" ASC",
                        new { id = r.Id }, tx))
                    .Select(i => new AutotradeItem(i.Index, i.CartDbId, i.Amount, i.Price)).ToList();
                shops.Add(new AutotradeShop(r.Id, r.AccountId, r.CharId, r.Sex, r.Map, r.X, r.Y, Encoding.Latin1.GetBytes(r.Title),
                    r.BodyDirection, r.HeadDirection, r.Sit, 1, items));
            }
        }
        // Everything is loaded fine, their entries will be reinserted once they are loaded
        await c.ExecuteAsync("DELETE FROM vending_items; DELETE FROM vendings;", transaction: tx);
        await tx.CommitAsync();
        return shops;
    }

    /// <summary>The character's buying store as it is now: the old rows go, an open store is written again.</summary>
    public static async Task WriteBuyingStoreAsync(NpgsqlConnection c, NpgsqlTransaction tx, int charId, AutotradeBuyingStore? store)
    {
        // buyingstore_items go with their store (ON DELETE CASCADE)
        await c.ExecuteAsync("DELETE FROM buyingstores WHERE char_id = @cid OR id = @id", new { cid = charId, id = store?.Id ?? 0 }, tx);
        if (store is null) return;
        await c.ExecuteAsync(
            """
            INSERT INTO buyingstores (id, account_id, char_id, sex, map, x, y, title, "limit", autotrade, body_direction, head_direction, sit)
            VALUES (@Id, @AccountId, @CharId, @Sex, @Map, @x, @y, @title, @Limit, @autotrade, @body, @head, @sit)
            """,
            new
            {
                store.Id, store.AccountId, store.CharId, store.Sex, store.Map, x = (short)store.X, y = (short)store.Y, title = Text(store.Title),
                store.Limit, autotrade = (short)store.Autotrade, body = (short)store.BodyDirection, head = (short)store.HeadDirection, sit = (short)store.Sit,
            }, tx);
        foreach (var it in store.Items)
            await c.ExecuteAsync(
                "INSERT INTO buyingstore_items (buyingstore_id, \"index\", item_id, amount, price) VALUES (@id, @index, @ItemId, @amount, @Price)",
                new { id = store.Id, index = (short)it.Index, it.ItemId, amount = (short)it.Amount, it.Price }, tx);
    }

    /// <summary>
    /// do_init_buyingstore_autotrade: the autotrade = 1 stores with a limit and items, with their items by index; then
    /// both tables are emptied. load false only empties the tables (feature.autotrade off).
    /// </summary>
    public static async Task<List<AutotradeBuyingStore>> TakeAllBuyingStoresAsync(Db db, bool load)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        var stores = new List<AutotradeBuyingStore>();
        if (load)
        {
            var rows = await c.QueryAsync<BuyingRow>(
                """
                SELECT id, account_id, char_id, sex, map, x, y, title, "limit", body_direction, head_direction, sit FROM buyingstores b
                WHERE autotrade = 1 AND "limit" > 0 AND (SELECT COUNT(buyingstore_id) FROM buyingstore_items WHERE buyingstore_id = b.id) > 0
                ORDER BY id
                """, transaction: tx);
            foreach (var r in rows.ToList())
            {
                var items = (await c.QueryAsync<(short Index, int ItemId, short Amount, int Price)>(
                        "SELECT \"index\", item_id, amount, price FROM buyingstore_items WHERE buyingstore_id = @id ORDER BY \"index\" ASC",
                        new { id = r.Id }, tx))
                    .Select(i => new AutotradeBuyingItem(i.Index, i.ItemId, i.Amount, i.Price)).ToList();
                stores.Add(new AutotradeBuyingStore(r.Id, r.AccountId, r.CharId, r.Sex, r.Map, r.X, r.Y, Encoding.Latin1.GetBytes(r.Title),
                    r.Limit, r.BodyDirection, r.HeadDirection, r.Sit, 1, items));
            }
        }
        // Everything is loaded fine, their entries will be reinserted once they are loaded
        await c.ExecuteAsync("DELETE FROM buyingstore_items; DELETE FROM buyingstores;", transaction: tx);
        await tx.CommitAsync();
        return stores;
    }

    private sealed class BuyingRow
    {
        public int Id { get; set; }
        public int AccountId { get; set; }
        public int CharId { get; set; }
        public string Sex { get; set; } = "M";
        public string Map { get; set; } = "";
        public short X { get; set; }
        public short Y { get; set; }
        public string Title { get; set; } = "";
        public int Limit { get; set; }
        public short BodyDirection { get; set; }
        public short HeadDirection { get; set; }
        public short Sit { get; set; }
    }

    private sealed class VendingRow
    {
        public int Id { get; set; }
        public int AccountId { get; set; }
        public int CharId { get; set; }
        public string Sex { get; set; } = "M";
        public string Map { get; set; } = "";
        public short X { get; set; }
        public short Y { get; set; }
        public string Title { get; set; } = "";
        public short BodyDirection { get; set; }
        public short HeadDirection { get; set; }
        public short Sit { get; set; }
    }

    private static string Text(byte[] bytes)
    {
        var end = Array.IndexOf(bytes, (byte)0);
        return Encoding.Latin1.GetString(bytes, 0, end < 0 ? bytes.Length : end);
    }
}

/// <summary>IAutotradeStore on a database (AutotradeStore's reads at the start).</summary>
public sealed class AutotradeTables(Db db) : IAutotradeStore
{
    public Task<List<AutotradeShop>> TakeAllAsync(bool load) => AutotradeStore.TakeAllAsync(db, load);
    public Task<List<AutotradeBuyingStore>> TakeAllBuyingStoresAsync(bool load) => AutotradeStore.TakeAllBuyingStoresAsync(db, load);
}
