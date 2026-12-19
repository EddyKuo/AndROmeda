// The reply of @blvl, @jlvl and @guildlvup reaches the client where rAthena sends it, in the middle of the command, not
// after it (rathena src/map/atcommand.cpp:1664-1740 ACMD_FUNC(baselevelup), 1745-1795 ACMD_FUNC(joblevelup), 3164-3199
// ACMD_FUNC(guildlevelup), commit 1c33058, GPL-3.0). ro_server sent it after every packet of the command before perm48.
using System.Buffers.Binary;
using System.Text;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class GmMidwayMessageTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private static int IndexOfChat(List<byte[]> packets, string text) =>
        packets.FindIndex(p => Id(p) == ZcNotifyPlayerchat.PacketId
                               && Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).TrimEnd('\0') == text);

    private static int IndexOfPar(List<byte[]> packets, int varId) =>
        packets.FindIndex(p => Id(p) == ZcParChange.PacketId && ZcParChange.Decode(p).VarId == varId);

    private async Task<TestClient> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 150, 185, group: 99);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        return c;
    }

    [Fact]
    public async Task BlvlSaysRaisedBeforeTheStatusUpdatesAndLoweredBeforeTheRecalc()
    {
        await using var c = await EnterAsync();
        await c.SayAsync("@blvl 5");
        var up = await c.Map!.DrainAsync(1);
        var raised = IndexOfChat(up, "Base level raised.");
        Assert.True(raised >= 0);
        // clif_misceffect before the message, clif_updatestatus(SP_STATUSPOINT ... SP_BASELEVEL) after it
        Assert.True(raised < IndexOfPar(up, 9), "msg 21 before SP_STATUSPOINT");
        Assert.True(raised < IndexOfPar(up, 11), "msg 21 before SP_BASELEVEL");

        await c.SayAsync("@blvl -2");
        var down = await c.Map.DrainAsync(1);
        var lowered = IndexOfChat(down, "Base level lowered.");
        Assert.True(lowered >= 0);
        Assert.True(lowered < IndexOfPar(down, 11), "msg 22 before SP_BASELEVEL");
        // before status_calc_pc's packets too (atcommand.cpp:1719-1720): ahead of every ZC_PAR_CHANGE
        Assert.True(lowered < down.FindIndex(p => Id(p) == ZcParChange.PacketId), "msg 22 before status_calc_pc");
    }

    [Fact]
    public async Task JlvlSaysRaisedBeforeTheStatusUpdates()
    {
        await using var c = await EnterAsync();
        await c.SayAsync("@jlvl 3");
        var up = await c.Map!.DrainAsync(1);
        var raised = IndexOfChat(up, "Job level raised.");
        Assert.True(raised >= 0);
        Assert.True(raised < IndexOfPar(up, 55), "msg 24 before SP_JOBLEVEL");
        await c.SayAsync("@jlvl -1");
        var down = await c.Map.DrainAsync(1);
        var lowered = IndexOfChat(down, "Job level lowered.");
        Assert.True(lowered >= 0 && lowered < IndexOfPar(down, 55), "msg 25 before SP_JOBLEVEL");
    }

    [Fact]
    public async Task ACharCommandShowsTheMessageToTheGmNotToTheTarget()
    {
        await using var gm = await EnterAsync();
        var user = await f.NewAccountWithCharAsync("prontera", 151, 185);
        await using var target = new TestClient(f);
        await target.EnterMapAsync(user);
        await target.Map!.DrainAsync(0.5);
        await gm.SayAsync($"#blvl \"{target.Name}\" 2");
        Assert.True(IndexOfChat(await gm.Map!.DrainAsync(1), "Base level raised.") >= 0); // clif_displaymessage(fd): the GM
        var seen = await target.Map.DrainAsync(0.3);
        Assert.Equal(-1, IndexOfChat(seen, "Base level raised."));
        Assert.True(IndexOfPar(seen, 11) >= 0);
    }

    [Fact]
    public async Task GuildlvupSaysChangedBeforeTheGuildUpdate()
    {
        await using var c = await EnterAsync();
        var cid = (int)c.CharList!.Characters[0].Gid;
        Assert.True(f.Server.Api.Inventory.Give(new CallContext(Caller.System, cid), new ItemAmount(714, 1)).Ok);
        await c.Map!.SendAsync(new CzReqMakeGuild { Gid = (uint)cid, GuildName = Encoding.Latin1.GetBytes("M" + Guid.NewGuid().ToString("N")[..10]) });
        await c.Map.ExpectAsync(ZcGuildInfo.PacketId);
        await c.Map.DrainAsync(0.5);
        await c.SayAsync("@guildlvup 3");
        var packets = await c.Map.DrainAsync(1);
        var changed = IndexOfChat(packets, "Guild level changed.");
        // intif_guild_change_basicinfo goes to the char server first; its answer (the skill points) comes later
        var skills = packets.FindIndex(p => Id(p) == ZcGuildSkillinfo.PacketId);
        Assert.True(changed >= 0 && skills >= 0);
        Assert.True(changed < skills, "msg 179 before ZC_GUILD_SKILLINFO");
    }

    /// <summary>
    /// gm49: a script's atcommand runs is_atcommand with the attached player's sd (atcommand_sub, script.cpp:15739-15744),
    /// so the message goes to that player's fd in the middle of the command too.
    /// </summary>
    [Fact]
    public async Task AScriptsAtcommandShowsTheMessageMidwayToTheAttachedPlayer()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 152, 185);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Assert.True(f.Server.Api.Unit.RunAtCommand(new CallContext(Caller.Npc(0), cid), "@blvl 5").Ok);
        var up = await c.Map.DrainAsync(1);
        var raised = IndexOfChat(up, "Base level raised.");
        Assert.True(raised >= 0);
        Assert.True(raised < IndexOfPar(up, 11), "msg 21 before SP_BASELEVEL");
        Assert.Single(up, p => Id(p) == ZcNotifyPlayerchat.PacketId && Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).TrimEnd('\0') == "Base level raised.");
    }

    /// <summary>
    /// macro50: a script's charcommand "#blvl <name> ..." works on the named character, but is_atcommand's
    /// clif_displaymessage(fd, ...) goes to the fd that ran it, the attached player's (script.cpp:15730-15744).
    /// </summary>
    [Fact]
    public async Task AScriptsCharcommandShowsTheMessageToTheAttachedPlayerNotTheTarget()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 153, 185);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        var other = await f.NewAccountWithCharAsync("prontera", 154, 185);
        await using var target = new TestClient(f);
        await target.EnterMapAsync(other);
        await target.Map!.DrainAsync(0.5);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Assert.True(f.Server.Api.Unit.RunAtCommand(new CallContext(Caller.Npc(0), cid), $"#blvl \"{target.Name}\" 2").Ok);
        Assert.True(IndexOfChat(await c.Map.DrainAsync(1), "Base level raised.") >= 0);
        var seen = await target.Map.DrainAsync(0.3);
        Assert.Equal(-1, IndexOfChat(seen, "Base level raised."));
        Assert.True(IndexOfPar(seen, 11) >= 0);
    }
}
