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

    // User decision 2026-12-21 (R7 dialog fix): the server ends a dialog with ZC_CLOSE_DIALOG like pc_close_npc
    // (pc.cpp:9753-9757), not with ZC_CLEAR_DIALOG, which only the script `clear` command sends (script.cpp:4975-4988).
    [Fact]
    public void EndSendsTheCloseButton()
    {
        var (ctx, c) = Open("Ben");
        Assert.True(_w.Api.Dialog.End(ctx).Ok);
        Assert.Equal([$"close {c} 1"], _w.DialogOut.Log);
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

    [Fact] // clif_parse_LoadEndAck: a portal took the player along while the dialog waited (HazyForest.txt, F_Mora_Mist)
    public async Task ArrivingSomewhereEndsADialogThatWaits()
    {
        var (ctx, c) = Open("Moe");
        _w.Api.LoadEnd(c);
        Assert.NotNull(_w.Api.Dialogs.Current(c)); // the script runs: it warped its own player and goes on
        var close = _w.Api.Dialog.Close(ctx).AsTask();
        _w.DialogOut.Log.Clear();
        _w.Api.LoadEnd(c);
        Assert.Equal(ResultCode.SessionClosed, (await close).Code);
        Assert.Null(_w.Api.Dialogs.Current(c));
        Assert.Empty(_w.DialogOut.Log);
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

    // ---- CZ_CLOSE_DIALOG at each step: npc_scriptcont(sd, id, closing = true) (rathena npc.cpp:2331-2352) ----

    [Fact] // next waits in STOP: closing runs the script on (STOP -> RUN); the next mes opens the window again
    public async Task CloseAtNextGoesOn()
    {
        var (ctx, c) = Open("Hal");
        var next = _w.Api.Dialog.Next(ctx).AsTask();
        Assert.True(_w.Api.Dialogs.AnswerClose(c, 1));
        Assert.Equal(ResultCode.Ok, (await next).Code);
        Assert.Equal(DialogStep.Running, _w.Api.Dialogs.Current(c)!.Step);
        Assert.True(_w.Api.Dialog.Say(ctx, TextBytes.From("more")).Ok);
    }

    [Fact] // close2 waits in STOP too: the script goes on with the session open
    public async Task CloseAtClose2GoesOn()
    {
        var (ctx, c) = Open("Ian");
        var close2 = _w.Api.Dialog.CloseButton(ctx).AsTask();
        Assert.True(_w.Api.Dialogs.AnswerClose(c, 1));
        Assert.Equal(ResultCode.Ok, (await close2).Code);
        Assert.NotNull(_w.Api.Dialogs.Current(c));
    }

    public static TheoryData<int> InputSteps => [0, 1, 2];

    [Theory] // menu and input wait in RERUNLINE: closing ends the script, nothing is sent (the default case)
    [MemberData(nameof(InputSteps))]
    public async Task CloseAtAMenuOrAnInputBoxEndsTheScript(int step)
    {
        var (ctx, c) = Open("Jo" + step);
        var d = _w.Api.Dialog;
        Task<ResultCode> wait = step switch
        {
            0 => d.Choose(ctx, TextBytes.From("A:B")).AsTask().ContinueWith(t => t.Result.Code),
            1 => d.InputNumber(ctx).AsTask().ContinueWith(t => t.Result.Code),
            _ => d.InputText(ctx).AsTask().ContinueWith(t => t.Result.Code),
        };
        _w.DialogOut.Log.Clear();
        Assert.True(_w.Api.Dialogs.AnswerClose(c, 1));
        Assert.Equal(ResultCode.SessionClosed, await wait);
        Assert.Null(_w.Api.Dialogs.Current(c)); // sd->npc_id is free: the player can walk again
        Assert.Empty(_w.DialogOut.Log);
    }

    [Fact] // id != sd->npc_id (npc.cpp:2302-2309) and a script that is not waiting: dropped
    public async Task CloseForAnotherNpcOrWhileRunningIsDropped()
    {
        var (ctx, c) = Open("Kim");
        Assert.False(_w.Api.Dialogs.AnswerClose(c, 1)); // running
        var next = _w.Api.Dialog.Next(ctx).AsTask();
        Assert.False(_w.Api.Dialogs.AnswerClose(c, 2));
        Assert.Equal(DialogStep.WaitNext, _w.Api.Dialogs.Current(c)!.Step);
        Assert.True(_w.Api.Dialogs.AnswerNext(c, 1));
        await next;
    }

    // ---- pc_close_npc on death (pc.cpp:9871, flag 2) ----

    [Fact]
    public async Task DyingEndsTheDialogWithoutAPacket()
    {
        var p = _w.AddPlayer("Lou");
        var id = _w.Api.Dialog.Open(TestWorld.Npc(p), 1).Value;
        var ctx = TestWorld.Npc(p, id);
        var next = _w.Api.Dialog.Next(ctx).AsTask();
        _w.DialogOut.Log.Clear();
        var map = p.Map!;
        await map.Actor.Ask(() => { RoServer.Core.Battle.Combat.PcDead(map, p, null); return 0; });
        Assert.Null(_w.Api.Dialogs.Current(p.CharId));
        Assert.Equal(ResultCode.SessionClosed, (await next.WaitAsync(TimeSpan.FromSeconds(5))).Code);
        Assert.Equal(CancelReason.Died, _w.Api.Dialogs.Current(p.CharId)?.CancelledBy ?? CancelReason.Died);
        Assert.Empty(_w.DialogOut.Log); // flag 2: no close button
    }
}

/// <summary>SECURE_NPCTIMEOUT (rathena src/config/secure.hpp, npc_secure_timeout_timer npc.cpp:1137-1168) on a fake clock.</summary>
public sealed class DialogTimeoutTests
{
    private long _now = 1000;
    private readonly List<(int Char, long Due, Action Job)> _timers = [];
    private readonly RecordingDialog _out = new();
    private readonly DialogSessions _s;

    public DialogTimeoutTests() => _s = new DialogSessions(_out, () => _now, (c, due, job) => _timers.Add((c, due, job)));

    private CallContext Open(int charId)
    {
        var id = _s.Open(charId, 1).Value;
        return new CallContext(Caller.Npc(1), charId, id);
    }

    /// <summary>Moves the clock to the last timer's due time minus <paramref name="early"/> and runs it.</summary>
    private void RunLastTimer(long early = 0)
    {
        var t = _timers[^1];
        _timers.RemoveAt(_timers.Count - 1);
        _now = t.Due - early;
        t.Job();
    }

    [Fact] // NPC_SECURE_TIMEOUT_NEXT 60 s: past it, pc_close_npc(sd, 1) sends the close button and ends the script
    public async Task NextTimesOutAfter60Seconds()
    {
        var ctx = Open(7);
        var next = _s.Next(ctx).AsTask();
        Assert.Equal(1000 + 60_000 + 1, _timers[^1].Due);
        RunLastTimer(early: 1); // DIFF_TICK == timeout: not yet
        Assert.NotNull(_s.Current(7));
        RunLastTimer(); // armed again for the same time
        Assert.Null(_s.Current(7));
        Assert.Equal(ResultCode.SessionClosed, (await next).Code);
        Assert.Equal(CancelReason.Timeout, _s.Current(7)?.CancelledBy ?? CancelReason.Timeout);
        Assert.Equal(["next 7 1", "close 7 1", "cutin 7  255"], _out.Log); // clif_scriptclose, clif_cutin("", 255)
    }

    [Fact] // an answer moves npc_idle_tick: the old timer finds the dialog not idle and checks again later
    public async Task AnAnswerRestartsTheIdleTime()
    {
        var ctx = Open(8);
        var next = _s.Next(ctx).AsTask();
        _now = 30_000;
        Assert.True(_s.AnswerNext(8, 1));
        await next;
        var menu = _s.Choose(ctx, "A:B"u8.ToArray()).AsTask(); // NPC_SECURE_TIMEOUT_MENU 60 s
        _now = 61_002; // past the first timer, not 60 s since the answer
        Assert.False(_s.CheckTimeout(8, ctx.Session));
        Assert.NotNull(_s.Current(8));
        Assert.Equal(30_000 + 60_000 + 1, _timers[^1].Due);
        RunLastTimer();
        Assert.Equal(ResultCode.SessionClosed, (await menu).Code);
    }

    [Fact] // close (st->state CLOSE) stops the timer: the dialog waits for the button
    public async Task CloseDoesNotTimeOut()
    {
        var ctx = Open(9);
        var close = _s.Close(ctx).AsTask();
        Assert.Empty(_timers);
        _now = 10_000_000;
        Assert.False(_s.CheckTimeout(9, ctx.Session));
        Assert.True(_s.AnswerClose(9, 1));
        Assert.Equal(ResultCode.Ok, (await close).Code);
    }

    [Fact] // close2 cleared mes_active: pc_close_npc(sd, 1) ends the script with nothing sent
    public async Task Close2TimesOutQuietly()
    {
        var ctx = Open(10);
        var close2 = _s.CloseButton(ctx).AsTask();
        _out.Log.Clear();
        RunLastTimer();
        Assert.Equal(ResultCode.SessionClosed, (await close2).Code);
        Assert.Null(_s.Current(10));
        Assert.Empty(_out.Log);
    }

    [Fact] // code review R8-4d: a long dialog adds no timer per step (npc_idle_timer is one per player)
    public async Task ADialogHasOneIdleCheckAtATime()
    {
        var ctx = Open(12);
        for (var i = 0; i < 50; i++) // 50 pages, a second each
        {
            var next = _s.Next(ctx).AsTask();
            _now += 1000;
            Assert.True(_s.AnswerNext(12, 1));
            await next;
        }
        var last = _s.Next(ctx).AsTask();
        Assert.Single(_timers);
        RunLastTimer(); // 60 s after the first page: 11 s since the last answer
        Assert.NotNull(_s.Current(12));
        var again = Assert.Single(_timers);
        Assert.Equal(51_000 + 60_000 + 1, again.Due);
        RunLastTimer();
        Assert.Null(_s.Current(12));
        Assert.Equal(ResultCode.SessionClosed, (await last).Code);
        Assert.Empty(_timers);
    }

    [Fact] // a check due later than the step allows is replaced, and does nothing when it runs
    public async Task AShorterStepReplacesALaterCheck()
    {
        var ctx = Open(13);
        var first = _s.Next(ctx).AsTask();
        var early = _timers[^1];
        _now = early.Due + 5; // the check is late: the next step cannot count on it
        Assert.True(_s.AnswerNext(13, 1));
        await first;
        var second = _s.Next(ctx).AsTask();
        Assert.Equal(2, _timers.Count);
        early.Job();
        Assert.Equal(2, _timers.Count); // it added none
        Assert.NotNull(_s.Current(13));
        RunLastTimer();
        Assert.Null(_s.Current(13));
        Assert.Equal(ResultCode.SessionClosed, (await second).Code);
    }

    [Fact] // a timer of an earlier dialog does nothing to the next one
    public void AnOldTimerLeavesANewDialogAlone()
    {
        var ctx = Open(11);
        _ = _s.Next(ctx);
        Assert.True(_s.Cancel(11, CancelReason.Warped, clear: false));
        var ctx2 = Open(11);
        RunLastTimer();
        Assert.NotNull(_s.Current(11));
        Assert.Equal(ctx2.Session, _s.Current(11)!.Id);
    }
}
