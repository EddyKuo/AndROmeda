// Local batch 29 over real sockets and the test database, rathena commit 1c33058: MF_GUILDLOCK on CZ_REQ_MAKE_GUILD
// (clif.cpp:14263-14266; @guild calls guild_create without it), guild_invite (guild.cpp:941-945), guild_leave
// (1167-1170) and guild_expulsion (1208-1212), all msg 228; and guild_retrieveitembound for an offline member
// (guild.cpp:1343-1359 -> mapif_parse_itembound_retrieve, src/char/int_storage.cpp:270-396 ->
// intif_parse_itembound_store2gstorage, src/map/intif.cpp:3391-3418): the guild-bound rows leave the inventory, the
// worn slot's look column is cleared, and the items end up in the guild storage (Persistence/GuildStorageStore.cs).
using System.Buffers.Binary;
using System.Text;
using Dapper;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class GuildLockWireTests(ServerFixture f)
{
    private const int MfGuildLock = 45; // e_mapflag MF_GUILDLOCK
    private const string Locked = "Guild modification is disabled on this map."; // msg 228
    private static readonly CallContext System = new(Caller.System);

    private async Task<(TestClient Client, int CharId)> EnterAsync(int x)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, 191, 99);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        return (c, (int)c.CharList!.Characters[0].Gid);
    }

    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

    private static List<string> Lines(List<byte[]> packets) => packets.Where(b => Id(b) == ZcNotifyPlayerchat.PacketId)
        .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0')).ToList();

    private int GuildOf(int cid) => f.Server.Api.Guild.IdOf(System, cid).Value;

    /// <summary>Creates a guild with @guild. The inter actor does it; under the parallel full run one second is not
    /// always enough, so this keeps draining until the guild exists (up to 10 s).</summary>
    private async Task<int> CreateGuildAsync(TestClient master, int masterCid, string prefix)
    {
        await master.SayAsync("@guild " + prefix + Guid.NewGuid().ToString("N")[..10]);
        await master.Map!.DrainAsync(1);
        var guildId = GuildOf(masterCid);
        for (var i = 0; guildId <= 0 && i < 18; i++)
        {
            await master.Map.DrainAsync(0.5);
            guildId = GuildOf(masterCid);
        }
        Assert.True(guildId > 0);
        return guildId;
    }

    private async Task<int> GuildAsync(TestClient master, int masterCid, TestClient member, int memberCid, string prefix)
    {
        var guildId = await CreateGuildAsync(master, masterCid, prefix);
        await master.Map!.SendAsync(new CzReqJoinGuild2 { Name = TestClient.Str(member.Name!) });
        await member.Map!.ExpectAsync(ZcReqJoinGuild.PacketId);
        await member.Map.SendAsync(new CzJoinGuild { GuildId = (uint)guildId, Answer = 1 });
        await member.Map.ExpectAsync(ZcGuildInfo.PacketId);
        await master.Map.DrainAsync(0.5);
        await member.Map.DrainAsync(0.5);
        Assert.Equal(guildId, GuildOf(memberCid));
        return guildId;
    }

    [Fact]
    public async Task TheGuildlockRefusesTheCreatePacketTheInviteTheLeaveAndTheExpulsion()
    {
        var (master, masterCid) = await EnterAsync(150);
        await using var _m = master;
        var (member, memberCid) = await EnterAsync(152);
        await using var _n = member;
        try
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfGuildLock, 1).Ok);
            Assert.True(f.Server.Api.Inventory.Give(new CallContext(Caller.System, masterCid), new ItemAmount(714, 1)).Ok);
            await master.Map!.DrainAsync(0.5);
            await master.Map.SendAsync(new CzReqMakeGuild { Gid = (uint)masterCid, GuildName = TestClient.Str("L" + Guid.NewGuid().ToString("N")[..10]) });
            var r = await master.Map.DrainAsync(1);
            Assert.Equal([Locked], Lines(r));
            Assert.DoesNotContain(r, b => Id(b) == ZcResultMakeGuild.PacketId);
            Assert.Equal(0, GuildOf(masterCid));

            // @guild calls guild_create directly
            var guildId = await CreateGuildAsync(master, masterCid, "L");

            await master.Map.SendAsync(new CzReqJoinGuild2 { Name = TestClient.Str(member.Name!) });
            Assert.Equal([Locked], Lines(await master.Map.DrainAsync(1)));
            Assert.DoesNotContain(await member.Map!.DrainAsync(0.5), b => Id(b) == ZcReqJoinGuild.PacketId);

            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfGuildLock, 0).Ok);
            await master.Map.SendAsync(new CzReqJoinGuild2 { Name = TestClient.Str(member.Name!) });
            await member.Map.ExpectAsync(ZcReqJoinGuild.PacketId);
            await member.Map.SendAsync(new CzJoinGuild { GuildId = (uint)guildId, Answer = 1 });
            await member.Map.ExpectAsync(ZcGuildInfo.PacketId);
            await master.Map.DrainAsync(0.5);
            await member.Map.DrainAsync(0.5);
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfGuildLock, 1).Ok);

            await member.Map.SendAsync(new CzReqLeaveGuild { GuildId = (uint)guildId, Aid = member.Aid, Cid = (uint)memberCid, Message = TestClient.Str("bye") });
            r = await member.Map.DrainAsync(1);
            Assert.Equal([Locked], Lines(r));
            Assert.DoesNotContain(r, b => Id(b) == ZcAckLeaveGuild.PacketId);
            await master.Map.SendAsync(new CzReqBanGuild { GuildId = (uint)guildId, Aid = member.Aid, Cid = (uint)memberCid, Message = TestClient.Str("out") });
            Assert.Equal([Locked], Lines(await master.Map.DrainAsync(1)));
            Assert.Equal(guildId, GuildOf(memberCid));
        }
        finally
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfGuildLock, 0).Ok);
        }
    }

    [Fact]
    public async Task AnOfflineMemberExpelledLeavesTheGuildBoundItemsInTheGuildStorage()
    {
        var (master, masterCid) = await EnterAsync(154);
        await using var _m = master;
        var (member, memberCid) = await EnterAsync(156);
        var guildId = await GuildAsync(master, masterCid, member, memberCid, "B");
        f.Server.World.Guilds.Read(() => f.Server.World.Guilds.Find(guildId)!.SkillLv[16] = 1); // GD_GUILD_STORAGE 1

        await member.SayAsync("@itembound 2220 1 2"); // Hat, BOUND_GUILD
        await member.SayAsync("@itembound 909 4 2");  // Jellopy, BOUND_GUILD
        await member.Map!.DrainAsync(1);
        var memberAid = member.Aid;
        await member.DisposeAsync();
        await TestWait.Until(() => f.Server.World.OnlineByChar(memberCid) is null);
        Assert.Null(f.Server.World.OnlineByChar(memberCid)); // RemoveOnline comes after the logout save

        await using (var c = await f.Db.OpenAsync())
        {
            // worn on the head while offline: CHECK_REMOVE clears head_top
            Assert.Equal(1, await c.ExecuteAsync("UPDATE item SET equip = 256 WHERE char_id = @memberCid AND container = 0 AND nameid = 2220 AND bound = 2", new { memberCid }));
            await c.ExecuteAsync("UPDATE \"char\" SET head_top = 16, head_mid = 7 WHERE char_id = @memberCid", new { memberCid });
        }

        await master.Map!.SendAsync(new CzReqBanGuild { GuildId = (uint)guildId, Aid = memberAid, Cid = (uint)memberCid, Message = TestClient.Str("out") });
        await master.Map.DrainAsync(1);
        Assert.Equal(0, GuildOf(memberCid));

        long stored = 0;
        await using (var c = await f.Db.OpenAsync())
        {
            await TestWait.Until(async () =>
                (stored = await c.ExecuteScalarAsync<long>("SELECT count(*) FROM item WHERE guild_id = @guildId AND container = 3", new { guildId })) >= 2);
            Assert.Equal(2, stored);
            Assert.Equal(4, await c.ExecuteScalarAsync<long>("SELECT amount FROM item WHERE guild_id = @guildId AND container = 3 AND nameid = 909", new { guildId }));
            Assert.Equal(0, await c.ExecuteScalarAsync<long>("SELECT count(*) FROM item WHERE char_id = @memberCid AND container = 0 AND bound = 2", new { memberCid }));
            var look = await c.QuerySingleAsync<(short HeadTop, short HeadMid)>("SELECT head_top, head_mid FROM \"char\" WHERE char_id = @memberCid", new { memberCid });
            Assert.Equal((0, 7), ((int)look.HeadTop, (int)look.HeadMid)); // only the slot a bound item was worn in
        }
        Assert.Equal(2, f.Server.Api.Guild.StorageItems(System, guildId).Value!.Count);
    }
}
