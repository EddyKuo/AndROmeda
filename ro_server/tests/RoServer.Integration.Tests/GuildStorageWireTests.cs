// Guild storage and castle data over real sockets and the test database: @gstorage's answers (atcommand.cpp
// ACMD_FUNC(gstorage)), a move into the guild storage written with its guild_storage_log row before the client
// hears of it (Persistence/GuildStorageStore.cs), and a castle row from setcastledata (Persistence/CastleStore.cs).
using System.Text;
using Dapper;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class GuildStorageWireTests(ServerFixture f)
{
    private static string Text(byte[] p) => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).TrimEnd('\0');

    private async Task<long> CountAsync(string sql, object args)
    {
        await using var c = await f.Db.OpenAsync();
        return await c.ExecuteScalarAsync<long>(sql, args);
    }

    [Fact]
    public async Task GstorageOpensMovesAndLogs()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 150, 185, group: 99);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var system = new CallContext(Caller.System, cid);

        await c.SayAsync("@gstorage");
        Assert.Equal("You are not in a guild.", Text(await c.Map!.ExpectAsync(ZcNotifyPlayerchat.PacketId))); // msg 252
        Assert.Equal("@gstorage failed.", Text(await c.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId)));       // msg 154

        Assert.True(f.Server.Api.Inventory.Give(system, new ItemAmount(714, 1)).Ok);
        await c.Map.SendAsync(new CzReqMakeGuild { Gid = (uint)cid, GuildName = Encoding.Latin1.GetBytes("V" + Guid.NewGuid().ToString("N")[..10]) });
        Assert.Equal(0, ZcResultMakeGuild.Decode(await c.Map.ExpectAsync(ZcResultMakeGuild.PacketId)).Result);
        var guildId = (int)ZcGuildInfo.Decode(await c.Map.ExpectAsync(ZcGuildInfo.PacketId)).Gdid;

        await c.SayAsync("@gstorage");
        Assert.Equal("The guild does not have a guild storage.", Text(await c.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId))); // msg 786
        Assert.Equal("@gstorage failed.", Text(await c.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId)));

        f.Server.World.Guilds.Read(() => f.Server.World.Guilds.Find(guildId)!.SkillLv[16] = 1); // GD_GUILD_STORAGE 1: 200 slots
        Assert.True(f.Server.Api.Inventory.Give(system, new ItemAmount(909, 5)).Ok);
        await c.SayAsync("@gstorage");
        Assert.Equal("Guild storage opened.", Text(await c.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId))); // msg 920
        var start = ZcInventoryStart.Decode(await c.Map.ExpectAsync(ZcInventoryStart.PacketId)); // after the load
        Assert.Equal("Guild Storage", Encoding.Latin1.GetString(start.InvName).TrimEnd('\0'));
        var count = ZcNotifyStoreitemCountinfo.Decode(await c.Map.ExpectAsync(ZcNotifyStoreitemCountinfo.PacketId));
        Assert.Equal((0, 200), ((int)count.Amount, (int)count.MaxAmount));

        var index = f.Server.Api.Player.GetDetail(system, cid).Value!.Items.First(i => i.ItemId == 909).Index;
        await c.Map.SendAsync(new CzMoveItemFromBodyToStore2 { Index = (ushort)(index + 2), Amount = 3 });
        var added = ZcAddItemToStore.Decode(await c.Map.ExpectAsync(ZcAddItemToStore.PacketId));
        Assert.Equal((1, 3, 909u), ((int)added.Index, added.Amount, added.ItemId));
        // written with the move, the log row in the same transaction
        Assert.Equal(3, await CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE guild_id = @guildId AND container = 3", new { guildId }));
        Assert.Equal(2, await CountAsync("SELECT coalesce(sum(amount), 0) FROM item WHERE char_id = @cid AND container = 0 AND nameid = 909", new { cid }));
        Assert.Equal(3, await CountAsync("SELECT amount FROM guild_storage_log WHERE guild_id = @guildId AND char_id = @cid", new { guildId, cid }));
        Assert.Equal([new InventoryEntry(0, 909, 3, 0, 0)], f.Server.Api.Guild.StorageItems(system, guildId).Value);

        await c.Map.SendAsync(new CzCloseStore());
        await c.Map.ExpectAsync(ZcCloseStore.PacketId);

        // guildopenstorage_log: newest first, through the database
        Assert.Equal(1, f.Server.Api.Guild.StorageLog(system).Value); // GUILDSTORAGE_LOG_FINAL_SUCCESS
        var log = ZcAckGuildstorageLog.Decode(await c.Map.ExpectAsync(ZcAckGuildstorageLog.PacketId));
        var row = Assert.Single(log.Items);
        Assert.Equal((909u, 3, (byte)1), (row.ItemId, row.Amount, row.Action));
    }

    [Fact]
    public async Task GuildlvupRaisesTheLevelAndTheSkillPoints()
    {
        // ACMD_FUNC(guildlevelup) (atcommand.cpp:3164-3199), int_guild.cpp:1487-1496; missing before live batch 22
        var user = await f.NewAccountWithCharAsync("prontera", 150, 185, group: 99);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var system = new CallContext(Caller.System, cid);

        await c.SayAsync("@guildlvup 20");
        Assert.Equal("You're not in a guild.", Text(await c.Map!.ExpectAsync(ZcNotifyPlayerchat.PacketId))); // msg 43
        Assert.Equal("@guildlvup failed.", Text(await c.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId)));       // msg 154

        Assert.True(f.Server.Api.Inventory.Give(system, new ItemAmount(714, 1)).Ok);
        var guildName = "L" + Guid.NewGuid().ToString("N")[..10];
        await c.Map.SendAsync(new CzReqMakeGuild { Gid = (uint)cid, GuildName = Encoding.Latin1.GetBytes(guildName) });
        Assert.Equal(0, ZcResultMakeGuild.Decode(await c.Map.ExpectAsync(ZcResultMakeGuild.PacketId)).Result);
        var guildId = (int)ZcGuildInfo.Decode(await c.Map.ExpectAsync(ZcGuildInfo.PacketId)).Gdid;

        await c.SayAsync("@guildlvup");
        Assert.Equal("Please enter a valid level (usage: @guildlvup/@guildlvlup <# of levels>).",
            Text(await c.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId))); // msg 1014
        Assert.Equal("@guildlvup failed.", Text(await c.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId))); // msg 154
        await c.SayAsync("@guildlvup 20");
        // msg 179 comes first, before the char server's answer (atcommand.cpp:3191-3193); ro_server sent it last before perm48
        Assert.Equal("Guild level changed.", Text(await c.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId))); // msg 179
        Assert.Equal(20, ZcGuildSkillinfo.Decode(await c.Map.ExpectAsync(ZcGuildSkillinfo.PacketId)).SkillPoint);
        Assert.Equal(21, f.Server.Api.Guild.Get(system, guildId).Value!.Level);

        // GD_LEADERSHIP (10006): the aura cell under the master runs onplace as it is laid (skill.cpp:6320-6322), then
        // guild.cpp:1803 replaces the master's copy with val1 0 (guild_aura&16): STR goes up and back down. Live batch 22.
        await c.Map.DrainAsync(0.3);
        await c.Map.SendAsync(new CzUpgradeSkilllevel { SkillId = 10006 });
        var strs = (await c.Map.DrainAsync(1.0)).Where(p => BitConverter.ToUInt16(p, 0) == ZcCouplestatus.PacketId)
            .Select(p => ZcCouplestatus.Decode(p)).Where(s => s.StatusType == 13).Select(s => s.PlusStatus).ToList();
        Assert.Equal(2, strs.Count);
        Assert.Equal(strs[1] + 1, strs[0]);

        // guild_broken (guild.cpp:2166-2170) ends the aura status, which takes its 25 cells along (status.cpp:13758-13767)
        await c.Map.SendAsync(new CzReqDisorganizeGuild { Key = Encoding.Latin1.GetBytes(guildName) });
        var after = await c.Map.DrainAsync(1.0);
        Assert.Equal(25, after.Count(p => BitConverter.ToUInt16(p, 0) == ZcSkillDisappear.PacketId)); // Layout 2: 5x5
    }

    [Fact]
    public async Task SetcastledataWritesTheCastleRow()
    {
        var api = f.Server.Api;
        var system = new CallContext(Caller.System);
        Assert.Equal("Kriemhild", api.Castle.Name(system, "prtg_cas01").Value);
        Assert.True(api.Castle.SetData(system, "prtg_cas01", 2, 17).Ok); // CD_CURRENT_ECONOMY
        Assert.Equal(17, api.Castle.GetData(system, "prtg_cas01", 2).Value);
        Assert.Equal(ResultCode.InvalidArgument, api.Castle.GetData(system, "prtg_cas01", 18).Code);
        Assert.Equal(ResultCode.NotFound, api.Castle.GetData(system, "prontera", 1).Code);
        await f.Server.World.Guilds.FlushAsync();
        Assert.Equal(17, await CountAsync("SELECT economy FROM guild_castle WHERE castle_id = 15", new { }));
        var rows = await new RoServer.Modules.Persistence.CastleStore(f.Db).LoadAllAsync(); // guild_castledataloadack's read
        Assert.Equal(17, rows.Single(r => r.CastleId == 15).Economy);
        Assert.Equal(8, rows.Single(r => r.CastleId == 15).VisibleG.Length);
        Assert.True(api.Castle.SetData(system, "prtg_cas01", 2, 0).Ok);
        await f.Server.World.Guilds.FlushAsync();
    }
}
