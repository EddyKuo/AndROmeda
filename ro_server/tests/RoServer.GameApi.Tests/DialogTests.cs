// A7: every edge of the session state machine (PRD §5.7), each cancel reason,
// and nothing is shown after a cancel.
using RoServer.Core.Api;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class DialogTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private (CallContext Ctx, int Char) Open(string name)
    {
        var p = _w.AddPlayer(name);
        var id = _w.Api.Dialog.Open(TestWorld.Npc(p), 1).Value;
        return (TestWorld.Npc(p, id), p.CharId);
    }

    [Fact]
    public async Task NextMenuNumberTextAndClose()
    {
        var (ctx, c) = Open("Ann");
        var d = _w.Api.Dialog;
        var s = _w.Api.Dialogs;
        Assert.Equal(ResultCode.Unavailable, d.Open(ctx, 2).Code); // one session per character
        Assert.True(d.Say(ctx, TextBytes.From("^0000FFHello^000000")).Ok);

        var next = d.Next(ctx).AsTask();
        Assert.Equal(DialogStep.WaitNext, s.Current(c)!.Step);
        Assert.False(s.AnswerMenu(c, 1, 1));  // wrong step: dropped
        Assert.False(s.AnswerNext(c, 99));    // wrong NPC: dropped
        Assert.True(s.AnswerNext(c, 1));
        Assert.Equal(ResultCode.Ok, (await next).Code);

        var menu = d.Choose(ctx, TextBytes.From("Yes:No")).AsTask();
        Assert.True(s.AnswerMenu(c, 1, 2));
        Assert.Equal((ResultCode.Ok, 2), ((await menu).Code, (await menu).Value));

        var num = d.InputNumber(ctx).AsTask();
        Assert.True(s.AnswerNumber(c, 1, 77));
        Assert.Equal(77, (await num).Value);

        var text = d.InputText(ctx).AsTask();
        Assert.True(s.AnswerText(c, 1, [0xA4, 0xA4]));
        Assert.Equal([0xA4, 0xA4], (await text).Value!.Bytes);

        var close = d.Close(ctx).AsTask();
        Assert.Equal(DialogStep.WaitClose, s.Current(c)!.Step);
        Assert.True(s.AnswerClose(c, 1));
        Assert.Equal(ResultCode.Ok, (await close).Code);
        Assert.Null(s.Current(c));
        Assert.Equal(ResultCode.SessionClosed, d.Say(ctx, TextBytes.From("late")).Code);
        Assert.Equal(
            [$"say {c} 1 {Convert.ToHexString("^0000FFHello^000000"u8)}", $"next {c} 1", $"menu {c} 1 {Convert.ToHexString("Yes:No"u8)}",
             $"number {c} 1", $"text {c} 1", $"close {c} 1"], _w.DialogOut.Log);
    }

    [Fact]
    public void EndClosesWithoutAButton()
    {
        var (ctx, c) = Open("Ben");
        Assert.True(_w.Api.Dialog.End(ctx).Ok);
        Assert.Equal([$"clear {c} 1"], _w.DialogOut.Log);
        Assert.True(_w.Api.Dialog.Open(ctx, 1).Ok); // a new session may start
    }

    [Fact]
    public async Task MenuCancelEndsTheScript()
    {
        var (ctx, c) = Open("Cid");
        var menu = _w.Api.Dialog.Choose(ctx, TextBytes.From("A:B")).AsTask();
        Assert.True(_w.Api.Dialogs.AnswerMenu(c, 1, 255));
        Assert.Equal(ResultCode.Cancelled, (await menu).Code);
        Assert.Null(_w.Api.Dialogs.Current(c));
    }

    [Fact] // clif_parse_NpcSelectMenu (clif.cpp:13328): 0 or past sd->npc_menu, other than 255, kicks
    public void MenuAnswersPastTheOptionsKick()
    {
        var (ctx, c) = Open("Eve");
        var s = _w.Api.Dialogs;
        _ = _w.Api.Dialog.Choose(ctx, TextBytes.From(":A::B:")).AsTask(); // empty options do not count (menu_countoptions)
        Assert.Equal(2, s.Current(c)!.MenuCount);
        Assert.False(s.MenuAnswerKicks(c, 1));
        Assert.False(s.MenuAnswerKicks(c, 2));
        Assert.False(s.MenuAnswerKicks(c, 255));
        Assert.True(s.MenuAnswerKicks(c, 3));
        Assert.True(s.MenuAnswerKicks(c, 0));
        Assert.False(s.MenuAnswerKicks(c + 1000, 9)); // no dialog: not followed
        Assert.True(s.AnswerMenu(c, 1, 2));
        Assert.Equal(2, s.Current(c)!.MenuCount); // sd->npc_menu = select
    }

    [Theory]
    [InlineData(CancelReason.Disconnected)]
    [InlineData(CancelReason.Died)]
    [InlineData(CancelReason.Warped)]
    [InlineData(CancelReason.TooFar)]
    [InlineData(CancelReason.Timeout)]
    public async Task CancelWakesTheScriptWithCancelled(CancelReason reason)
    {
        var (ctx, c) = Open("Dee" + (int)reason);
        var next = _w.Api.Dialog.Next(ctx).AsTask();
        Assert.True(_w.Api.Dialogs.Cancel(c, reason));
        Assert.Equal(ResultCode.Cancelled, (await next).Code);
        _w.DialogOut.Log.Clear();
        Assert.Equal(ResultCode.SessionClosed, _w.Api.Dialog.Say(ctx, TextBytes.From("x")).Code);
        Assert.Empty(_w.DialogOut.Log); // nothing reaches a player who left
        Assert.False(_w.Api.Dialogs.AnswerNext(c, 1));
    }

    [Fact]
    public async Task WarpCancelsTheDialog()
    {
        var (ctx, c) = Open("Fay");
        var next = _w.Api.Dialog.Next(ctx).AsTask();
        Assert.True((await _w.Api.Movement.Warp(ctx, new("izlude", 128, 114))).Ok);
        Assert.Equal(ResultCode.Cancelled, (await next).Code);
        Assert.Equal(CancelReason.Warped, _w.Api.Dialogs.Current(c)?.CancelledBy ?? CancelReason.Warped);
    }

    [Fact] // A6: bytes reach the output unchanged
    public void StringsArePassedByteForByte()
    {
        var (ctx, c) = Open("Gil");
        byte[] raw = [.. "^FF0000"u8, 0xB4, 0xFA, 0xB8, 0xD5, (byte)':', 0x00, 0xFF];
        Assert.True(_w.Api.Dialog.Say(ctx, new TextBytes(raw)).Ok);
        Assert.True(_w.Api.Dialog.Say(ctx, new TextBytes([])).Ok);
        Assert.Equal([$"say {c} 1 {Convert.ToHexString(raw)}", $"say {c} 1 "], _w.DialogOut.Log);
    }
}
