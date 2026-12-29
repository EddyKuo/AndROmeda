// Code review §6.2 Wave 1 Step 4: the batched writes and reads of RoServer.Modules.Persistence give the same rows as the
// statement-per-row code they replaced. Cards and options of several items, skills and hotkeys are written with one
// INSERT ... UNNEST per table and read back unchanged, also after a second save removes some; the mail inbox loads the
// attachments of all mails in one query and keeps each mail's own items, in item id order, indexed from 0.
using Dapper;
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Modules.Persistence;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class Wave1PersistenceTests(ServerFixture f)
{
    private async Task<Player> OfflinePlayerAsync()
    {
        var user = "w" + Guid.NewGuid().ToString("N")[..10];
        var aid = await f.Server.Accounts.CreateAsync(user, "secret", 'M', f.Config.PasswordIterations);
        var cid = await f.Server.Chars.CreateAsync(new CharacterRow
        {
            AccountId = aid, CharNum = 0, Name = "W" + user[1..], Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5,
            MaxHp = 40, Hp = 40, MaxSp = 11, Sp = 11, Hair = 1,
            LastMap = "prontera", LastX = 156, LastY = 191, SaveMap = "prontera", SaveX = 156, SaveY = 191, Sex = "M",
        }, []);
        var p = new Player(new NullClient(), aid, 0, (await f.Store.Chars.GetAsync(cid))!);
        await new PlayerStore(f.Db, f.Store.Chars).LoadAsync(p);
        return p;
    }

    private async Task<Player> ReloadAsync(Player p)
    {
        var again = new Player(new NullClient(), p.AccountId, 0, (await f.Store.Chars.GetAsync(p.CharId))!);
        await new PlayerStore(f.Db, f.Store.Chars).LoadAsync(again);
        return again;
    }

    private static string Describe(Player p) => string.Join(" | ",
        p.Inventory.Select(i => $"{i.NameId}:{string.Join(',', i.Cards)}:{string.Join(',', i.Options.Select(o => $"{o.Id}/{o.Value}/{o.Param}"))}")
            .Append(string.Join(',', p.Skills.OrderBy(s => s.Key).Select(s => $"{s.Key}={s.Value}")))
            .Append(string.Join(',', p.Hotkeys.OrderBy(h => h.Slot).Select(h => $"{h.Slot}:{h.IsSkill}:{h.Id}:{h.Level}"))));

    [Fact]
    public async Task CardsOptionsSkillsAndHotkeysComeBackAfterBatchedSaves()
    {
        var p = await OfflinePlayerAsync();
        var store = new PlayerStore(f.Db, f.Store.Chars);
        p.Inventory.Add(new InventoryItem { NameId = 1201, Amount = 1, Identify = true, Index = 0, Cards = [4001, 0, 4002, 0] });
        p.Inventory.Add(new InventoryItem
        {
            NameId = 2301, Amount = 1, Identify = true, Index = 1,
            Options = [new ItemOption { Id = 1, Value = 10, Param = 0 }, new ItemOption { Id = 7, Value = 3, Param = 2 }],
        });
        p.Inventory.Add(new InventoryItem { NameId = 501, Amount = 7, Identify = true, Index = 2 });
        p.Skills[1] = 9;
        p.Skills[28] = 10;
        p.Hotkeys.Add(new Hotkey { Slot = 0, IsSkill = true, Id = 28, Level = 10 });
        p.Hotkeys.Add(new Hotkey { Slot = 5, IsSkill = false, Id = 501, Level = 7 });

        var first = new SaveSnapshot(p);
        await store.SaveAsync(first);
        first.Apply();
        Assert.Equal(Describe(p), Describe(await ReloadAsync(p)));

        // the second save drops a card, an option, a skill and a hotkey: their rows go, the others stay
        p.Inventory[0].Cards[2] = 0;
        p.Inventory[1].Options = [p.Inventory[1].Options[1]];
        p.Skills.Remove(1);
        p.Hotkeys.RemoveAll(h => h.Slot == 5);
        var second = new SaveSnapshot(p);
        await store.SaveAsync(second);
        second.Apply();
        Assert.Equal(Describe(p), Describe(await ReloadAsync(p)));
        await using var c = await f.Db.OpenAsync();
        var ids = p.Inventory.Select(i => i.DbId).ToArray();
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM item_card WHERE item_id = ANY(@ids)", new { ids }));
        Assert.Equal(1, await c.ExecuteScalarAsync<int>("SELECT count(*) FROM item_option WHERE item_id = ANY(@ids)", new { ids }));
    }

    [Fact]
    public async Task TheInboxKeepsEachMailsOwnAttachments()
    {
        var p = await OfflinePlayerAsync();
        long[] mails;
        await using (var c = await f.Db.OpenAsync())
        {
            mails = [.. await c.QueryAsync<long>(
                """
                INSERT INTO mail (dest_id, dest_name, title, message, time, status) SELECT @cid, 'x', t, '', @now, 0 FROM UNNEST(@titles) AS t
                RETURNING id
                """, new { cid = p.CharId, titles = new[] { "a", "b", "none" }, now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() })]; // an old mail would be deleted by the running server's expiry
            async Task<long> Attach(long mail, int nameId) => await c.ExecuteScalarAsync<long>(
                "INSERT INTO item (container, mail_id, nameid, amount) VALUES (4, @mail, @nameId, 1) RETURNING id", new { mail, nameId });
            var a1 = await Attach(mails[0], 1201);
            await Attach(mails[1], 2301);
            await Attach(mails[0], 501);
            await c.ExecuteAsync("INSERT INTO item_card (item_id, slot, card_id) VALUES (@a1, 0, 4001)", new { a1 });
        }
        var inbox = await new MarketStore(f.Db, f.Store.Players).InboxAsync(p.CharId);
        Assert.Equal(mails, inbox.Select(m => m.Id));
        Assert.Equal([1201, 501], inbox[0].Items.Select(i => i.NameId));
        Assert.Equal([0, 1], inbox[0].Items.Select(i => i.Index));
        Assert.Equal(4001, inbox[0].Items[0].Cards[0]);
        Assert.Equal([2301], inbox[1].Items.Select(i => i.NameId));
        Assert.Empty(inbox[2].Items);
    }

    private sealed class NullClient : RoServer.Core.IClient
    {
        public void Send(RoServer.Protocol.IPacket packet) { }
        public void Disconnect() { }
    }
}
