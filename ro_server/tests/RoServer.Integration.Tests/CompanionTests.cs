// Homunculi and mercenaries over the socket (M5): @makehomun, the homunculus follows its master, attacks a Poring
// on the client's order, gets its share of the exp and is still there after a relog (homunculus table, char.homun_id);
// a mercenary from a Bowman Scroll 1 (mercenary_create 6017,1800000) fights, is dismissed, and a short contract runs out.
using System.Buffers.Binary;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class CompanionTests(ServerFixture f)
{
    private const int Lif = 6001, ArcherMerc01 = 6017, BowMercenaryScroll1 = 12153, PoringId = 1002;

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private Task Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private PlayerDetail Get(int charId) => f.Server.Api.Player.GetDetail(new CallContext(Caller.System), charId).Value!;

    private static readonly CallContext Sys = new(Caller.System);

    private static async Task<T> Expect<T>(TestConnection map, ushort id, Func<byte[], T> decode, Func<T, bool>? match = null, double seconds = 5)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            var p = await map.NextAsync(until - DateTime.UtcNow);
            if (p is null) break;
            if (Id(p) == id && decode(p) is var v && (match?.Invoke(v) ?? true)) return v;
        }
        throw new Xunit.Sdk.XunitException($"no packet 0x{id:x4}");
    }

    private static async Task WaitFor(Func<bool> done, int seconds = 10)
    {
        await TestWait.Until(done, TimeSpan.FromSeconds(seconds));
    }

    /// <summary>A one-time Poring next to the character.</summary>
    private async Task<MonsterInfo> PoringAsync(int cid, string mapName)
    {
        var before = f.Server.Api.Monster.List(Sys, mapName).Value!.Select(m => m.UnitId).ToHashSet();
        await Gm(cid, "@monster poring 1");
        return f.Server.Api.Monster.List(Sys, mapName).Value!.First(m => m.OneTime && m.MobId == PoringId && !before.Contains(m.UnitId));
    }

    [Fact]
    public async Task MakehomunFollowAttackExpAndRelog()
    {
        // the follow step needs the fallback AI (ServerConfig.CompanionServerAi, off by default as in rathena)
        var data = f.Server.World.Data;
        var ai = data.CompanionServerAi;
        data.CompanionServerAi = true;
        try { await MakehomunFollowAttackExpAndRelogBody(); }
        finally { data.CompanionServerAi = ai; }
    }

    private async Task MakehomunFollowAttackExpAndRelogBody()
    {
        var user = await f.NewAccountWithCharAsync();
        int cid;
        HomunculusInfo before;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            cid = (int)c.CharList!.Characters[0].Gid;
            await Gm(cid, "@makehomun 6001"); // the GM parser (a group 0 character cannot type it in chat)
            var prop = await Expect(c.Map!, ZcPropertyHomun.PacketId, b => ZcPropertyHomun.Decode(b));
            Assert.Equal(1, prop.Level);
            Assert.Equal(150u, prop.MaxHp);
            var hom = f.Server.Api.Homunculus.Get(Sys, cid).Value!;
            Assert.Equal(Lif, hom.Class);
            Assert.NotNull(hom.Position);

            // follow: walk away and the homunculus comes after its master
            var me = Get(cid).Info.Position;
            var mapName = me.Map;
            var map = f.Server.World.Map(mapName)!;
            var dest = await map.Actor.Ask(() =>
                Enumerable.Range(4, 6).SelectMany(d => new[] { (me.X + d, me.Y), (me.X - d, me.Y), (me.X, me.Y + d), (me.X, me.Y - d) })
                    .First(t => map.Cells.Walkable(t.Item1, t.Item2)));
            await c.Map!.SendAsync(new CzRequestMove2 { Dest = new Pos((ushort)dest.Item1, (ushort)dest.Item2, 0) });
            await WaitFor(() =>
            {
                var h = f.Server.Api.Homunculus.Get(Sys, cid).Value!.Position!;
                var p = Get(cid).Info.Position;
                return p.X == dest.Item1 && p.Y == dest.Item2 && Math.Max(Math.Abs(h.X - p.X), Math.Abs(h.Y - p.Y)) <= 3;
            });

            // attack a Poring on the client's order (CZ_REQUEST_ACTNPC); the kill gives the homunculus exp
            var poring = await PoringAsync(cid, mapName);
            await c.Map.SendAsync(new CzRequestActnpc { Id = (uint)hom.UnitId, TargetId = (uint)poring.UnitId, Action = 1 });
            await WaitFor(() => !f.Server.Api.Monster.List(Sys, mapName).Value!.Any(m => m.UnitId == poring.UnitId && m.Hp > 0), 60);
            await WaitFor(() => f.Server.Api.Homunculus.Get(Sys, cid).Value!.Exp > 0);
            Assert.True(Get(cid).Info.BaseExp > 0);
            before = f.Server.Api.Homunculus.Get(Sys, cid).Value!;
        }
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is null);

        await using var again = new TestClient(f);
        await again.EnterMapAsync(user);
        var back = await Expect(again.Map!, ZcPropertyHomun.PacketId, b => ZcPropertyHomun.Decode(b));
        Assert.Equal(before.Exp, back.Exp);
        var after = f.Server.Api.Homunculus.Get(Sys, cid).Value!;
        Assert.Equal((before.Class, before.Level, before.Exp, before.Intimacy), (after.Class, after.Level, after.Exp, after.Intimacy));
        Assert.True(after.HomunId > 0);
        Assert.NotNull(after.Position);
    }

    [Fact]
    public async Task MercenaryScrollFightsDismissAndExpire()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var mapName = Get(cid).Info.Position.Map;
        await Gm(cid, $"@item {BowMercenaryScroll1} 1");
        var index = Get(cid).Items.First(i => i.ItemId == BowMercenaryScroll1).Index;
        await c.Map!.SendAsync(new CzUseItem2 { Index = (ushort)(index + 2), Aid = c.Aid });
        var init = await Expect(c.Map, ZcMerInit.PacketId, b => ZcMerInit.Decode(b));
        Assert.Equal(1u, init.Calls);
        var merc = f.Server.Api.Mercenary.Get(Sys, cid).Value!;
        Assert.Equal(ArcherMerc01, merc.Class);
        Assert.InRange(merc.LifetimeMs, 1_700_000, 1_800_000);

        var poring = await PoringAsync(cid, mapName);
        await c.Map.SendAsync(new CzRequestActnpc { Id = (uint)merc.UnitId, TargetId = (uint)poring.UnitId, Action = 1 });
        await WaitFor(() => !f.Server.Api.Monster.List(Sys, mapName).Value!.Any(m => m.UnitId == poring.UnitId && m.Hp > 0), 60);
        await WaitFor(() => f.Server.Api.Mercenary.Get(Sys, cid).Value!.KillCount == 1);

        // dismiss (CZ_MER_COMMAND 2), then a 1.5 s contract that runs out: MSI_MER_FINISH and one faith
        await c.Map.SendAsync(new CzMerCommand { Command = 2 });
        await WaitFor(() => !f.Server.Api.Mercenary.Get(Sys, cid).Ok);
        Assert.True(f.Server.Api.Mercenary.Create(new CallContext(Caller.Gm(1, 99), cid), ArcherMerc01, 1_500).Ok);
        await Expect(c.Map, ZcMsg.PacketId, b => ZcMsg.Decode(b), m => m.MsgId == MercenaryPort.MsiMerFinish, seconds: 6);
        Assert.Equal(ResultCode.NotFound, f.Server.Api.Mercenary.Get(Sys, cid).Code);
        var next = f.Server.Api.Mercenary.Create(new CallContext(Caller.Gm(1, 99), cid), ArcherMerc01, 60_000);
        Assert.Equal((1, 3), (next.Value!.Faith, next.Value.Calls)); // +1 faith for a finished contract, none for a dismissal
    }

    /// <summary>The elemental table (db/migrations/0018_elemental.sql, Persistence/CompanionStore.cs): a spirit with time
    /// left is saved at logout and spawns again at the next load end with the same rolled values.</summary>
    [Fact]
    public async Task ElementalComesBackAfterRelog()
    {
        var user = await f.NewAccountWithCharAsync();
        int cid;
        ZcElInit first;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            cid = (int)c.CharList!.Characters[0].Gid;
            var map = f.Server.World.Map(Get(cid).Info.Position.Map)!;
            var p = await map.Actor.Ask(() => map.Players.First(x => x.CharId == cid));
            Assert.True(await map.Actor.Ask(() => ElementalPort.Create(map, p, RoServer.Core.Data.ElementalDb.AgniS, 600_000)));
            first = await Expect(c.Map!, ZcElInit.PacketId, b => ZcElInit.Decode(b));
        }
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is null);

        await using var again = new TestClient(f);
        await again.EnterMapAsync(user);
        var back = await Expect(again.Map!, ZcElInit.PacketId, b => ZcElInit.Decode(b));
        Assert.Equal(first.MaxHp, back.MaxHp);
        Assert.Equal(first.MaxSp, back.MaxSp);
        var qmap = f.Server.World.Map(Get(cid).Info.Position.Map)!;
        Assert.True(await qmap.Actor.Ask(() => qmap.Players.First(x => x.CharId == cid).Elem is { EleId: > 0 } ed && ed.Map == qmap));
    }
}
