// sc_data over a real logout and login: map_quit -> chrif_save_scdata writes the statuses (table sc_data,
// db/migrations/0013) and the next login starts them again (chrif_load_scdata). rathena commit 1c33058.
using Dapper;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Modules.Persistence;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class ScDataRelogTests(ServerFixture f)
{

    [Fact]
    public async Task StatusesComeBackAfterARelog()
    {
        // the day the stored count belongs to, read once: reading the clock three times failed across midnight. sc_data keeps
        // val1 as it is; the login does not call mail_refresh_remaining_amount (rathena only calls it when the mailbox opens
        // or a mail is sent: clif.cpp:16120, mail.cpp:477)
        var doy = DateTime.Now.DayOfYear - 1;
        var user = await f.NewAccountWithCharAsync();
        int cid;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            cid = (int)c.CharList!.Characters[0].Gid;
            var live = f.Server.World.OnlineByChar(cid)!;
            await TestWait.Until(() => live.OnMap); // CZ_NOTIFY_ACTORINIT's job placed it
            var map = live.Map!;
            await map.Actor.Ask(() =>
            {
                StatusChange.Start(map, null, live, Sc.Blessing, 10000, 7, 0, 0, 0, 300_000, ScStart.NoAvoid);
                StatusChange.Start(map, null, live, Mail.ScDailySendMailCnt, 10000, doy, 4, 0, 0, StatusChange.Infinite, ScStart.NoAvoid);
                StatusChange.Start(map, null, live, Sc.TrickDead, 10000, 1, 0, 0, 0, 1000, ScStart.NoAvoid); // NoSave
                return 0;
            });
        }
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is null);
        Assert.Null(f.Server.World.OnlineByChar(cid));

        await using (var db = await new Db(f.Config.Database).OpenAsync())
        {
            var rows = (await db.QueryAsync<(short Type, long Tick, int Val1, int Val2)>(
                "SELECT type, tick, val1, val2 FROM sc_data WHERE char_id = @cid ORDER BY type", new { cid })).ToList();
            Assert.Equal([Sc.Blessing, Mail.ScDailySendMailCnt], rows.Select(r => (int)r.Type));
            Assert.InRange(rows[0].Tick, 1, 300_000);
            Assert.Equal((-1L, doy, 4), (rows[1].Tick, rows[1].Val1, rows[1].Val2));
        }

        await using var again = new TestClient(f);
        await again.EnterMapAsync(user);
        var back = f.Server.World.OnlineByChar(cid)!;
        await TestWait.Until(() => back.OnMap);
        var (bless, mail, trick) = await back.Map!.Actor.Ask(() => (back.Sc.Get(Sc.Blessing), back.Sc.Get(Mail.ScDailySendMailCnt), back.Sc.Has(Sc.TrickDead)));
        Assert.NotNull(bless);
        Assert.Equal(7, bless.Val1);
        Assert.InRange(bless.EndTick - back.Map!.Now, 1, 300_000);
        Assert.Equal((doy, 4), (mail!.Val1, mail.Val2));
        Assert.False(trick);
    }
}
