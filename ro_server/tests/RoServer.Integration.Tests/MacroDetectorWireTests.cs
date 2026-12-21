// macro50: the macro detector over the wire, as rathena (commit 1c33058) does it, GPL-3.0: clif.cpp:25126-25202 (the
// captcha upload and preview), 25210-25305 (the check sent to the player and its answers), 25349-25377 (/macro_detector
// on a player), 25608-25638 (/macrochecker); atcommand.cpp:11414-11483 (@macrochecker); pc.cpp:15862-15886 (the block
// through chrif_req_login_operation), chrif.cpp:1047-1104 and char/char_mapif.cpp (the account state and msg 424).
using System.Buffers.Binary;
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class MacroDetectorWireTests(ServerFixture f)
{
    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

    private static bool IsChat(byte[] p, string text) =>
        Id(p) == ZcNotifyPlayerchat.PacketId && Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).TrimEnd('\0') == text;

    private static byte[] Fixed(string s, int size) => Encoding.Latin1.GetBytes(s)[..Math.Min(s.Length, size - 1)];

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

    [Fact]
    public async Task MacroCheckerAnswersWithTheResultThenTheMessage()
    {
        var (gm, _) = await EnterAsync("izlude", 128, 100, group: 99);
        await using var _gm = gm;
        var (pl, _) = await EnterAsync("izlude", 129, 100, group: 0);
        await using var _pl = pl;

        await gm.Map!.SendAsync(new CzGmChecker { MapName = Fixed("no_such_map", 16) });
        Assert.Equal(MacroDetector.CheckerUnknownMap, ZcGmChecker.Decode(await gm.Map.ExpectAsync(ZcGmChecker.PacketId)).Result);
        Assert.Contains(await gm.Map.DrainAsync(0.5), p => IsChat(p, "@macrochecker failed."));

        // pvp_y_1-1 and the other maps in npc/mapflag/nomacrochecker.txt? None in rAthena: set it on a map for the test
        f.Server.World.MapFlags.Values[("alberta", Core.World.MapFlags.NoMacroChecker)] = 1;
        try
        {
            await gm.SayAsync("@macrochecker alberta");
            Assert.Equal(MacroDetector.CheckerMapFlag, ZcGmChecker.Decode(await gm.Map.ExpectAsync(ZcGmChecker.PacketId)).Result);
        }
        finally { f.Server.World.MapFlags.Values.TryRemove(("alberta", Core.World.MapFlags.NoMacroChecker), out _); }
        await gm.Map.DrainAsync(0.3);

        // no map: the GM's own; the GM is not counted (same account), the player is
        await gm.SayAsync("@macrochecker");
        var got = await gm.Map.DrainAsync(1);
        var ack = got.FindIndex(p => Id(p) == ZcGmChecker.PacketId);
        Assert.Equal(MacroDetector.CheckerSuccess, ZcGmChecker.Decode(got[ack]).Result);
        var said = got.FindIndex(p => Id(p) == ZcNotifyPlayerchat.PacketId
            && Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).StartsWith("Macro detection has been started on ", StringComparison.Ordinal));
        Assert.True(said > ack, "msg 1538 after ZC_GM_CHECKER");

        // the map waits macrochecker_delay (10 minutes) before the next check
        await gm.Map.SendAsync(new CzGmChecker { MapName = Fixed("izlude", 16) });
        Assert.Equal(MacroDetector.CheckerCooldown, ZcGmChecker.Decode(await gm.Map.ExpectAsync(ZcGmChecker.PacketId)).Result);

        // a player without the command: nothing at all
        await pl.Map!.SendAsync(new CzGmChecker { MapName = Fixed("izlude", 16) });
        Assert.DoesNotContain(await pl.Map.DrainAsync(0.5), p => Id(p) == ZcGmChecker.PacketId);
    }

    [Fact]
    public async Task AnUploadedCaptchaChecksAPlayerAndThreeWrongAnswersBlockTheAccount()
    {
        var (gm, _) = await EnterAsync("morocc", 156, 93, group: 99);
        await using var _gm = gm;
        var (pl, target) = await EnterAsync("morocc", 157, 93, group: 0);
        var accountId = target.AccountId;

        // /macro_register: the answer and the size, then the image in pieces of 1024
        var image = Enumerable.Range(0, 1300).Select(i => (byte)(i * 13)).ToArray();
        await gm.Map!.SendAsync(new CzReqUploadMacroDetector { Answer = Fixed("ragnarok", 16), ImageSize = (ushort)image.Length });
        var key = ZcAckUploadMacroDetector.Decode(await gm.Map.ExpectAsync(ZcAckUploadMacroDetector.PacketId));
        Assert.Equal(0, key.CaptchaFlag);
        foreach (var part in image.Chunk(1024))
            await gm.Map.SendAsync(new CzUploadMacroDetectorCaptcha { CaptchaKey = key.CaptchaKey, ImageData = part.Select(b => new GuildByte { Value = b }).ToList() });
        await gm.Map.ExpectAsync(ZcCompleteUploadMacroDetectorCaptcha.PacketId);

        // a player without macro_detect may not report
        await pl.Map!.SendAsync(new CzReqApplyMacroDetector { Aid = (uint)accountId });
        Assert.Contains(await pl.Map.DrainAsync(0.5), p => IsChat(p, "Your GM level doesn't authorize you to perform this action."));

        // /macro_detector on the player: the GM gets MCR_MONITORING, the player the image (a random one of the list)
        await gm.Map.SendAsync(new CzReqApplyMacroDetector { Aid = (uint)accountId });
        Assert.Equal(MacroDetector.McrMonitoring, ZcAckApplyMacroDetector.Decode(await gm.Map.ExpectAsync(ZcAckApplyMacroDetector.PacketId)).Status);
        var size = ZcApplyMacroDetector.Decode(await pl.Map.ExpectAsync(ZcApplyMacroDetector.PacketId)).ImageSize;
        var received = 0;
        while (received < size) received += ZcApplyMacroDetectorCaptcha.Decode(await pl.Map.ExpectAsync(ZcApplyMacroDetectorCaptcha.PacketId)).ImageData.Count;
        await pl.Map.SendAsync(new CzCompleteApplyMacroDetectorCaptcha());
        var ask = ZcReqAnswerMacroDetector.Decode(await pl.Map.ExpectAsync(ZcReqAnswerMacroDetector.PacketId));
        Assert.Equal((3, 60000), (ask.RetryCount, ask.Timeout));
        // reported while checked: MCR_INPROGRESS
        await gm.Map.SendAsync(new CzReqApplyMacroDetector { Aid = (uint)accountId });
        Assert.Equal(MacroDetector.McrInProgress, ZcAckApplyMacroDetector.Decode(await gm.Map.ExpectAsync(ZcAckApplyMacroDetector.PacketId)).Status);

        // held while checked: no walking
        var (x, y) = (target.X, target.Y);
        await pl.Map.SendAsync(new CzRequestMove2 { Dest = new Pos((ushort)(x + 3), (ushort)y, 0) });
        await pl.Map.DrainAsync(0.5);
        Assert.Equal((x, y), (target.X, target.Y));

        // three wrong answers: the account is blocked (state 5), the player is told and dropped, the GM gets msg 424
        // (any captcha may have been picked, so the answer is one no captcha has)
        for (var i = 0; i < 3; i++)
            await pl.Map.SendAsync(new CzAckAnswerMacroDetector { Answer = Fixed("~wrong~", 16) });
        await TestWait.Until(() => f.Server.World.OnlineByChar(target.CharId) is null, what: "the blocked player");
        Assert.Equal(5, (await f.Server.Accounts.GetAsync(accountId))!.State);
        var name = target.Character.Name;
        Assert.Contains(await gm.Map.DrainAsync(1), p => IsChat(p, $"Login-serv has been asked to block the player '{name}'."));
        await pl.DisposeAsync();
    }

    [Fact]
    public async Task PermissionsAddedOrRemovedForOneCharacterCount()
    {
        // R6-6: pc_has_permission (clif.cpp:25130-25354) reads sd->permissions, the group's with @addperm / @rmvperm
        // (atcommand.cpp:10274-10365) on top; the macro packets checked the group alone
        var (pl, player) = await EnterAsync("payon", 160, 230, group: 0);
        await using var _pl = pl;
        player.SetPermission(PcPermission.MacroDetect, on: true); // @addperm macro_detect
        await pl.Map!.SendAsync(new CzReqApplyMacroDetector { Aid = 0 });
        var got = await pl.Map.DrainAsync(0.5);
        Assert.Contains(got, p => IsChat(p, "Character not found."));
        Assert.DoesNotContain(got, p => IsChat(p, "Your GM level doesn't authorize you to perform this action."));

        var (gm, live) = await EnterAsync("payon", 161, 230, group: 99);
        await using var _gm = gm;
        live.SetPermission(PcPermission.MacroRegister, on: false); // @rmvperm macro_register
        await gm.Map!.SendAsync(new CzReqUploadMacroDetector { Answer = Fixed("ragnarok", 16), ImageSize = 100 });
        got = await gm.Map.DrainAsync(0.5);
        Assert.Contains(got, p => IsChat(p, "Your GM level doesn't authorize you to perform this action."));
        Assert.DoesNotContain(got, p => Id(p) == ZcAckUploadMacroDetector.PacketId);
        await gm.Map.SendAsync(new CzReqPreviewMacroDetector { CaptchaId = 1 });
        Assert.Contains(await gm.Map.DrainAsync(0.5), p => IsChat(p, "Your GM level doesn't authorize you to perform this action."));
    }
}
