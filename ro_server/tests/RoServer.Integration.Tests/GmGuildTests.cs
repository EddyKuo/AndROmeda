// @guild and @breakguild (local batch 28) over real sockets: rathena src/map/atcommand.cpp:3975-3999 ACMD_FUNC(guild)
// and 4001-4028 ACMD_FUNC(breakguild), with guild_create / guild_break (src/map/guild.cpp:689-718, 722-740,
// 2289-2364) and the messages of conf/msg_conf/map_msg.conf (commit 1c33058). Every branch of both commands.
// Local batch 30: @changegm (atcommand.cpp:6870-6917 with guild_gm_change / guild_gm_changed, guild.cpp:2193-2282),
// @noask (atcommand.cpp:9518-9529, clif_noask_sub clif.cpp:12479-12488 from clif_parse_TradeRequest and guild_invite),
// and guild_trade_bound_cancel from guild_leave (guild.cpp:775-780, 1181).
using System.Buffers.Binary;
using System.Text;
using Dapper;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection.Name)]
public sealed class GmGuildTests(ServerFixture f)
{
    private const int MfGuildLock = 45; // e_mapflag MF_GUILDLOCK
    private const int Emperium = 714;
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

    /// <summary>Says the command and returns the chat lines and the other packets that came back.</summary>
    /// <param name="expect">a packet the check needs: a slow server gets more time than the second for it (TestConnection.DrainAsync)</param>
    private static async Task<(List<string> Lines, List<byte[]> Packets)> SayAsync(TestClient c, string text, ushort expect = 0)
    {
        await c.SayAsync(text);
        var all = expect == 0 ? await c.Map!.DrainAsync(1) : await c.Map!.DrainAsync(1, got => got.Any(b => Id(b) == expect));
        var lines = all.Where(b => Id(b) == ZcNotifyPlayerchat.PacketId)
            .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0')).ToList();
        return (lines, all);
    }

    private static int? MakeResult(List<byte[]> packets) =>
        packets.Where(b => Id(b) == ZcResultMakeGuild.PacketId).Select(b => (int?)ZcResultMakeGuild.Decode(b).Result).FirstOrDefault();

    private static int? BreakResult(List<byte[]> packets) =>
        packets.Where(b => Id(b) == ZcAckDisorganizeGuildResult.PacketId).Select(b => (int?)ZcAckDisorganizeGuildResult.Decode(b).Result).FirstOrDefault();

    private int GuildOf(int cid) => f.Server.Api.Guild.IdOf(System, cid).Value;

