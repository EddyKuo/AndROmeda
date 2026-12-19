// pc_lastpoint_special (rathena pc.cpp:1977-2008, called from pc_authok pc.cpp:2218): a character whose last point is
// on a MF_NOSAVE map logs in at the map's return point, or at its save point for "SavePoint". Found in the
// 2026-12-15 live comparison (docs/4-status/43-testing/438-ro-server-acceptance.md batch 17): rAthena put a row on pvp_y_1-2 back in prontera,
// ro_server logged it in on the versus map.
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class NoSaveLoginTests(ServerFixture f)
{
    [Fact]
    public async Task ALastPointOnANoSaveMapLogsInAtTheSavePoint()
    {
        Assert.True(f.Server.World.MapFlags.On("pvp_y_1-2", Core.World.MapFlags.NoSave)); // npc/mapflag/nosave.txt:93 SavePoint
        var user = "n" + Guid.NewGuid().ToString("N")[..10];
        var aid = await f.Server.Accounts.CreateAsync(user, "secret", 'M', f.Config.PasswordIterations, 0);
        await f.Server.Chars.CreateAsync(new CharacterRow
        {
            AccountId = aid, CharNum = 0, Name = "N" + user[1..], Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5,
            MaxHp = 40, Hp = 40, MaxSp = 11, Sp = 11, Hair = 1,
            LastMap = "pvp_y_1-2", LastX = 134, LastY = 144, SaveMap = "prontera", SaveX = 156, SaveY = 191, Sex = "M",
        }, []);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Player? p = null;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });
        Assert.NotNull(p);
        Assert.Equal(("prontera", 156, 191), await p!.Map!.Actor.Ask(() => (p.Map!.Name, p.X, p.Y)));
    }
}
