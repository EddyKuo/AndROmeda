// DbDiffScope: what the server writes for others between a db_snapshot and a db_diff ($ variables, someone else's mail
// and items, guild state) is left out; a change to the test's own character or account still shows. Local batch 35.
using Dapper;
using RoServer.Modules.Persistence;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection.Name)]
public sealed class DbDiffScopeTests(ServerFixture f)
{
    [Fact]
    public async Task TheScopedDiffKeepsOnlyTheRowsOfTheTestsCharacters()
    {
        var mine = await f.NewAccountWithCharAsync();
        var other = await f.NewAccountWithCharAsync();
        const string CharOf = "SELECT c.account_id, c.char_id FROM \"char\" c JOIN account a ON a.account_id = c.account_id WHERE a.userid = @u";
        int myAid, myCid, otherAid, otherCid;
        await using (var c0 = await f.Db.OpenAsync())
        {
            (myAid, myCid) = await c0.QuerySingleAsync<(int, int)>(CharOf, new { u = mine });
            (otherAid, otherCid) = await c0.QuerySingleAsync<(int, int)>(CharOf, new { u = other });
        }
        var snaps = new DbSnapshots(f.Db);
        await snaps.SnapshotAsync("scope35"); // ends the other sessions of the live database (CREATE DATABASE ... TEMPLATE)
        try
        {
            await using var c = await f.Db.OpenAsync();
            // other writers: a $ variable save, mail with an attachment that someone else receives, someone else's item
            await c.ExecuteAsync("INSERT INTO server_var (key, index, num_value, str_value) VALUES ('$scope35', 0, 1, NULL)");
            var mail = await c.ExecuteScalarAsync<long>(
                "INSERT INTO mail (send_name, send_id, dest_name, dest_id, title) VALUES ('npc', 0, 'x', @otherCid, 'expired') RETURNING id", new { otherCid });
            await c.ExecuteAsync("INSERT INTO item (container, mail_id, nameid, amount) VALUES (4, @mail, 501, 1)", new { mail });
            var item = await c.ExecuteScalarAsync<long>("INSERT INTO item (container, char_id, nameid, amount) VALUES (0, @otherCid, 1201, 1) RETURNING id", new { otherCid });
            await c.ExecuteAsync("INSERT INTO item_card (item_id, slot, card_id) VALUES (@item, 0, 4001)", new { item });
            await c.ExecuteAsync("UPDATE account SET logincount = logincount + 1 WHERE account_id = @otherAid", new { otherAid });

            var diff = await snaps.DiffAsync("scope35");
            Assert.Contains(diff, t => t.Table == "server_var");
            Assert.Contains(diff, t => t.Table == "item_card");
            Assert.Empty(DbDiffScope.Own(diff, [myAid], [myCid]));

            // the test's own rows still show
            await c.ExecuteAsync("UPDATE \"char\" SET zeny = zeny + 1 WHERE char_id = @myCid", new { myCid });
            // sent now: a mail with time 0 from the server is what the mail timer (every minute) deletes, and it would be gone
            // from the diff when the timer runs in between
            await c.ExecuteAsync("INSERT INTO mail (send_name, send_id, dest_name, dest_id, title, time) VALUES ('npc', 0, 'x', @myCid, 'mine', @now)",
                new { myCid, now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
            var own = DbDiffScope.Own(await snaps.DiffAsync("scope35"), [myAid], [myCid]);
            Assert.Equal(["char", "mail"], own.Select(t => t.Table).Order().ToArray());
        }
        finally
        {
            await snaps.DropAsync("scope35");
            await using var c = await f.Db.OpenAsync();
            await c.ExecuteAsync("DELETE FROM server_var WHERE key = '$scope35'");
        }
    }
}
