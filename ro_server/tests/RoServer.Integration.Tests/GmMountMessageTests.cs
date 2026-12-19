// Where @mount and @mount2 print their lines (rathena src/map/atcommand.cpp:5007-5090 ACMD_FUNC(mount_peco), 10131-10141
// ACMD_FUNC(mount2), commit 1c33058, GPL-3.0): the dragon, warg and Mado Gear lines and both @mount2 lines go to the
// player's own client (sd->fd) before the option or status changes; the Peco Peco lines go to the GM (fd) after it.
// Live batch 47 (cu): rAthena sent "You have mounted your Mado Gear." before pc_setmadogear's packets, ro_server after.
using System.Buffers.Binary;
using System.Text;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class GmMountMessageTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private static int IndexOfChat(List<byte[]> packets, string text) =>
        packets.FindIndex(p => Id(p) == ZcNotifyPlayerchat.PacketId
                               && Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).TrimEnd('\0') == text);

    private static int IndexOf(List<byte[]> packets, ushort id) => packets.FindIndex(p => Id(p) == id);

    private async Task<TestClient> EnterAsync(int job)
    {
        var user = await f.NewAccountWithCharAsync("prontera", 150, 185, group: 99);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        await c.SayAsync($"@jobchange {job}");
        await c.SayAsync("@allskill");
        await c.Map.DrainAsync(1);
        return c;
    }

    [Theory]
    [InlineData(4058, "You have mounted your Mado Gear.", "You have released your Mado Gear.")] // MAPID_MECHANIC
    [InlineData(4054, "You have mounted your Dragon.", "You have released your Dragon.")] // MAPID_RUNE_KNIGHT
    [InlineData(4056, "You have mounted your Warg.", "You have released your Warg.")] // MAPID_RANGER
    public async Task TheThirdJobMountsSayItBeforeTheOptionChanges(int job, string on, string off)
    {
        await using var c = await EnterAsync(job);
        await c.SayAsync("@mount");
        var up = await c.Map!.DrainAsync(1);
        var said = IndexOfChat(up, on);
        var option = IndexOf(up, ZcStateChange.PacketId); // pc_setoption: clif_changeoption
        Assert.True(said >= 0 && option >= 0, $"{said} {option}");
        Assert.True(said < option, "the line before pc_setoption / pc_setmadogear");
        await c.SayAsync("@mount");
        var down = await c.Map.DrainAsync(1);
        said = IndexOfChat(down, off);
        option = IndexOf(down, ZcStateChange.PacketId);
        Assert.True(said >= 0 && option >= 0, $"{said} {option}");
        Assert.True(said < option, "the release line before the option change");
    }

    [Fact]
    public async Task ThePecoPecoLinesComeAfterTheOptionChange()
    {
        await using var c = await EnterAsync(7); // JOB_KNIGHT
        await c.SayAsync("@mount");
        var up = await c.Map!.DrainAsync(1);
        var said = IndexOfChat(up, "You have mounted a Peco Peco.");
        var option = IndexOf(up, ZcStateChange.PacketId);
        Assert.True(said >= 0 && option >= 0, $"{said} {option}");
        Assert.True(option < said, "clif_displaymessage(fd, msg 102) after pc_setoption (atcommand.cpp:5078-5079)");
    }

    [Fact]
    public async Task Mount2SaysBothLinesBeforeTheStatus()
    {
        await using var c = await EnterAsync(0);
        await c.SayAsync("@mount2");
        var up = await c.Map!.DrainAsync(1);
        var notice = IndexOfChat(up, "NOTICE: If you crash with mount your LUA is outdated.");
        var mounted = IndexOfChat(up, "You have mounted.");
        var icon = IndexOf(up, ZcMsgStateChange3.PacketId); // sc_start SC_ALL_RIDING: clif_status_change
        Assert.True(notice >= 0 && mounted > notice && icon >= 0, $"{notice} {mounted} {icon}");
        Assert.True(mounted < icon, "msg 1363 before sc_start");
        await c.SayAsync("@mount2");
        var down = await c.Map.DrainAsync(1);
        var released = IndexOfChat(down, "You have released your mount.");
        var off = IndexOf(down, ZcMsgStateChange.PacketId);
        Assert.True(released >= 0 && off >= 0 && released < off, $"{released} {off}");
    }

    [Fact]
    public async Task ACharCommandMountShowsTheMadoGearLineToTheTarget()
    {
        await using var gm = await EnterAsync(0);
        await using var target = await EnterAsync(4058);
        await gm.SayAsync($"#mount \"{target.Name}\"");
        var seen = await target.Map!.DrainAsync(1);
        var said = IndexOfChat(seen, "You have mounted your Mado Gear."); // clif_displaymessage(sd->fd, ...): the target
        var option = IndexOf(seen, ZcStateChange.PacketId);
        Assert.True(said >= 0 && option >= 0 && said < option, $"{said} {option}");
        Assert.Equal(-1, IndexOfChat(await gm.Map!.DrainAsync(0.3), "You have mounted your Mado Gear."));
    }
}
