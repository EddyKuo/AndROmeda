// Guilds (M4) over real sockets and the test database: two clients create a guild with an Emperium,
// invite and accept, both see the member list, talk in guild chat, the master changes the notice,
// and the second member leaves (clif_parse_CreateGuild ... clif_parse_GuildLeave, guild.cpp).
using System.Text;
using Dapper;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class GuildWireTests(ServerFixture f)
{
    private static byte[] Str(string s) => Encoding.Latin1.GetBytes(s);
    private static string Text(byte[] b) => Encoding.Latin1.GetString(b).TrimEnd('\0');

    private async Task<(TestClient Client, int CharId)> EnterAsync(int x)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, 191);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        return (c, (int)c.CharList!.Characters[0].Gid);
    }

    [Fact]
    public async Task CreateInviteChatNoticeAndLeave()
    {
        var (master, masterCid) = await EnterAsync(156);
        await using var _m = master;
        var (member, memberCid) = await EnterAsync(158);
        await using var _n = member;
        var name = "G" + Guid.NewGuid().ToString("N")[..10];

        // Create: needs an Emperium (guild_emperium_check), which is used up.
        var system = new CallContext(Caller.System, masterCid);
        Assert.True(f.Server.Api.Inventory.Give(system, new ItemAmount(714, 1)).Ok);
        await master.Map!.SendAsync(new CzReqMakeGuild { Gid = (uint)masterCid, GuildName = Str(name) });
        Assert.Equal(0, ZcResultMakeGuild.Decode(await master.Map.ExpectAsync(ZcResultMakeGuild.PacketId)).Result);
        var info = ZcGuildInfo.Decode(await master.Map.ExpectAsync(ZcGuildInfo.PacketId));
        Assert.Equal(name, Text(info.GuildName));
        var guildId = (int)info.Gdid;
        Assert.True(guildId > 0);
        Assert.Equal(0, f.Server.Api.Inventory.Count(system, 714).Value);
        Assert.Equal(guildId, f.Server.Api.Guild.IdOf(system, masterCid).Value);

        // Invite by name, the other player accepts.
        await master.Map.SendAsync(new CzReqJoinGuild2 { Name = Str(member.Name!) });
        var ask = ZcReqJoinGuild.Decode(await member.Map!.ExpectAsync(ZcReqJoinGuild.PacketId));
        Assert.Equal((uint)guildId, ask.GuildId);
        Assert.Equal(name, Text(ask.GuildName));
        await member.Map.SendAsync(new CzJoinGuild { GuildId = (uint)guildId, Answer = 1 });
        Assert.Equal(2, ZcAckReqJoinGuild.Decode(await master.Map.ExpectAsync(ZcAckReqJoinGuild.PacketId)).Result); // accepted
        // No ZC_UPDATE_GDID here, as in rathena: mapif_guild_memberadded comes before mapif_guild_info, so
        // clif_guild_belonginfo finds no position yet; the new member gets the guild from guild_recv_info.
        Assert.Equal(guildId, (int)ZcGuildInfo.Decode(await member.Map.ExpectAsync(ZcGuildInfo.PacketId)).Gdid);

        // Member list from the guild window, for both.
        foreach (var c in new[] { master, member })
        {
            await c.Map!.SendAsync(new CzReqGuildMenu { Type = 1 });
            var list = ZcMembermgrInfo.Decode(await c.Map.ExpectAsync(ZcMembermgrInfo.PacketId));
            Assert.Equal([(uint)masterCid, (uint)memberCid], list.Members.Select(m => m.Gid).Order().ToArray());
        }
        Assert.Equal(2, f.Server.Api.Guild.Members(system, guildId).Value!.Count);

        // Guild chat reaches the other member.
        await member.Map.SendAsync(new CzGuildChat { Message = Str($"{member.Name} : hello guild") });
        Assert.Equal($"{member.Name} : hello guild", Text(ZcGuildChat.Decode(await master.Map.ExpectAsync(ZcGuildChat.PacketId)).Message));

        // The master changes the notice; every member gets it.
        await master.Map.SendAsync(new CzGuildNotice { GuildId = (uint)guildId, Subject = Str("Meeting"), Notice = Str("Tonight at 9") });
        var notice = ZcGuildNotice.Decode(await member.Map.ExpectAsync(ZcGuildNotice.PacketId));
        Assert.Equal(("Meeting", "Tonight at 9"), (Text(notice.Subject), Text(notice.Notice)));

        // The member leaves; both are told.
        await member.Map.SendAsync(new CzReqLeaveGuild { GuildId = (uint)guildId, Aid = member.Aid, Cid = (uint)memberCid, Message = Str("bye") });
        Assert.Equal("bye", Text(ZcAckLeaveGuild.Decode(await master.Map.ExpectAsync(ZcAckLeaveGuild.PacketId)).Reason));
        await member.Map.ExpectAsync(ZcAckLeaveGuild.PacketId);
        Assert.Equal(0, f.Server.Api.Guild.IdOf(system, memberCid).Value);
        Assert.Single(f.Server.Api.Guild.Members(system, guildId).Value!);

        // The guild is in the database: the master stays, the member's char.guild_id is cleared.
        await f.Server.World.Guilds.FlushAsync();
        await using var db = await f.Db.OpenAsync();
        Assert.Equal(name, await db.ExecuteScalarAsync<string>("SELECT name FROM guild WHERE guild_id = @guildId", new { guildId }));
        Assert.Equal("Meeting", await db.ExecuteScalarAsync<string>("SELECT mes1 FROM guild WHERE guild_id = @guildId", new { guildId }));
        Assert.Equal(guildId, await db.ExecuteScalarAsync<int?>("SELECT guild_id FROM char WHERE char_id = @masterCid", new { masterCid }));
        Assert.Null(await db.ExecuteScalarAsync<int?>("SELECT guild_id FROM char WHERE char_id = @memberCid", new { memberCid }));
        Assert.Equal(1L, await db.ExecuteScalarAsync<long>("SELECT count(*) FROM guild_member WHERE guild_id = @guildId", new { guildId }));
    }
}
