// M2-5: what M2 changes on a character is written by the autosave and comes back
// when a restarted server loads the character (§3.2 #8: a killed process loses
// at most what changed after the last save).
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Modules.Network;
using RoServer.Modules.Persistence;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class PersistenceTests(ServerFixture f)
{
    private static string Items(Player p) =>
        string.Join(",", p.Inventory.Select(i => $"{i.NameId}x{i.Amount}@{i.Equip}").Order(StringComparer.Ordinal));

    /// <summary>
    /// char_set_char_online writes last_login when the character is selected (src/char/char.cpp:121-124, called from
    /// char_clif.cpp:955-956); char_mmo_char_tosql never writes it, so a save leaves it alone. ro_server wrote now() on
    /// every save instead, so an autosave changed the char row of everyone online (the flaky db_diff of
    /// EconomyTests.TwoClientsTradeAndAFailedWriteCancelsForBoth). Since local batch 34.
    /// </summary>
    [Fact]
    public async Task LastLoginIsWrittenAtSelectAndNotBySaves()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        async Task<DateTime?> LastLogin()
        {
            await using var conn = await f.Db.OpenAsync();
            return await Dapper.SqlMapper.ExecuteScalarAsync<DateTime?>(conn, "SELECT last_login FROM \"char\" WHERE char_id = @cid", new { cid });
        }
        var selected = await LastLogin();
        Assert.NotNull(selected);
        Assert.True(await f.Server.Map.SaveAllAsync() >= 1);
        Assert.Equal(selected, await LastLogin());
    }

    /// <summary>
    /// The map server's auth request writes last_login again: chmapif_parse_reqauth calls char_set_char_online once the
    /// auth is accepted (src/char/char_mapif.cpp:1077, char.cpp:121-124), so it is written at select and at map entry.
    /// Since local batch 35.
    /// </summary>
    [Fact]
    public async Task LastLoginIsWrittenAgainWhenTheMapServerAcceptsTheLogin()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        Assert.Null(await c.LoginAsync(user, "secret"));
        await c.EnterCharAsync();
        var zone = await c.SelectAsync(0);
        var cid = (int)zone.Cid;
        await using (var conn = await f.Db.OpenAsync())
        {
            Assert.NotNull(await Dapper.SqlMapper.ExecuteScalarAsync<DateTime?>(conn, "SELECT last_login FROM \"char\" WHERE char_id = @cid", new { cid }));
            await Dapper.SqlMapper.ExecuteAsync(conn, "UPDATE \"char\" SET last_login = NULL WHERE char_id = @cid", new { cid });
        }
        c.Map = new TestConnection(c.Lengths);
        await c.Map.ConnectAsync(zone.Ip, zone.Port);
        await c.Map.SendAsync(new CzEnter2 { Aid = c.Aid, Gid = zone.Cid, AuthCode = c.Accept!.LoginId1, ClientTime = 0, Sex = c.Accept.Sex });
        await c.Map.ExpectAsync(ZcAcceptEnter.PacketId);
        await using (var conn = await f.Db.OpenAsync())
            Assert.NotNull(await Dapper.SqlMapper.ExecuteScalarAsync<DateTime?>(conn, "SELECT last_login FROM \"char\" WHERE char_id = @cid", new { cid }));
    }

    [Fact]
    public async Task M2StateSurvivesAutosaveAndRestart()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var api = f.Server.Api;
        var ctx = new CallContext(Caller.System, cid);
        var data = f.Server.World.Data;
        var live = f.Server.World.OnlineByChar(cid)!;
        var map = f.Server.World.Map("prontera")!; // the account starts there

        Assert.True(api.Player.SetBaseLevel(ctx, 12).Ok);
        Assert.True(api.Player.SetJobLevel(ctx, 5).Ok);
        var (gainBase, gainJob) = await map.Actor.Ask(() =>
        {
            // base and job exp below the next level
            var (b, j) = (Math.Min(37, Experience.NextBaseExp(live, data) - 1), Math.Min(11, Experience.NextJobExp(live, data) - 1));
            Experience.Gain(live, data, b, j);
            live.Skills[1] = 3; // NV_BASIC 3
            return (b, j);
        });
        Assert.True(api.Player.AddZeny(ctx, 1234).Ok);
        Assert.True(api.Player.AdjustAllStats(ctx, 3).Ok);
        Assert.True(api.Player.Heal(ctx, -7, -1).Ok);
        Assert.True(api.Movement.SetSavePoint(ctx, new MapPosition("izlude", 94, 103)).Ok);
        Assert.True(api.Inventory.Give(ctx, new ItemAmount(909, 4)).Ok);
        Assert.True(api.Inventory.Take(ctx, new ItemAmount(501, 2)).Ok);
        var expected = api.Player.GetDetail(ctx, cid).Value!;
        var expectedItems = await map.Actor.Ask(() => Items(live));
        Assert.Equal((12, 5, gainBase, gainJob), (expected.Info.BaseLevel, expected.Info.JobLevel, expected.Info.BaseExp, expected.Info.JobExp));

        Assert.True(await f.Server.Map.SaveAllAsync() >= 1); // one autosave round
        Assert.True(api.Player.AddZeny(ctx, 1).Ok);          // after the save: lost when the process dies now

        // "Restart": a fresh store on the same database loads the character the way MapServer.OnEnter does.
        var db = new Db(f.Config.Database);
        var chars = new CharStore(db);
        var row = (await chars.GetAsync(cid))!;
        var loaded = new Player(new NullClient(), row.AccountId, 0, row);
        await new PlayerStore(db, chars).LoadAsync(loaded);
        var r = loaded.Character;
        Assert.Equal((12, 5, gainBase, gainJob), ((int)r.BaseLevel, (int)r.JobLevel, r.BaseExp, r.JobExp));
        Assert.Equal(expected.Info.Zeny, r.Zeny);
        Assert.Equal((expected.Str, expected.Agi, expected.Vit, expected.Int, expected.Dex, expected.Luk), ((int)r.Str, (int)r.Agi, (int)r.Vit, (int)r.Int, (int)r.Dex, (int)r.Luk));
        Assert.Equal((expected.StatusPoint, expected.SkillPoint, expected.TraitPoint), (r.StatusPoint, r.SkillPoint, r.TraitPoint));
        Assert.Equal((expected.Info.Hp, expected.Info.MaxHp, expected.Info.Sp, expected.Info.MaxSp), (r.Hp, r.MaxHp, r.Sp, r.MaxSp));
        Assert.Equal(("izlude", (short)94, (short)103), (r.SaveMap, r.SaveX, r.SaveY));
        Assert.Equal(expectedItems, Items(loaded));
        Assert.Equal(3, loaded.Skills[1]);
    }

    [Fact]
    public async Task DeadCharacterStaysDeadAfterReload()
    {
        var user = await f.NewAccountWithCharAsync();
        int cid;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            cid = (int)c.CharList!.Characters[0].Gid;
            Assert.True(f.Server.Api.Player.Kill(new CallContext(Caller.System, cid)).Ok);
        }
        // logging out saves; HP 0 comes back as dead (clif_parse_LoadEndAck)
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is null);
        var row = await f.Server.Chars.GetAsync(cid);
        Assert.Equal(0, row!.Hp);
        await using var again = new TestClient(f);
        await again.EnterMapAsync(user);
        Assert.True(f.Server.Api.Player.GetDetail(new CallContext(Caller.System), cid).Value!.Dead);
    }

    private sealed class NullClient : RoServer.Core.IClient
    {
        public void Send(RoServer.Protocol.IPacket packet) { }
        public void Disconnect() { }
    }
}