    [Fact]
    public async Task GuildCreatesWithoutAnEmperiumAndRefusesClanMembersAndMissingNames()
    {
        var (a, aCid) = await EnterAsync(150);
        await using var _a = a;
        var name = "GM" + Guid.NewGuid().ToString("N")[..10];

        // sscanf("%23[^\n]") < 1: msg 1030, return -1
        var r = await SayAsync(a, "@guild");
        Assert.Equal(["Please enter a guild name (usage: @guild <guild_name>).", "@guild failed."], r.Lines);

        // sd->clan comes first (msg 1498)
        Assert.True(f.Server.Api.Clan.Join(new CallContext(Caller.System, aCid), 1).Ok);
        await a.Map!.DrainAsync(0.5);
        r = await SayAsync(a, "@guild " + name);
        Assert.Equal(["You cannot create a guild because you are in a clan.", "@guild failed."], r.Lines);
        Assert.Null(MakeResult(r.Packets));
        Assert.True(f.Server.Api.Clan.Leave(new CallContext(Caller.System, aCid)).Ok);
        await a.Map.DrainAsync(0.5);

        // guild_emperium_check is 0 during guild_create: no Emperium needed, no chat line, ZC_RESULT_MAKE_GUILD 0
        Assert.Equal(0, f.Server.Api.Inventory.Count(new CallContext(Caller.System, aCid), Emperium).Value);
        r = await SayAsync(a, "@guild " + name, ZcResultMakeGuild.PacketId);
        Assert.Empty(r.Lines);
        Assert.Equal(0, MakeResult(r.Packets));
        var info = ZcGuildInfo.Decode(Assert.Single(r.Packets, b => Id(b) == ZcGuildInfo.PacketId));
        Assert.Equal(name, Encoding.Latin1.GetString(info.GuildName).TrimEnd('\0'));
        Assert.Equal((int)info.Gdid, GuildOf(aCid));

        // already in a guild: guild_create sends result 1, the command still returns 0
        r = await SayAsync(a, "@guild Another" + name[2..], ZcResultMakeGuild.PacketId);
        Assert.Empty(r.Lines);
        Assert.Equal(1, MakeResult(r.Packets));

        // the same name again from someone else: the char side answers 2
        var (b, bCid) = await EnterAsync(152);
        await using var _b = b;
        r = await SayAsync(b, "@guild " + name, ZcResultMakeGuild.PacketId);
        Assert.Empty(r.Lines);
        Assert.Equal(2, MakeResult(r.Packets));
        Assert.Equal(0, GuildOf(bCid));

        // an Emperium the player has is used up: guild_created checks the restored setting
        var bCtx = new CallContext(Caller.System, bCid);
        Assert.True(f.Server.Api.Inventory.Give(bCtx, new ItemAmount(Emperium, 2)).Ok);
        await b.Map!.DrainAsync(0.5);
        r = await SayAsync(b, "@guild B" + name, ZcResultMakeGuild.PacketId);
        Assert.Equal(0, MakeResult(r.Packets));
        Assert.Equal(1, f.Server.Api.Inventory.Count(bCtx, Emperium).Value);

        // a name longer than 23 is cut by sscanf
        var (c, cCid) = await EnterAsync(154);
        await using var _c = c;
        var longName = "L" + Guid.NewGuid().ToString("N"); // 33 characters
        r = await SayAsync(c, "@guild " + longName, ZcResultMakeGuild.PacketId);
        Assert.Equal(0, MakeResult(r.Packets));
        Assert.Equal(longName[..23], f.Server.Api.Guild.Get(System, GuildOf(cCid)).Value!.Name);

        // the MCP path has no character: "Character not found."
        var mcp = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, "@guild Nobody");
        Assert.Equal("Character not found.\n@guild failed.", mcp.Message);
    }

    [Fact]
    public async Task BreakGuildChecksTheGuildTheMasterTheMembersAndTheGuildlock()
    {
        var (master, masterCid) = await EnterAsync(156);
        await using var _m = master;
        var (member, memberCid) = await EnterAsync(158);
        await using var _n = member;
        var name = "BG" + Guid.NewGuid().ToString("N")[..10];

        // no guild_id: msg 252
        var r = await SayAsync(master, "@breakguild");
        Assert.Equal(["You are not in a guild.", "@breakguild failed."], r.Lines);

        Assert.Equal(0, MakeResult((await SayAsync(master, "@guild " + name, ZcResultMakeGuild.PacketId)).Packets));
        var guildId = GuildOf(masterCid);
        Assert.True(guildId > 0);
        await master.Map!.SendAsync(new CzReqJoinGuild2 { Name = TestClient.Str(member.Name!) });
        await member.Map!.ExpectAsync(ZcReqJoinGuild.PacketId);
        await member.Map.SendAsync(new CzJoinGuild { GuildId = (uint)guildId, Answer = 1 });
        await member.Map.ExpectAsync(ZcGuildInfo.PacketId);
        await master.Map.DrainAsync(0.5);
        await member.Map.DrainAsync(0.5);
        Assert.Equal(guildId, GuildOf(memberCid));

        // not the master: msg 1181
        r = await SayAsync(member, "@breakguild");
        Assert.Equal(["You need to be a Guild Master to use this command.", "@breakguild failed."], r.Lines);

        // the master with another member: guild_break sends result 2 and returns 0
        r = await SayAsync(master, "@breakguild", ZcAckDisorganizeGuildResult.PacketId);
        Assert.Equal(["@breakguild failed."], r.Lines);
        Assert.Equal(2, BreakResult(r.Packets));
        Assert.Equal(guildId, GuildOf(masterCid));

        await member.Map.SendAsync(new CzReqLeaveGuild { GuildId = (uint)guildId, Aid = member.Aid, Cid = (uint)memberCid, Message = TestClient.Str("bye") });
        await member.Map.ExpectAsync(ZcAckLeaveGuild.PacketId);
        await master.Map.DrainAsync(0.5);

        // MF_GUILDLOCK: msg 228 from guild_break, then "failed."
        try
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfGuildLock, 1).Ok);
            r = await SayAsync(master, "@breakguild");
            Assert.Equal(["Guild modification is disabled on this map.", "@breakguild failed."], r.Lines);
            Assert.Null(BreakResult(r.Packets));
        }
        finally
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfGuildLock, 0).Ok);
        }

        // broken: result 0, no chat line, the guild-bound items go (BOUND_ITEMS), the row is deleted
        var ctx = new CallContext(Caller.System, masterCid);
        var unbound = f.Server.Api.Inventory.Count(ctx, 501).Value; // a new character's own potions are not bound
        Assert.DoesNotContain((await SayAsync(master, "@itembound 501 3 2")).Lines, l => l.Contains("failed"));
        Assert.Equal(unbound + 3, f.Server.Api.Inventory.Count(ctx, 501).Value);
        r = await SayAsync(master, "@breakguild", ZcAckDisorganizeGuildResult.PacketId);
        Assert.Empty(r.Lines);
        Assert.Equal(0, BreakResult(r.Packets));
        Assert.Equal(0, GuildOf(masterCid));
        Assert.Equal(ResultCode.NotFound, f.Server.Api.Guild.Get(System, guildId).Code);
        Assert.Equal(unbound, f.Server.Api.Inventory.Count(ctx, 501).Value);
        var del = ZcDeleteItemFromBody.Decode(Assert.Single(r.Packets, b => Id(b) == ZcDeleteItemFromBody.PacketId));
        Assert.Equal((1, 3), ((int)del.DeleteType, (int)del.Count));

        await f.Server.World.Guilds.FlushAsync();
        await using var db = await f.Db.OpenAsync();
        Assert.Equal(0L, await db.ExecuteScalarAsync<long>("SELECT count(*) FROM guild WHERE guild_id = @guildId", new { guildId }));

        // the MCP path has no character
        var mcp = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, "@breakguild");
        Assert.Equal("Character not found.\n@breakguild failed.", mcp.Message);
    }
    private static List<string> ColorLines(List<byte[]> packets) => packets.Where(b => Id(b) == ZcNpcChat.PacketId)
        .Select(b => Encoding.Latin1.GetString(ZcNpcChat.Decode(b).Message).TrimEnd('\0')).ToList();

    private static string AgitCommand(string command, Core.Data.WoeType type) => type switch
    {
        Core.Data.WoeType.FirstEdition => command,
        Core.Data.WoeType.SecondEdition => command + "2",
        _ => command + "3",
    };

    private static List<int> MsgIds(List<byte[]> packets) =>
        packets.Where(b => Id(b) == ZcMsg.PacketId).Select(b => (int)ZcMsg.Decode(b).MsgId).ToList();

    /// <summary>The master makes a guild with @guild and the member joins it by the invite packets.</summary>
    private async Task<int> GuildOfTwoAsync(TestClient master, int masterCid, TestClient member, int memberCid, string name)
    {
        Assert.Equal(0, MakeResult((await SayAsync(master, "@guild " + name, ZcResultMakeGuild.PacketId)).Packets));
        var guildId = GuildOf(masterCid);
        Assert.True(guildId > 0);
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
    public async Task ChangeGmChecksTheMasterTheMapTheNameTheTargetAndTheDelay()
    {
        var (m, mCid) = await EnterAsync(160);
        await using var _m = m;
        var (n, nCid) = await EnterAsync(162);
        await using var _n = n;
        var (o, _) = await EnterAsync(164);
        await using var _o = o;

        // not in a guild: msg 1181
        var r = await SayAsync(m, "@changegm " + n.Name);
        Assert.Equal(["You need to be a Guild Master to use this command.", "@changegm failed."], r.Lines);
        var guildId = await GuildOfTwoAsync(m, mCid, n, nCid, "CG" + Guid.NewGuid().ToString("N")[..10]);
        // a member: msg 1181
        r = await SayAsync(n, "@changegm " + m.Name);
        Assert.Equal(["You need to be a Guild Master to use this command.", "@changegm failed."], r.Lines);
        // MF_GUILDLOCK: msg 1182, before the argument
        try
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfGuildLock, 1).Ok);
            r = await SayAsync(m, "@changegm");
            Assert.Equal(["You cannot change guild leaders on this map.", "@changegm failed."], r.Lines);
        }
        finally
        {
            Assert.True(f.Server.Api.World.SetMapFlag(System, "prontera", MfGuildLock, 0).Ok);
        }
        // no name: msg 1183; nobody, someone outside the guild: msg 1184
        r = await SayAsync(m, "@changegm");
        Assert.Equal(["Usage: @changegm <guild_member_name>", "@changegm failed."], r.Lines);
        r = await SayAsync(m, "@changegm Nobody" + Guid.NewGuid().ToString("N")[..8]);
        Assert.Equal(["Target character must be online and be a guild member.", "@changegm failed."], r.Lines);
        r = await SayAsync(m, "@changegm " + o.Name);
        Assert.Equal(["Target character must be online and be a guild member.", "@changegm failed."], r.Lines);

        // the change: guild_gm_changed tells both, the command itself says nothing. The server runs the WoE schedules of
        // npc/guild*/agit_*.txt on the wall clock (e.g. Thursday 18:00-21:00, npc/guild2/agit_start_se.txt:27), and a WoE
        // refuses the change with MSI 2963 (guild_leaderchange_woe off), so whatever runs now is ended for this step.
        var running = Enum.GetValues<Core.Data.WoeType>().Where(t => f.Server.World.Guilds.AgitActive(t)).ToList();
        foreach (var t in running) Assert.True((await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, AgitCommand("@agitend", t))).Ok);
        try
        {
            await n.Map!.DrainAsync(0.2);
            r = await SayAsync(m, "@changegm " + n.Name);
            Assert.Equal(["You are no longer the Guild Master."], r.Lines);
            Assert.Equal(nCid, f.Server.Api.Guild.Get(System, guildId).Value!.MasterCharId);
            var nPackets = await n.Map.DrainAsync(0.5);
            Assert.Contains(nPackets, b => Id(b) == ZcNotifyPlayerchat.PacketId
                && Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0') == "You have become the Guild Master!");

            // guild_leaderchange_delay: ZC_MSG 2964 (MSI_IMPOSSIBLE_CHANGE_GUILD_MASTER_NOT_TIME), then "failed."
            r = await SayAsync(n, "@changegm " + m.Name);
            Assert.Equal(["@changegm failed."], r.Lines);
            Assert.Equal([2964], MsgIds(r.Packets));
            Assert.Equal(nCid, f.Server.Api.Guild.Get(System, guildId).Value!.MasterCharId);
        }
        finally
        {
            foreach (var t in running) await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, AgitCommand("@agitstart", t));
        }

        // the MCP path has no character
        var mcp = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, "@changegm Someone");
        Assert.Equal("Character not found.\n@changegm failed.", mcp.Message);
    }

    [Fact]
    public async Task NoAskTurnsDownTradesAndGuildInvites()
    {
        var (a, aCid) = await EnterAsync(166);
        await using var _a = a;
        var (b, bCid) = await EnterAsync(167);
        await using var _b = b;
        var r = await SayAsync(a, "@noask");
        Assert.Equal(["Autorejecting is activated."], r.Lines);

        // clif_parse_TradeRequest: msg 392 to the asker, msg 393 with the asker's name to a
        await b.Map!.SendAsync(new CzReqExchangeItem { Aid = a.Aid });
        var bPackets = await b.Map.DrainAsync(1);
        var aPackets = await a.Map!.DrainAsync(0.5);
        Assert.Equal(["You request has been rejected by autoreject option."], ColorLines(bPackets));
        Assert.Equal([$"Autorejected trade request from {b.Name}."], ColorLines(aPackets));
        Assert.DoesNotContain(aPackets, p => Id(p) == ZcReqExchangeItem2.PacketId);

        // guild_invite: msg 395
        Assert.Equal(0, MakeResult((await SayAsync(b, "@guild NA" + Guid.NewGuid().ToString("N")[..10], ZcResultMakeGuild.PacketId)).Packets));
        await b.Map.SendAsync(new CzReqJoinGuild2 { Name = TestClient.Str(a.Name!) });
        bPackets = await b.Map.DrainAsync(1);
        aPackets = await a.Map.DrainAsync(0.5);
        Assert.Equal(["You request has been rejected by autoreject option."], ColorLines(bPackets));
        Assert.Equal([$"Autorejected guild invite from {b.Name}."], ColorLines(aPackets));
        Assert.DoesNotContain(aPackets, p => Id(p) == ZcReqJoinGuild.PacketId);

        r = await SayAsync(a, "@noask");
        Assert.Equal(["Autorejecting is deactivated."], r.Lines);
        await b.Map.SendAsync(new CzReqJoinGuild2 { Name = TestClient.Str(a.Name!) });
        await a.Map.ExpectAsync(ZcReqJoinGuild.PacketId);
        Assert.Equal(0, GuildOf(aCid));
        Assert.True(GuildOf(bCid) > 0);

        var mcp = await f.Server.Gm.RunAsync(Caller.Gm(1, 99), 0, "@noask");
        Assert.Equal("Character not found.\n@noask failed.", mcp.Message);
    }

    [Fact]
    public async Task LeavingTheGuildCancelsATradeHoldingAGuildBoundItem()
    {
        var (m, mCid) = await EnterAsync(168);
        await using var _m = m;
        var (n, nCid) = await EnterAsync(169);
        await using var _n = n;
        var guildId = await GuildOfTwoAsync(m, mCid, n, nCid, "TB" + Guid.NewGuid().ToString("N")[..10]);
        var nCtx = new CallContext(Caller.System, nCid);
        Assert.True(f.Server.Api.Skill.SetSkill(nCtx, 1, 1).Ok); // NV_BASIC: basic_skill_check (clif.cpp:12516-12519)
        Assert.Equal(0, f.Server.Api.Inventory.Count(nCtx, 502).Value);
        Assert.DoesNotContain((await SayAsync(n, "@itembound 502 1 2")).Lines, l => l.Contains("failed"));
        var index = f.Server.Api.Player.GetDetail(System, nCid).Value!.Items.First(i => i.ItemId == 502).Index;

        await n.Map!.SendAsync(new CzReqExchangeItem { Aid = m.Aid });
        await m.Map!.ExpectAsync(ZcReqExchangeItem2.PacketId);
        await m.Map.SendAsync(new CzAckExchangeItem { Result = 3 });
        await n.Map.ExpectAsync(ZcAckExchangeItem2.PacketId);
        await n.Map.SendAsync(new CzAddExchangeItem { Index = (ushort)(index + 2), Amount = 1 });
        Assert.Equal(0, ZcAckAddExchangeItem.Decode(await n.Map.ExpectAsync(ZcAckAddExchangeItem.PacketId)).Result);
        await m.Map.ExpectAsync(ZcAddExchangeItem3.PacketId);

        await n.Map.SendAsync(new CzReqLeaveGuild { GuildId = (uint)guildId, Aid = n.Aid, Cid = (uint)nCid, Message = TestClient.Str("bye") });
        var nPackets = await n.Map.DrainAsync(1);
        // the inter actor lets the member go; on a busy machine that can take more than a second
        for (var i = 0; !nPackets.Exists(b => Id(b) == ZcAckLeaveGuild.PacketId) && i < 18; i++)
            nPackets.AddRange(await n.Map.DrainAsync(0.5));
        var mPackets = await m.Map.DrainAsync(0.5);
        var cancel = nPackets.FindIndex(b => Id(b) == ZcCancelExchangeItem.PacketId);
        Assert.True(cancel >= 0);
        Assert.True(cancel < nPackets.FindIndex(b => Id(b) == ZcAckLeaveGuild.PacketId)); // before the withdraw
        Assert.Contains(mPackets, b => Id(b) == ZcCancelExchangeItem.PacketId);
        Assert.Equal(0, GuildOf(nCid));
        // guild_retrieveitembound: no guild storage skill, so the item is gone
        Assert.Equal(0, f.Server.Api.Inventory.Count(nCtx, 502).Value);
    }
}
