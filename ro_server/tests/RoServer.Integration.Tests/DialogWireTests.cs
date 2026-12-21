// A dialog driven through the Game API reaches the client as NPC dialog
// packets, and the client's answers resume the waiting script.
using System.Text;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class DialogWireTests(ServerFixture f)
{
    // The login event script (OnPCLoginEvent) may still hold the character's dialog session right after entering;
    // Dialog.Open answers Unavailable until it ends.
    private async Task NoDialogAsync(int charId)
    {
        await TestWait.Until(() => f.Server.Api.Dialogs.Current(charId) is null);
    }

    [Fact]
    public async Task SayNextMenuAndCloseOverTheWire()
    {
        const int npc = 110_000_123;
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.ExpectAsync(ZcConfigNotify.PacketId);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var api = f.Server.Api.Dialog;
        await NoDialogAsync(charId);
        var open = api.Open(new CallContext(Caller.System, charId), npc);
        Assert.True(open.Ok);
        var ctx = new CallContext(Caller.System, charId, open.Value);

        var script = Task.Run(async () =>
        {
            api.Say(ctx, TextBytes.From("[Guide]"));
            var next = await api.Next(ctx);
            var pick = await api.Choose(ctx, TextBytes.From("Yes:No"));
            var close = await api.Close(ctx);
            return (next.Code, pick.Value, close.Code);
        });

        var say = ZcSayDialog.Decode(await c.Map.ExpectAsync(ZcSayDialog.PacketId));
        Assert.Equal((uint)npc, say.NpcId);
        Assert.Equal("[Guide]", Encoding.Latin1.GetString(say.Message));
        Assert.Equal(8 + 7 + 1, c.Map.Received[^1].Length); // one terminating zero, like rathena
        await c.Map.ExpectAsync(ZcWaitDialog.PacketId);
        await c.Map.SendAsync(new CzReqNextScript { NpcId = npc });
        var menu = ZcMenuList.Decode(await c.Map.ExpectAsync(ZcMenuList.PacketId));
        Assert.Equal("Yes:No", Encoding.Latin1.GetString(menu.Menu));
        await c.Map.SendAsync(new CzChooseMenu { NpcId = npc, Choice = 2 });
        await c.Map.ExpectAsync(ZcCloseDialog.PacketId);
        await c.Map.SendAsync(new CzCloseDialog { NpcId = npc });
        Assert.Equal((ResultCode.Ok, 2, ResultCode.Ok), await script.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    // is_atcommand (rathena atcommand.cpp:11960-11962): in an NPC dialog a player whose group lacks command_enable types
    // a command as normal chat (disable_atcommand_on_npc, set by script_attach_state from atcommand_disable_npc,
    // script.cpp:4364); after the dialog the same command runs. Local batch 35.
    [Fact]
    public async Task ACommandTypedInADialogIsChatForAGroupWithoutCommandEnable()
    {
        const int npc = 110_000_125;
        var user = await f.NewAccountWithCharAsync(group: 1); // Super Player: @noask, no command_enable
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.ExpectAsync(ZcConfigNotify.PacketId);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var api = f.Server.Api.Dialog;
        await NoDialogAsync(charId);
        var open = api.Open(new CallContext(Caller.System, charId), npc);
        Assert.True(open.Ok);
        var ctx = new CallContext(Caller.System, charId, open.Value);
        var script = Task.Run(async () =>
        {
            api.Say(ctx, TextBytes.From("[Guide]"));
            var next = await api.Next(ctx);
            var close = await api.Close(ctx);
            return (next.Code, close.Code);
        });
        await c.Map.ExpectAsync(ZcWaitDialog.PacketId);

        async Task<List<string>> Say(string text)
        {
            await c.SayAsync(text);
            return (await c.Map.DrainAsync(1)).Where(b => BitConverter.ToUInt16(b, 0) == ZcNotifyPlayerchat.PacketId)
                .Select(b => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(b).Message).TrimEnd('\0')).ToList();
        }
        Assert.Equal([$"{c.Name} : @noask"], await Say("@noask")); // chat: the command did not run
        await c.Map.SendAsync(new CzReqNextScript { NpcId = npc });
        await c.Map.ExpectAsync(ZcCloseDialog.PacketId);
        await c.Map.SendAsync(new CzCloseDialog { NpcId = npc });
        Assert.Equal((ResultCode.Ok, ResultCode.Ok), await script.WaitAsync(TimeSpan.FromSeconds(5)));
        await NoDialogAsync(charId);
        Assert.Equal(["Autorejecting is activated."], await Say("@noask"));
    }

    // clif_parse_NpcSelectMenu (rathena clif.cpp:13328-13333): an option past the menu's count kicks the player with
    // SC_NOTIFY_BAN 15 (clif_GM_kick). 2026-12-16 NPC crawl against rAthena: geffen's Bard, a 2-entry menu answered 3.
    // The empty option of "Yes::No" does not count (menu_countoptions), so 3 is past the end.
    [Fact]
    public async Task AMenuAnswerPastTheOptionsKicksThePlayer()
    {
        const int npc = 110_000_124;
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.ExpectAsync(ZcConfigNotify.PacketId);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var api = f.Server.Api.Dialog;
        await NoDialogAsync(charId);
        var open = api.Open(new CallContext(Caller.System, charId), npc);
        Assert.True(open.Ok);
        var ctx = new CallContext(Caller.System, charId, open.Value);
        var script = Task.Run(async () => (await api.Choose(ctx, TextBytes.From("Yes::No"))).Code);

        await c.Map.ExpectAsync(ZcMenuList.PacketId);
        await c.Map.SendAsync(new CzChooseMenu { NpcId = npc, Choice = 3 });
        Assert.Equal(15, ScNotifyBan.Decode(await c.Map.ExpectAsync(ScNotifyBan.PacketId)).ErrorCode);
        Assert.Equal(ResultCode.Cancelled, await script.WaitAsync(TimeSpan.FromSeconds(5)));
        await TestWait.Until(() => f.Server.World.OnlineByChar(charId) is null);
        Assert.Null(f.Server.World.OnlineByChar(charId));
    }

    // R7 dialog fix: the client closes the window (CZ_CLOSE_DIALOG) at a menu. npc_scriptcont(closing) ends the script
    // there (rathena npc.cpp:2343-2349, RERUNLINE -> END); before the fix the answer was dropped and sd->npc_id stayed
    // set, so every walk request was refused (pc_cant_act) until the player logged out.
    [Fact]
    public async Task ClosingAtAMenuEndsTheDialogAndThePlayerWalksAgain()
    {
        const int npc = 110_000_126;
        var user = await f.NewAccountWithCharAsync("prontera", 150, 180);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.ExpectAsync(ZcConfigNotify.PacketId);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var api = f.Server.Api.Dialog;
        await NoDialogAsync(charId);
        var open = api.Open(new CallContext(Caller.System, charId), npc);
        Assert.True(open.Ok);
        var ctx = new CallContext(Caller.System, charId, open.Value);
        var script = Task.Run(async () => (await api.Choose(ctx, TextBytes.From("Yes:No"))).Code);

        await c.Map.ExpectAsync(ZcMenuList.PacketId);
        await c.Map.SendAsync(new CzCloseDialog { NpcId = npc });
        Assert.Equal(ResultCode.SessionClosed, await script.WaitAsync(TimeSpan.FromSeconds(5)));
        await NoDialogAsync(charId);
        await c.Map.SendAsync(new CzRequestMove2 { Dest = new Pos(152, 180, 0) });
        await c.Map.ExpectAsync(ZcNotifyPlayermove.PacketId);
    }

    // pc_dead closes the dialog (pc_close_npc(sd, 2), rathena pc.cpp:9871); respawning drops one opened since, as the
    // save point warp does not go through Movement.Warp (which cancels with Warped).
    [Fact]
    public async Task DyingAndRespawningEndTheDialog()
    {
        const int npc = 110_000_127;
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.ExpectAsync(ZcConfigNotify.PacketId);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var api = f.Server.Api.Dialog;
        await NoDialogAsync(charId);
        var open = api.Open(new CallContext(Caller.System, charId), npc);
        var ctx = new CallContext(Caller.System, charId, open.Value);
        var script = Task.Run(async () =>
        {
            api.Say(ctx, TextBytes.From("[Guide]"));
            return (await api.Next(ctx)).Code;
        });
        await c.Map.ExpectAsync(ZcWaitDialog.PacketId);
        var live = f.Server.World.OnlineByChar(charId)!;
        var map = live.Map!;
        await map.Actor.Ask(() => { RoServer.Core.Battle.Combat.PcDead(map, live, null); return 0; });
        Assert.Equal(ResultCode.SessionClosed, await script.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Null(f.Server.Api.Dialogs.Current(charId));

        Assert.True(api.Open(new CallContext(Caller.System, charId), npc).Ok); // a dialog the dead player got since
        await c.Map.SendAsync(new CzRestart { Type = 0 });
        await TestWait.Until(() => f.Server.Api.Dialogs.Current(charId) is null);
        Assert.Null(f.Server.Api.Dialogs.Current(charId));
    }
}
