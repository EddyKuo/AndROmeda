// twRO's NPC in Prontera that writes the partner's name on a wedding ring (data/import/npc/ring_engraving_tw.txt): what it
// asks for, what the ring holds afterwards and what a client is told about it. rAthena has no such NPC:
// 227-csharp-server-prd.md 「刻意不同」, docs/5-research/53-server/53e-names-on-items.md.
using System.Text;
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Modules.Persistence;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class RingEngravingTests(ServerFixture f)
{
    private const int BridegroomRing = 2634, Fee = 30_000, MadeByName = 0x00FE;
    private static readonly CallContext Sys = new(Caller.System);

    private Npc Engraver() => Assert.Single(f.Server.World.Npcs.All, n => n.ExName.EndsWith("#tw_engrave", StringComparison.Ordinal));

    private async Task<(TestClient C, Player P)> OnlineAsync(string map, int x, int y)
    {
        var c = new TestClient(f);
        await c.EnterMapAsync(await f.NewAccountWithCharAsync(map, x, y));
        var cid = (int)c.CharList!.Characters[0].Gid;
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is { OnMap: true });
        return (c, f.Server.World.OnlineByChar(cid)!);
    }

    private static InventoryItem Ring(Player p) => Assert.Single(p.Inventory, i => i.NameId == BridegroomRing);

    /// <summary>Clicks the NPC, answers its question when it has one, closes the dialog; all that was said.</summary>
    private async Task<string> TalkAsync(TestClient c, Player p, byte choice = 1)
    {
        var npc = (uint)Engraver().Id;
        var said = new StringBuilder();
        await c.Map!.DrainAsync(0.2);
        await c.Map.SendAsync(new CzContactnpc { NpcId = npc, Type = 1 });
        while (true)
        {
            var packet = await c.Map.NextAsync(TimeSpan.FromSeconds(10)) ?? throw new TimeoutException($"the dialog stopped after: {said}");
            switch (BitConverter.ToUInt16(packet, 0))
            {
                case ZcSayDialog.PacketId: said.Append(Encoding.UTF8.GetString(ZcSayDialog.Decode(packet).Message).TrimEnd('\0')).Append('\n'); break;
                case ZcWaitDialog.PacketId: await c.Map.SendAsync(new CzReqNextScript { NpcId = npc }); break;
                case ZcMenuList.PacketId: await c.Map.SendAsync(new CzChooseMenu { NpcId = npc, Choice = choice }); break;
                case ZcCloseDialog.PacketId:
                    await c.Map.SendAsync(new CzCloseDialog { NpcId = npc });
                    await TestWait.Until(() => !f.Server.Npcs!.Runtime.IsBusy(p.CharId));
                    return said.ToString();
            }
        }
    }

    [Fact]
    public async Task ThePartnersNameIsWrittenOnTheRingOnceForThirtyThousandZeny()
    {
        var npc = Engraver();
        Assert.Equal(("prt_in", 285, 167), (npc.Map!.Name, npc.X, npc.Y));
        var (gc, groom) = await OnlineAsync("prt_in", 283, 166);
        await using var _ = gc;
        var (bc, bride) = await OnlineAsync("prontera", 156, 191);
        await using var __ = bc;
        groom.Character.Zeny = 100_000;

        Assert.Contains("等你結了婚", await TalkAsync(gc, groom), StringComparison.Ordinal);

        bride.Character.Sex = "F";
        Assert.True((await f.Server.Gm.RunAsync(Caller.Gm(1, 99), groom.CharId, "@marry " + bride.Character.Name)).Ok);
        // The command gives rings with the names on them; those of the wedding in the church are plain.
        Assert.Equal(new[] { 0x00FF, 0, bride.CharId & 0xFFFF, bride.CharId >> 16 }, Ring(groom).Cards);
        Assert.Contains("已經刻上", await TalkAsync(gc, groom), StringComparison.Ordinal);
        Assert.Equal(100_000, groom.Character.Zeny);
        new[] { 0, 0, 0, 4_700 }.CopyTo(Ring(groom).Cards, 0); // with an enchant

        Assert.Contains("附魔會全部消失", await TalkAsync(gc, groom, choice: 2), StringComparison.Ordinal);
        Assert.Equal((100_000, 0, 4_700), (groom.Character.Zeny, Ring(groom).Cards[0], Ring(groom).Cards[3]));

        Ring(groom).Equip = 0x80; // worn
        Assert.Contains("請先脫下來", await TalkAsync(gc, groom), StringComparison.Ordinal);
        Ring(groom).Equip = 0;

        groom.Character.Zeny = Fee - 1;
        Assert.Contains("Zeny 不夠", await TalkAsync(gc, groom), StringComparison.Ordinal);
        Assert.Equal((Fee - 1, 0), (groom.Character.Zeny, Ring(groom).Cards[0]));

        groom.Character.Zeny = 100_000;
        Assert.Contains("刻好了", await TalkAsync(gc, groom), StringComparison.Ordinal);
        Assert.Equal(100_000 - Fee, groom.Character.Zeny);
        Assert.Equal(new[] { MadeByName, 0, bride.CharId & 0xFFFF, bride.CharId >> 16 }, Ring(groom).Cards);

        Assert.Contains("已經刻上", await TalkAsync(gc, groom), StringComparison.Ordinal);
        Assert.Equal(100_000 - Fee, groom.Character.Zeny); // not paid twice

        // The client asks whose id that is.
        await gc.Map!.SendAsync(new CzReqnameBygid2 { Cid = (uint)bride.CharId });
        var name = ZcAckReqnameBygid2.Decode(await gc.Map.ExpectAsync(ZcAckReqnameBygid2.PacketId));
        Assert.Equal((3, bride.Character.Name), (name.Flag, Encoding.Latin1.GetString(name.Name).TrimEnd('\0')));

        // And it is still there after the database.
        var store = new PlayerStore(f.Db, f.Store.Chars);
        await store.SaveManyAsync([new SaveSnapshot(groom)]);
        var again = new Player(groom.Client, groom.AccountId, 0, (await f.Store.Chars.GetAsync(groom.CharId))!);
        await store.LoadAsync(again);
        Assert.Equal(Ring(groom).Cards, Ring(again).Cards);
    }
}
