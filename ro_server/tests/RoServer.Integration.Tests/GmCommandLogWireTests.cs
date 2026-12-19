// tail51: the GM command log (table atcommandlog). Expected behaviour follows rathena (commit 1c33058), GPL-3.0:
// log.cpp:341-375 (log_atcommand: log_commands in conf/log_athena.conf and the group's LogCommands; NOW(), account,
// char, name, map, command), atcommand.cpp:12105-12106 (only a command that succeeded, the line as typed) and
// clif.cpp:14809-14811 (right-click /kick on a monster: "/kick <name> (<class>)"). @refresh: atcommand.cpp:7951-7956,
// clif.cpp:9839-9918 (clif_refresh; groups.yml lets group 1, Super Player, use it).
using Dapper;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class GmCommandLogWireTests(ServerFixture f)
{
    private sealed record Row(int account_id, int char_id, string char_name, string map, string command);

    private async Task<(TestClient Client, Player Live)> EnterAsync(string map, int x, int y, int group)
    {
        var user = await f.NewAccountWithCharAsync(map, x, y, group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        Player? p = null;
        var cid = (int)c.CharList!.Characters[0].Gid;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });
        await c.Map!.DrainAsync(0.3);
        return (c, p!);
    }

    private async Task<List<Row>> RowsAsync(int accountId)
    {
        await AtCommandLog.FlushAsync(f.Server.World);
        await using var c = await f.Db.OpenAsync();
        return [.. await c.QueryAsync<Row>(
            "SELECT account_id, char_id, char_name, map, command FROM atcommandlog WHERE account_id = @accountId ORDER BY atcommand_id",
            new { accountId })];
    }

    [Fact]
    public async Task ACommandThatSucceededIsLoggedForAGroupWithLogCommands()
    {
        var (gm, live) = await EnterAsync("prontera", 140, 140, group: 99); // Admin: LogCommands: true (conf/groups.yml)
        await using var _gm = gm;
        await gm.SayAsync("@heal");
        await TestWait.Until(async () => (await RowsAsync(live.AccountId)).Count == 1, what: "the @heal row");
        await gm.SayAsync("@item 99999999"); // no such item: "%s failed." and no row
        await gm.SayAsync("@nosuchcommand51"); // unknown: msg 153 and no row
        await gm.SayAsync($"@where {live.Character.Name}");
        await TestWait.Until(async () => (await RowsAsync(live.AccountId)).Any(r => r.command.StartsWith("@where")), what: "the @where row");
        var rows = await RowsAsync(live.AccountId);
        Assert.Equal(["@heal", $"@where {live.Character.Name}"], rows.Select(r => r.command));
        Assert.Equal(new Row(live.AccountId, live.CharId, live.Character.Name, "prontera", "@heal"), rows[0]);
    }

    [Fact]
    public async Task AGroupWithoutLogCommandsIsNotLogged()
    {
        var (pl, live) = await EnterAsync("prontera", 142, 140, group: 0); // Player: no LogCommands
        await using var _pl = pl;
        await pl.SayAsync("@noask"); // group 0 may use @noask
        await pl.Map!.ExpectAsync(ZcNotifyPlayerchat.PacketId);
        Assert.Empty(await RowsAsync(live.AccountId));
    }

    [Fact]
    public async Task KickOnAMonsterIsLoggedWithItsNameAndClass()
    {
        var (gm, live) = await EnterAsync("prontera", 130, 130, group: 99);
        await using var _gm = gm;
        var mob = f.Server.Api.Monster.Spawn(new CallContext(Caller.System), new MonsterSpawn("prontera", 132, 130, "1002", 1)).Value![0];
        var md = (Mob)f.Server.World.UnitAt(mob)!.Value.Unit;
        await gm.Map!.SendAsync(new CzDisconnectCharacter { Aid = (uint)mob });
        await TestWait.Until(() => md.IsDead, what: "the kicked monster");
        var row = Assert.Single(await RowsAsync(live.AccountId));
        Assert.Equal($"/kick {md.Name} (1002)", row.command);
        Assert.Equal("prontera", row.map);
    }

    [Fact]
    public async Task APlayerRefreshesOverTheWireAndTheLoadEndAfterwardsIsIgnored()
    {
        var (pl, live) = await EnterAsync("prontera", 144, 140, group: 1); // Super Player: refresh: true (conf/groups.yml)
        await using var _pl = pl;
        await pl.SayAsync("@refresh");
        var move = ZcNpcackMapmove.Decode(await pl.Map!.ExpectAsync(ZcNpcackMapmove.PacketId)); // clif_changemap first
        Assert.Equal((144, 140), ((int)move.X, (int)move.Y));
        await pl.Map.ExpectAsync(ZcInventoryEnd.PacketId);
        await pl.Map.ExpectAsync(ZcNotifyActorinit.PacketId); // clif_loadConfirm
        // the client loads the map again and answers with CZ_NOTIFY_ACTORINIT: the player is on the map, so nothing
        // happens (clif_parse_LoadEndAck returns when sd->bl.prev != nullptr)
        await pl.Map.SendAsync(new CzNotifyActorinit());
        var after = await pl.Map.DrainAsync(0.5);
        Assert.DoesNotContain(after, b => BitConverter.ToUInt16(b) == ZcNpcackMapmove.PacketId || BitConverter.ToUInt16(b) == ZcInventoryStart.PacketId);
        Assert.True(live.OnMap);
        Assert.Empty(await RowsAsync(live.AccountId)); // group 1 has no LogCommands
    }
}
