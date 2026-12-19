// Pets over the socket (M5): tame a Poring with an Unripe Apple, hatch it with the Pet Incubator, feed it, send it
// back to its egg, hatch it again and log out and in: the pet comes back with what it had (the pet table, char.pet_id
// and the egg's cards).
using System.Buffers.Binary;
using Dapper;
using RoServer.Core;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Modules.Persistence;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class PetTests(ServerFixture f)
{
    private const int UnripeApple = 619, AppleJuice = 531, PetIncubator = 643, PoringEgg = 9001, PoringId = 1002;

    /// <summary>rnd() giving the lowest value: the capture roll always succeeds.</summary>
    private sealed class LowRandom : IRandom
    {
        public int Next(int maxExclusive) => 0;
        public int Between(int min, int max) => min;
    }

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private Task Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private PlayerDetail Get(int charId) => f.Server.Api.Player.GetDetail(new CallContext(Caller.System), charId).Value!;

    private static async Task<T> Expect<T>(TestConnection map, ushort id, Func<byte[], T> decode, Func<T, bool>? match = null)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < until)
        {
            var p = await map.NextAsync(until - DateTime.UtcNow);
            if (p is null) break;
            if (Id(p) == id && decode(p) is var v && (match?.Invoke(v) ?? true)) return v;
        }
        throw new Xunit.Sdk.XunitException($"no packet 0x{id:x4}; got {string.Join(" ", map.Received.TakeLast(20).Select(r => $"0x{Id(r):x4}"))}");
    }

    private async Task UseAsync(TestClient c, int cid, int itemId)
    {
        var index = Get(cid).Items.First(i => i.ItemId == itemId).Index;
        await c.Map!.SendAsync(new CzUseItem2 { Index = (ushort)(index + 2), Aid = c.Aid });
    }

    private async Task HatchAsync(TestClient c, int cid)
    {
        await Gm(cid, $"@item {PetIncubator} 1");
        for (var tries = 0; ; tries++)
        {
            await UseAsync(c, cid, PetIncubator); // bpet
            var ack = await Expect(c.Map!, ZcUseItemAck.PacketId, b => ZcUseItemAck.Decode(b), a => a.ItemId == PetIncubator);
            if (ack.Result == 1) break;
            Assert.True(tries < 5, "the Pet Incubator cannot be used");
            // item_use_interval (pc_useitem: sd->canuseitem_tick) refused it: end the interval instead of sleeping it out
            var live = f.Server.World.OnlineByChar(cid)!;
            await live.Map!.Actor.Ask(() => { Core.Items.ItemUse.SetCanUseItemTick(live, 0); return 0; });
        }
        var list = await Expect(c.Map!, ZcPeteggList.PacketId, b => ZcPeteggList.Decode(b));
        var egg = Get(cid).Items.First(i => i.ItemId == PoringEgg).Index;
        Assert.Contains(list.Eggs, e => e.Index == egg + 2);
        await c.Map!.SendAsync(new CzSelectPetegg { Index = (ushort)(egg + 2) });
        var status = await Expect(c.Map, ZcPropertyPet.PacketId, b => ZcPropertyPet.Decode(b));
        Assert.Equal(PoringId, (int)status.Job);
    }

    [Fact]
    public async Task TameHatchFeedReturnAndRelogKeepsThePet()
    {
        var user = await f.NewAccountWithCharAsync();
        int cid;
        var ctx = new CallContext(Caller.System);
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            cid = (int)c.CharList!.Characters[0].Gid;
            var mapName = Get(cid).Info.Position.Map;
            var map = f.Server.World.Map(mapName)!;
            await Gm(cid, $"@item {UnripeApple} 1");
            await Gm(cid, $"@item {AppleJuice} 2");
            await Gm(cid, "@monster poring 1");
            var me = Get(cid).Info.Position;
            var poring = f.Server.Api.Monster.List(ctx, mapName).Value!
                .Where(m => m.OneTime && m.MobId == PoringId)
                .OrderBy(m => Math.Max(Math.Abs(m.X - me.X), Math.Abs(m.Y - me.Y))).First();
            await c.Map!.DrainAsync(0.2);

            // the lure: "pet;" -> ZC_START_CAPTURE, then the client picks the Poring
            await UseAsync(c, cid, UnripeApple);
            await c.Map.ExpectAsync(ZcStartCapture.PacketId);
            var before = await map.Actor.Ask(() => { var r = map.Random; map.Random = new LowRandom(); return r; });
            try
            {
                await c.Map.SendAsync(new CzTrycaptureMonster { TargetAid = (uint)poring.UnitId });
                var result = await Expect(c.Map, ZcTrycaptureMonster.PacketId, b => ZcTrycaptureMonster.Decode(b));
                Assert.Equal(1, result.Result);
            }
            finally { await map.Actor.Ask(() => { map.Random = before; return 0; }); }
            await Expect(c.Map, ZcItemPickupAck.PacketId, b => ZcItemPickupAck.Decode(b), a => a.Nameid == PoringEgg);
            Assert.DoesNotContain(f.Server.Api.Monster.List(ctx, mapName).Value!, m => m.UnitId == poring.UnitId);

            await HatchAsync(c, cid);
            var info = f.Server.Api.Pet.GetInfo(ctx, cid).Value!;
            Assert.Equal((PoringId, 250, 100), (info.Class, info.Intimacy, info.Hunger));

            // feed at hunger 50: intimacy + 50 (IntimacyFed), hunger + 20
            Assert.True(f.Server.Api.Pet.SetHunger(new CallContext(Caller.Gm(1, 99), cid), 50).Ok);
            await c.Map.SendAsync(new CzCommandPet { Type = 1 });
            // pet_food: the new intimacy (clif_send_petdata type 1) goes out before ZC_FEED_PET
            var intimacy = await Expect(c.Map, ZcChangestatePet.PacketId, b => ZcChangestatePet.Decode(b), s => s.Type == 1);
            Assert.Equal(300, intimacy.Data);
            Assert.Equal(1, (await Expect(c.Map, ZcFeedPet.PacketId, b => ZcFeedPet.Decode(b))).Result);
            Assert.Equal((300, 70), (f.Server.Api.Pet.GetInfo(ctx, cid).Value!.Intimacy, f.Server.Api.Pet.GetInfo(ctx, cid).Value!.Hunger));

            // back into the egg
            await c.Map.SendAsync(new CzCommandPet { Type = 3 });
            await Expect(c.Map, ZcChangestatePet.PacketId, b => ZcChangestatePet.Decode(b), s => s.Type == 6);
            await TestWait.Until(() => !f.Server.Api.Pet.GetInfo(ctx, cid).Ok);
            Assert.Equal(ResultCode.NotFound, f.Server.Api.Pet.GetInfo(ctx, cid).Code);

            // out again, then log out with the pet out
            await HatchAsync(c, cid);
            Assert.Equal(300, f.Server.Api.Pet.GetInfo(ctx, cid).Value!.Intimacy);
        }
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is null);

        await using var again = new TestClient(f);
        await again.EnterMapAsync(user);
        var back = await Expect(again.Map!, ZcPropertyPet.PacketId, b => ZcPropertyPet.Decode(b));
        Assert.Equal((PoringId, 300, 70), ((int)back.Job, (int)back.Relationship, (int)back.Fullness));
        var pet = f.Server.Api.Pet.GetInfo(ctx, cid).Value!;
        Assert.Equal((300, false), (pet.Intimacy, pet.Renamed));
        Assert.Equal(PoringEgg, Get(cid).Items.Single(i => i.ItemId == PoringEgg).ItemId);
    }

    [Fact]
    public async Task AnAutosaveTakenBeforeTheReturnToEggDoesNotHatchThePetAgain()
    {
        // The old ordering: the autosave snapshot is taken while the pet is out, the pet goes back into its egg and that
        // save lands, then the older snapshot is written. It used to set incubate = false and char.pet_id again.
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var gm = new CallContext(Caller.Gm(1, 99), cid);
        var live = f.Server.World.OnlineByChar(cid)!;
        await TestWait.Until(() => live.Map is not null); // placed by the map's queue
        var map = live.Map!;
        Assert.True(f.Server.Api.Pet.Make(gm, PoringId).Ok);
        await TestWait.Until(() => Get(cid).Items.Any(it => it.ItemId == PoringEgg));
        var egg = Get(cid).Items.First(it => it.ItemId == PoringEgg).Index;
        await map.Actor.Ask(() => { PetPort.BirthPet(live, f.Server.World.Data); return 0; }); // bpet: the egg list
        await map.Actor.Ask(() => { PetPort.SelectEgg(live, egg, f.Server.World.Data, f.Server.World.NewUnitId); return 0; });
        await TestWait.Until(() => f.Server.Api.Pet.GetInfo(gm, cid).Ok);
        var petId = f.Server.Api.Pet.GetInfo(gm, cid).Value!.PetId;

        async Task<(bool Incubate, int? CharPet)> RowAsync()
        {
            await using var db = await f.Db.OpenAsync();
            var incubate = await db.ExecuteScalarAsync<bool>("SELECT incubate FROM pet WHERE pet_id = @petId", new { petId });
            var charPet = await db.ExecuteScalarAsync<int?>("""SELECT pet_id FROM "char" WHERE char_id = @cid""", new { cid });
            return (incubate, charPet);
        }

        // the hatch is written on its own (incubate 0); until it is, the egg's row already reads incubate 1 and a late
        // hatch write would land after the return below
        await TestWait.Until(async () => !(await RowAsync()).Incubate);
        var stale = await map.Actor.Ask(() => new SaveSnapshot(live)); // the autosave, pet out
        Assert.True(f.Server.Api.Pet.Command(gm, PetCommand.ReturnToEgg).Ok);
        await TestWait.Until(async () => (await RowAsync()).Incubate);
        Assert.Equal((true, (int?)null), await RowAsync());

        // a store that has not seen the newer character snapshots, so only the pet's version can stop it
        await new PlayerStore(f.Db, f.Store.Chars).SaveAsync(stale);
        Assert.Equal((true, (int?)null), await RowAsync());

        // a newer copy still goes through: hatch again and save
        await map.Actor.Ask(() => { PetPort.BirthPet(live, f.Server.World.Data); return 0; });
        egg = Get(cid).Items.First(it => it.ItemId == PoringEgg).Index;
        await map.Actor.Ask(() => { PetPort.SelectEgg(live, egg, f.Server.World.Data, f.Server.World.NewUnitId); return 0; });
        await TestWait.Until(async () => !((await RowAsync()).Incubate));
        await f.Server.Players.SaveAsync(await map.Actor.Ask(() => new SaveSnapshot(live)));
        Assert.Equal((false, (int?)petId), await RowAsync());
    }

    [Fact]
    public async Task GmItemOfAPetEggMakesANewPetForEachEgg()
    {
        // atcommand_item: pet_create_egg for every egg (atcommand.cpp:1527-1537), so each egg carries its own pet
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var live = f.Server.World.OnlineByChar(cid)!;
        await TestWait.Until(() => live.Map is not null);
        await Gm(cid, $"@item {PoringEgg} 2");
        Task<List<int[]>> Eggs() => live.Map!.Actor.Ask(() => live.Inventory.Where(i => i.NameId == PoringEgg).Select(i => i.Cards.ToArray()).ToList());
        await TestWait.Until(async () => (await Eggs()).Count >= 2);
        var eggs = await Eggs();
        Assert.Equal(2, eggs.Count);
        Assert.All(eggs, e => Assert.Equal(GameConstants.Card0Pet, e[0]));
        var ids = eggs.Select(e => e[1] | (e[2] << 16)).ToList();
        Assert.All(ids, id => Assert.NotEqual(0, id));
        Assert.NotEqual(ids[0], ids[1]);
        // other items still go through pc_additem
        await Gm(cid, $"@item {AppleJuice} 3");
        Assert.Equal(3, Get(cid).Items.Where(i => i.ItemId == AppleJuice).Sum(i => i.Amount));
    }

    [Fact]
    public async Task GmMakeEggTakesAMonsterOrAnEggNameAndHatchOpensTheList()
    {
        // ACMD_FUNC(makeegg) / ACMD_FUNC(hatch) (atcommand.cpp:3205-3276): missing until the acceptance run against rAthena
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var live = f.Server.World.OnlineByChar(cid)!;
        await TestWait.Until(() => live.Map is not null);
        var gm = f.Server.Gm;
        Assert.True((await gm.RunAsync(Caller.Gm(1, 99), cid, $"@makeegg {PoringId}")).Ok);
        Assert.True((await gm.RunAsync(Caller.Gm(1, 99), cid, "@makeegg Poring_Egg")).Ok);
        Task<int> Eggs() => live.Map!.Actor.Ask(() => live.Inventory.Count(i => i.NameId == PoringEgg));
        await TestWait.Until(async () => await Eggs() >= 2);
        Assert.Equal(2, await Eggs());
        var none = await gm.RunAsync(Caller.Gm(1, 99), cid, "@makeegg NotAPetAtAll");
        Assert.False(none.Ok);
        Assert.StartsWith("The monster/egg name/ID doesn't exist.", none.Message);
        Assert.True((await gm.RunAsync(Caller.Gm(1, 99), cid, "@hatch")).Ok);
        var list = await Expect(c.Map!, ZcPeteggList.PacketId, b => ZcPeteggList.Decode(b));
        Assert.NotNull(list);
        // ACMD_FUNC(petfriendly) / ACMD_FUNC(pethungry) (atcommand.cpp:3281-3346): no pet, then one is out
        Assert.StartsWith("Sorry, but you have no pet", (await gm.RunAsync(Caller.Gm(1, 99), cid, "@petfriendly 1000")).Message);
        var egg = await live.Map!.Actor.Ask(() => live.Inventory.First(i => i.NameId == PoringEgg).Index);
        await c.Map!.SendAsync(new CzSelectPetegg { Index = (ushort)(egg + 2) });
        await TestWait.Until(async () => await live.Map!.Actor.Ask(() => PetPort.PetOf(live) is not null));
        Assert.False((await gm.RunAsync(Caller.Gm(1, 99), cid, "@petfriendly 1001")).Ok);
        Assert.False((await gm.RunAsync(Caller.Gm(1, 99), cid, "@petfriendly")).Ok);
        Assert.True((await gm.RunAsync(Caller.Gm(1, 99), cid, "@petfriendly 1000")).Ok);
        Assert.Equal(1000, await live.Map!.Actor.Ask(() => PetPort.PetOf(live)!.Record.Intimate));
        Assert.StartsWith("Pet intimacy is already", (await gm.RunAsync(Caller.Gm(1, 99), cid, "@petfriendly 1000")).Message);
        Assert.True((await gm.RunAsync(Caller.Gm(1, 99), cid, "@pethungry 50")).Ok);
        Assert.Equal(50, await live.Map!.Actor.Ask(() => PetPort.PetOf(live)!.Record.Hungry));
    }
}
