// The PostgreSQL side of RoServer.Core/Items/MarketStore.cs (cart, vending, buying store, mail):
// the players (through PlayerStore.SaveManyAsync, so the same snapshot ordering and row-id
// rules apply), their carts (item container 1, char_cart) and the mail rows (mail, item
// container 4) are written in ONE transaction. Runs synchronously on the map actor, like
// EconomyStore. The mail queries follow rathena src/char/int_mail.cpp (mail_fromsql,
// mapif_parse_Mail_receiver_check, mail_savemessage) (commit 1c33058), GPL-3.0.
using System.Text;
using Dapper;
using Npgsql;
using RoServer.Core.Items;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public sealed class MarketStore(Db db, PlayerStore players) : IMarketStore
{
    public const short CartContainer = 1;
    public const short MailContainer = 4;

    public Action<IReadOnlyList<Player>, MarketWrites>? BeforeCommit { get; set; }

    private sealed record MailRow(long Id, string SendName, int SendId, string DestName, int DestId, string Title, string Message,
        long Time, short Status, int Zeny, short Type);

    public void Commit(IReadOnlyList<Player> list, MarketWrites writes)
    {
        var snaps = list.Select(p => new SaveSnapshot(p)).ToList();
        // Copies taken on the map queue; their new row ids go back to the live items after the commit.
        var carts = list.Select(p => (p.CharId, CartState.Of(p).Type,
            Items: CartState.Of(p).Items.Select(i => (Live: i, Copy: i.Clone())).ToList())).ToList();
        var newMails = writes.NewMails.Select(m => (Live: m, Copy: m.Clone())).ToList();
        players.SaveManyAsync(snaps, async (c, tx) =>
        {
            foreach (var (charId, _, items) in carts)
                await PlayerStore.SaveItemsAsync(c, tx, CartContainer, "char_id", charId, items.ConvertAll(i => i.Copy));
            var types = carts.ToDictionary(x => x.CharId, x => x.Type);
            foreach (var (cid, type) in writes.CartTypes) types[cid] = type;
            foreach (var (cid, type) in types)
            {
                if (type <= 0) await c.ExecuteAsync("DELETE FROM char_cart WHERE char_id = @cid", new { cid }, tx);
                else
                    await c.ExecuteAsync(
                        "INSERT INTO char_cart (char_id, cart_type) VALUES (@cid, @type) ON CONFLICT (char_id) DO UPDATE SET cart_type = @type",
                        new { cid, type = (short)type }, tx);
            }
            foreach (var (_, m) in newMails)
            {
                m.Id = await c.ExecuteScalarAsync<long>(
                    """
                    INSERT INTO mail (send_name, send_id, dest_name, dest_id, title, message, time, status, zeny, type)
                    VALUES (@SendName, @SendId, @DestName, @DestId, @title, @message, @Time, @status, @Zeny, @type)
                    RETURNING id
                    """,
                    new { m.SendName, m.SendId, m.DestName, m.DestId, title = Text(m.Title), message = Text(m.Body), m.Time, status = (short)m.Status, m.Zeny, type = (short)m.Type }, tx);
                foreach (var it in m.Items) it.DbId = 0;
                await PlayerStore.SaveItemsAsync(c, tx, MailContainer, "mail_id", checked((int)m.Id), m.Items);
            }
            foreach (var m in writes.Changed)
            {
                // a mail the expiry timer took away in the meantime cannot be changed any more (no duplicated attachments)
                if (await c.ExecuteAsync("UPDATE mail SET zeny = @Zeny, status = @status WHERE id = @Id AND dest_id = @DestId",
                        new { m.Zeny, status = (short)m.Status, m.Id, m.DestId }, tx) != 1)
                    throw new InvalidOperationException($"mail {m.Id} is gone");
                await PlayerStore.SaveItemsAsync(c, tx, MailContainer, "mail_id", checked((int)m.Id), m.Items.Select(i => i.Clone()).ToList());
            }
            foreach (var id in writes.Deleted)
                if (await c.ExecuteAsync("DELETE FROM mail WHERE id = @id", new { id }, tx) != 1) // attachments go with it (ON DELETE CASCADE)
                    throw new InvalidOperationException($"mail {id} is gone");
            BeforeCommit?.Invoke(list, writes); // test seam (M4-2): a failure here rolls everything back
        }).GetAwaiter().GetResult();
        foreach (var s in snaps) s.Apply();
        foreach (var (_, _, items) in carts)
            foreach (var (live, copy) in items)
                live.DbId = copy.DbId;
        foreach (var (live, copy) in newMails)
        {
            live.Id = copy.Id;
            for (var i = 0; i < live.Items.Count && i < copy.Items.Count; i++) live.Items[i].DbId = copy.Items[i].DbId;
        }
    }

    private static string Text(byte[] bytes) => Encoding.Latin1.GetString(Mail.CString(bytes, bytes.Length));

    public IReadOnlyList<MailMessage> Inbox(int charId) => Run(c => InboxAsync(c, charId));

    public async Task<IReadOnlyList<MailMessage>> InboxAsync(int charId)
    {
        await using var c = await db.OpenAsync();
        return await InboxAsync(c, charId);
    }

    private static async Task<IReadOnlyList<MailMessage>> InboxAsync(NpgsqlConnection c, int charId)
    {
        // mail_fromsql: status < MAIL_DELETED, ORDER BY id, LIMIT MAIL_MAX_INBOX + 1
        var rows = (await c.QueryAsync<MailRow>(
            """
            SELECT id, send_name, send_id, dest_name, dest_id, title, message, time, status, zeny, type
            FROM mail WHERE dest_id = @charId AND status < 3 ORDER BY id LIMIT @limit
            """, new { charId, limit = Mail.MaxInbox + 1 })).ToList();
        // the attachments of all of them in one round trip (code review §4.3 A4: was one query per mail)
        var items = await PlayerStore.LoadItemsByOwnerAsync(c, "mail_id", MailContainer, [.. rows.Select(r => r.Id)]);
        var list = new List<MailMessage>();
        foreach (var r in rows)
            list.Add(new MailMessage
            {
                Id = r.Id, SendName = r.SendName, SendId = r.SendId, DestName = r.DestName, DestId = r.DestId,
                Title = Encoding.Latin1.GetBytes(r.Title), Body = Encoding.Latin1.GetBytes(r.Message), Time = r.Time,
                Status = (MailStatus)r.Status, Zeny = r.Zeny, Type = (byte)r.Type,
                Items = items.TryGetValue(r.Id, out var attached) ? attached : [],
            });
        // the receiver has now been told of the new ones (MAIL_NEW -> MAIL_UNREAD)
        await c.ExecuteAsync("UPDATE mail SET status = 1 WHERE dest_id = @charId AND status = 0", new { charId });
        return list;
    }

    private sealed record DueRow(long Id, int SendId, int DestId, short Type, int Zeny);

    /// <summary>mail_timer_sub for mail_return_timer and mail_delete_timer; each mail in its own transaction.</summary>
    // Ported from rathena src/char/int_mail.cpp:248-323 + 508-578 (commit 1c33058), GPL-3.0
    public IReadOnlyList<MailExpiry> ExpireMails(long nowSeconds, int returnDays = Mail.ReturnDays, int deleteDays = Mail.DeleteDays) => Run(async c =>
    {
        var result = new List<MailExpiry>();
        foreach (var (type, limit) in new[] { (Mail.InboxNormal, returnDays), (Mail.InboxReturned, deleteDays) })
        {
            if (limit == 0) continue; // Server is configured to never delete or return mails
            var cutoff = nowSeconds - limit * 24L * 60 * 60;
            // Start by deleting all expired mails sent by the server
            await c.ExecuteAsync("DELETE FROM mail WHERE type = @type AND send_id = 0 AND time <= @cutoff", new { type = (short)type, cutoff });
            var due = (await c.QueryAsync<DueRow>(
                """
                SELECT m.id, m.send_id, m.dest_id, m.type, m.zeny FROM mail m
                JOIN "char" c ON c.char_id = m.dest_id JOIN "char" c2 ON c2.char_id = m.send_id
                WHERE m.type = @type AND m.time <= @cutoff ORDER BY m.id LIMIT @limit
                """, new { type = (short)type, cutoff, limit = Mail.IterationSize })).ToList();
            foreach (var d in due)
            {
                await using var tx = await c.BeginTransactionAsync();
                var row = await c.QuerySingleOrDefaultAsync<MailRow>(
                    "SELECT id, send_name, send_id, dest_name, dest_id, title, message, time, status, zeny, type FROM mail WHERE id = @Id FOR UPDATE",
                    new { d.Id }, tx);
                if (row is null || row.DestId != d.DestId) continue; // taken in the meantime
                var hasItems = await c.ExecuteScalarAsync<bool>("SELECT EXISTS (SELECT 1 FROM item WHERE mail_id = @Id AND nameid > 0)", new { d.Id }, tx);
                long newId = 0;
                if (type == Mail.InboxNormal && row.SendId != 0 && (Mail.ReturnEmpty || hasItems || row.Zeny > 0))
                {
                    var back = Mail.Returned(new MailMessage
                    {
                        Id = row.Id, SendName = row.SendName, SendId = row.SendId, DestName = row.DestName, DestId = row.DestId,
                        Title = Encoding.Latin1.GetBytes(row.Title), Body = Encoding.Latin1.GetBytes(row.Message), Time = row.Time,
                        Status = (MailStatus)row.Status, Zeny = row.Zeny, Type = (byte)row.Type,
                    }, nowSeconds);
                    newId = await c.ExecuteScalarAsync<long>(
                        """
                        INSERT INTO mail (send_name, send_id, dest_name, dest_id, title, message, time, status, zeny, type)
                        VALUES (@SendName, @SendId, @DestName, @DestId, @title, @message, @Time, @status, @Zeny, @type) RETURNING id
                        """,
                        new { back.SendName, back.SendId, back.DestName, back.DestId, title = Text(back.Title), message = Text(back.Body), back.Time, status = (short)back.Status, back.Zeny, type = (short)back.Type }, tx);
                    await c.ExecuteAsync("UPDATE item SET mail_id = @newId WHERE mail_id = @Id", new { newId, d.Id }, tx);
                }
                await c.ExecuteAsync("DELETE FROM mail WHERE id = @Id", new { d.Id }, tx);
                await tx.CommitAsync();
                result.Add(new MailExpiry(row.Id, row.DestId, (byte)row.Type, newId, newId != 0 ? row.SendId : 0));
            }
        }
        return (IReadOnlyList<MailExpiry>)result;
    });

    public void SetStatus(long mailId, MailStatus status) =>
        Run(c => c.ExecuteAsync("UPDATE mail SET status = @status WHERE id = @mailId", new { status = (short)status, mailId }));

    public MailReceiver? FindCharacter(string name) => Run(c => c.QuerySingleOrDefaultAsync<MailReceiver>(
        "SELECT char_id AS CharId, class::int AS Class, base_level::int AS BaseLevel, name::text AS Name FROM \"char\" WHERE name = @name AND delete_date IS NULL",
        new { name }));

    public (int Type, List<InventoryItem> Items) LoadCart(int charId) => Run(c => LoadCartAsync(c, charId));

    public async Task<(int Type, List<InventoryItem> Items)> LoadCartAsync(int charId)
    {
        await using var c = await db.OpenAsync();
        return await LoadCartAsync(c, charId);
    }

    private static async Task<(int Type, List<InventoryItem> Items)> LoadCartAsync(NpgsqlConnection c, int charId)
    {
        var type = await c.ExecuteScalarAsync<short?>("SELECT cart_type FROM char_cart WHERE char_id = @charId", new { charId }) ?? 0;
        return ((int)type, await PlayerStore.LoadItemsAsync(c, "char_id = @owner AND container = 1", charId));
    }

    private T Run<T>(Func<NpgsqlConnection, Task<T>> job) => Task.Run(async () =>
    {
        await using var c = await db.OpenAsync();
        return await job(c);
    }).GetAwaiter().GetResult();
}
