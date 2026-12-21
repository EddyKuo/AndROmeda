// gm49: the GM commands the client sends as packets. Expected behaviour follows rathena (commit 1c33058), GPL-3.0:
// clif.cpp:14775-14830 (clif_parse_GMKick: a player gets "@kick <name>", a monster dies to the GM when the group has
// @killmonster, an NPC is unloaded when it has @unloadnpc, nothing found gives ZC_ACK_DISCONNECT_CHARACTER 0) and
// 14925-14998 (clif_parse_GM_Item_Monster: "money", an item by name, else a monster when the group has @monster).
using System.Buffers.Binary;
using System.Text;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class GmPacketWireTests(ServerFixture f)
{
    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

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

    private static byte[] Text(string s, int size) => Encoding.Latin1.GetBytes(s)[..Math.Min(s.Length, size - 1)];

    [Fact]
    public async Task KickOnAMonsterKillsItOnlyForAGroupWithKillmonster()
    {
        var (gm, live) = await EnterAsync("prontera", 120, 120, group: 99);
        await using var _gm = gm;
        var (pl, _) = await EnterAsync("prontera", 121, 120, group: 0);
        await using var _pl = pl;
        var mobs = f.Server.Api.Monster.Spawn(new CallContext(Caller.System), new MonsterSpawn("prontera", 123, 120, "1002", 2)).Value!;

        await gm.Map!.SendAsync(new CzDisconnectCharacter { Aid = 999_999_999 }); // no such unit
        Assert.Equal(0, ZcAckDisconnectCharacter.Decode(await gm.Map.ExpectAsync(ZcAckDisconnectCharacter.PacketId)).Result);

        await pl.Map!.SendAsync(new CzDisconnectCharacter { Aid = (uint)mobs[0] }); // group 0 has no @killmonster
        Assert.Equal(0, ZcAckDisconnectCharacter.Decode(await pl.Map.ExpectAsync(ZcAckDisconnectCharacter.PacketId)).Result);
        Assert.False(((Mob)f.Server.World.UnitAt(mobs[0])!.Value.Unit).IsDead);

        var md = (Mob)f.Server.World.UnitAt(mobs[1])!.Value.Unit;
        await gm.Map.SendAsync(new CzDisconnectCharacter { Aid = (uint)mobs[1] });
        await TestWait.Until(() => md.IsDead, what: "the kicked monster");
        Assert.DoesNotContain(await gm.Map.DrainAsync(0.5), b => Id(b) == ZcAckDisconnectCharacter.PacketId);
        Assert.True(live.Character.BaseExp > 0 || live.Character.JobExp > 0); // the GM killed it: status_damage's src is sd
    }

    // R6-2: map_id2bl finds a monster on any map; a GM on another map is not its killer here (刻意不同, PRD §14.2), so
    // the monster's map actor does not change the GM: no hunting quest count, no exp.
    [Fact]
    public async Task KickOnAMonsterOnAnotherMapKillsItWithoutTheGm()
    {
        const int quest = 4276; // 10 PORING
        var (gm, live) = await EnterAsync("prontera", 118, 120, group: 99);
        await using var _gm = gm;
        var ctx = new CallContext(Caller.System, live.CharId);
        Assert.True(f.Server.Api.Quest.Set(ctx, quest).Ok);
        var mobs = f.Server.Api.Monster.Spawn(ctx, new MonsterSpawn("geffen", 120, 60, "PORING", 1)).Value!;
        var md = (Mob)f.Server.World.UnitAt(mobs[0])!.Value.Unit;
        var (baseExp, jobExp) = (live.Character.BaseExp, live.Character.JobExp);

        await gm.Map!.SendAsync(new CzDisconnectCharacter { Aid = (uint)mobs[0] });
        await TestWait.Until(() => md.IsDead, what: "the kicked monster");
        await f.Server.World.Map("geffen")!.Actor.Ask(() => 0); // mob_dead has run to its end
        var progress = f.Server.Api.Quest.Get(ctx, live.CharId).Value!.Single(q => q.QuestId == quest);
        Assert.Equal(0, progress.Counts[0]);
        Assert.Equal((baseExp, jobExp), (live.Character.BaseExp, live.Character.JobExp));
    }

    [Fact]
    public async Task KickOnAPlayerRunsKick()
    {
        var (gm, _) = await EnterAsync("prontera", 124, 124, group: 99);
        await using var _gm = gm;
        var (pl, target) = await EnterAsync("prontera", 125, 124, group: 0);
        await using var _pl = pl;
        await gm.Map!.SendAsync(new CzDisconnectCharacter { Aid = (uint)target.AccountId });
        await TestWait.Until(() => f.Server.World.OnlineByChar(target.CharId) is null, what: "the kicked player");
    }

    [Fact]
    public async Task KickOnAnNpcUnloadsIt()
    {
        var file = Path.Combine(Path.GetTempPath(), $"ro_gmkick_{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(file, "geffen,190,120,4\tscript\tKickMe#gm49\t4_F_KAFRA1,{\n\tend;\n}\n");
        var admin = Caller.Gm(1, 99);
        try
        {
            Assert.True((await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}")).Ok);
            var nd = f.Server.World.Npcs.ByExName("KickMe#gm49")!;
            var (pl, _) = await EnterAsync("geffen", 188, 120, group: 0);
            await using var _pl = pl;
            await pl.Map!.SendAsync(new CzDisconnectCharacter { Aid = (uint)nd.Id }); // no @unloadnpc: nothing, not even the ack
            Assert.DoesNotContain(await pl.Map.DrainAsync(0.5), b => Id(b) == ZcAckDisconnectCharacter.PacketId);
            Assert.NotNull(f.Server.World.Npcs.ByExName("KickMe#gm49"));
            var (gm, _) = await EnterAsync("geffen", 189, 120, group: 99);
            await using var _gm = gm;
            Assert.NotNull(f.Server.Npcs!.Runtime.Npc(nd.Id));
            await gm.Map!.SendAsync(new CzDisconnectCharacter { Aid = (uint)nd.Id });
            await TestWait.Until(() => f.Server.World.Npcs.ByExName("KickMe#gm49") is null, what: "the kicked NPC");
            // R6-7: npc_unload_ev + npc_read_event_script, as the unloadnpc command: its timers and events stop
            await TestWait.Until(() => f.Server.Npcs!.Runtime.Npc(nd.Id) is null, what: "the script runtime forgets the NPC");
        }
        finally
        {
            File.Delete(file);
            await f.Server.Gm.RunAsync(admin, 0, $"@reloadnpcfile {file}");
        }
    }

    [Fact]
    public async Task ItemCreateGivesItemsZenyAndMonsters()
    {
        var (gm, live) = await EnterAsync("prontera", 128, 128, group: 99);
        await using var _gm = gm;
        int Count(int id) => live.Inventory.Where(i => i.NameId == id).Sum(i => i.Amount);
        var (potions, knives) = (Count(501), Count(1201));
        await gm.Map!.SendAsync(new CzItemCreate { Name = Text(" Red_Potion ", 100) }); // trimmed, stackable: 20
        await TestWait.Until(() => Count(501) == potions + 20, what: "red potions");
        await gm.Map.SendAsync(new CzItemCreate { Name = Text("Knife", 100) }); // not stackable: @item2 ... 1
        await TestWait.Until(() => Count(1201) == knives + 1, what: "a knife");
        await gm.Map.SendAsync(new CzItemCreate { Name = Text("money", 100) });
        await TestWait.Until(() => live.Character.Zeny > 0, what: "zeny");

        int Porings() => f.Server.World.UnitsOn(live.Map!).OfType<Mob>().Count(m => m.Data.Id == 1002 && !m.IsDead
            && Math.Abs(m.X - live.X) <= 30 && Math.Abs(m.Y - live.Y) <= 30);
        var before = Porings();
        await gm.Map.SendAsync(new CzItemCreate { Name = Text("PORING", 100) });
        await TestWait.Until(() => Porings() == before + 1, what: "a poring");

        var (pl, plive) = await EnterAsync("prontera", 130, 128, group: 0);
        await using var _pl = pl;
        var zeny = plive.Character.Zeny;
        var count = Porings();
        await pl.Map!.SendAsync(new CzItemCreate { Name = Text("PORING", 100) }); // no @monster
        await pl.Map.SendAsync(new CzItemCreate { Name = Text("money", 100) }); // @zeny refused by groups.yml
        await pl.Map.DrainAsync(0.8);
        Assert.Equal(count, Porings());
        Assert.Equal(zeny, plive.Character.Zeny);
    }
}
