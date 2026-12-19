// feat46: @mute / @unmute / @mutearea typed in chat. Expected answers come from rathena (commit 1c33058), GPL-3.0:
// atcommand.cpp:7809-7837, 7907-7942, 8836-8853 and conf/msg_conf/map_msg.conf 3, 1234-1237, 1297; clif_manner_message
// (clif.cpp:9586-9596) and clif_GM_silence (clif.cpp:9603-9611).
using System.Buffers.Binary;
using System.Text;
using RoServer.Core.Status;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class Feat46MuteWireTests(ServerFixture f)
{
    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

    private static async Task<(List<string> Lines, List<byte[]> Packets)> SayAsync(TestClient c, string text)
    {
        await c.SayAsync(text);
        var all = await c.Map!.DrainAsync(1);
        var lines = all.Where(b => Id(b) == ZcNotifyPlayerchat.PacketId)
            .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0')).ToList();
        return (lines, all);
    }

    [Fact]
    public async Task MuteAndUnmuteFromChat()
    {
        var gmUser = await f.NewAccountWithCharAsync("izlude", 128, 110, 99);
        var plUser = await f.NewAccountWithCharAsync("izlude", 130, 110);
        await using var gm = new TestClient(f);
        await gm.EnterMapAsync(gmUser);
        await using var pl = new TestClient(f);
        await pl.EnterMapAsync(plUser);
        await gm.Map!.DrainAsync(0.5);
        await pl.Map!.DrainAsync(0.5);
        var name = "C" + plUser[1..];
        var target = f.Server.World.OnlineByAccount((int)pl.Aid)!;

        var (lines, _) = await SayAsync(gm, "@mute");
        Assert.Contains("Usage: @mute <time> <char name>", lines);
        (lines, _) = await SayAsync(gm, "@mute 5 nobody46");
        Assert.Contains("Character not found.", lines);

        var (gmLines, gmPackets) = await SayAsync(gm, "@mute 5 " + name);
        Assert.DoesNotContain(gmLines, l => l.Contains("failed"));
        Assert.Contains(gmPackets, b => Id(b) == ZcAckGiveMannerPoint.PacketId && ZcAckGiveMannerPoint.Decode(b).Result == 0);
        var seen = await pl.Map.DrainAsync(0.5);
        Assert.Contains(seen, b => Id(b) == ZcAckGiveMannerPoint.PacketId && ZcAckGiveMannerPoint.Decode(b).Result == 5);
        Assert.Contains(seen, b => Id(b) == ZcNotifyMannerPointGiven.PacketId && ZcNotifyMannerPointGiven.Decode(b).Type == 1);
        Assert.Equal(-5, target.Character.Manner);
        Assert.True(await target.Map!.Actor.Ask(() => target.Sc.Has(Sc.NoChat)));

        (lines, _) = await SayAsync(gm, "@unmute " + name);
        Assert.Contains("Player unmuted.", lines);
        Assert.Equal(0, target.Character.Manner);
        (lines, _) = await SayAsync(gm, "@unmute " + name);
        Assert.Contains("Player is not muted.", lines);
        (lines, _) = await SayAsync(gm, "@unmute");
        Assert.Contains("Please enter a player name (usage: @unmute <char name>).", lines);

        (lines, _) = await SayAsync(gm, "@stfu");
        Assert.Contains("Please enter a time in minutes (usage: @mutearea/@stfu <time in minutes>).", lines);
        await SayAsync(gm, "@stfu 2");
        Assert.Equal(-2, target.Character.Manner);
        await SayAsync(gm, "@mutearea -2");
        Assert.Equal(0, target.Character.Manner);
    }
}
