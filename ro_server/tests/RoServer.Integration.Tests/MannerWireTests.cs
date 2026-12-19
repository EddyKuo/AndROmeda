// The manner system (Core/Status/Manner.cs) over real sockets. Expected answers come from rathena (commit 1c33058),
// GPL-3.0: clif.cpp:10927-10928 starts SC_NOCHAT at the first LoadEnd of a player with a negative manner,
// status.cpp:11138-11147 (val1 = manner_system, clif_changemanner), atcommand.cpp:11964-11966 (MANNER_NOCOMMAND swallows
// every line, the chat included), clif.cpp:11624-11668 (emotions are not muted). Live batch 44 (emu): rathena muted a manner -5 player, ro_server did not.
using System.Buffers.Binary;
using System.Text;
using Dapper;
using RoServer.Core.Status;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class MannerWireTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    [Fact]
    public async Task ANegativeMannerMutesThePlayerAtLogin()
    {
        var user = await f.NewAccountWithCharAsync("izlude", 128, 114, 99);
        await using (var db = await f.Db.OpenAsync())
            await db.ExecuteAsync("UPDATE \"char\" SET manner = -5 WHERE name = @name", new { name = "C" + user[1..] });
        await using var a = new TestClient(f);
        await a.EnterMapAsync(user);
        var login = await a.Map!.DrainAsync(1);
        // clif_changemanner's SP_MANNER update (ZC_PAR_CHANGE var 4) after the status block
        Assert.Contains(login, b => Id(b) == ZcParChange.PacketId && ZcParChange.Decode(b) is { VarId: 4, Count: -5 });
        var p = f.Server.World.OnlineByAccount((int)a.Aid)!;
        Assert.Equal(15, await p.Map!.Actor.Ask(() => Manner.Flags(p))); // manner_system default 15
        await p.Map.Actor.Ask(() => p.Skills[1] = 9); // NV_BASIC 9 for the emotion

        var other = await f.NewAccountWithCharAsync("izlude", 129, 114);
        await using var b = new TestClient(f);
        await b.EnterMapAsync(other);
        await b.Map!.DrainAsync(0.5);
        await a.Map.DrainAsync(0.2);

        await a.SayAsync("@where"); // MANNER_NOCOMMAND: swallowed, no answer
        await a.SayAsync("hello"); // and so is chat
        await a.Map.SendAsync(new CzReqEmotion { EmotionType = 1 }); // clif_parse_Emotion checks no status: it still shows
        Assert.DoesNotContain(await a.Map.DrainAsync(1), x => Id(x) == ZcNotifyPlayerchat.PacketId);
        var seen = await b.Map.DrainAsync(0.5);
        Assert.DoesNotContain(seen, x => Id(x) == ZcNotifyChat.PacketId);
        Assert.Contains(seen, x => Id(x) == ZcEmotion.PacketId);
    }
}
