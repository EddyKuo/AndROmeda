// Dialog sessions (PRD §5.7). One session per character; the waiting step
// decides which player answer is accepted; cancelling wakes the script with
// Cancelled and every later dialog call gets SessionClosed.
// rAthena: map_session_data.npc_id (src/map/pc.hpp:501), clif_parse_NpcSelectMenu
// (src/map/clif.cpp:13318), npc_event_dequeue (src/map/npc.cpp:1175), npc_scriptcont's closing call
// (src/map/npc.cpp:2291-2352), the secure NPC idle timeout (src/config/secure.hpp:15-48,
// npc_secure_timeout_timer src/map/npc.cpp:1130-1170) and pc_close_npc (src/map/pc.cpp:9726-9766).
using RoServer.GameApi;

namespace RoServer.Core.Api;

/// <summary>What the dialog shows the player; the map server turns these into packets.</summary>
public interface IDialogOutput
{
    void Say(int charId, int npcId, byte[] text);
    void NextButton(int charId, int npcId);
    void Menu(int charId, int npcId, byte[] menu);
    void InputNumber(int charId, int npcId);
    void InputText(int charId, int npcId);
    /// <summary>
    /// ZC_CLOSE_DIALOG (clif_scriptclose): the close button. Also what the server sends when it ends a dialog itself
    /// (Dialog.End, a timeout, a reload), like pc_close_npc(sd, 1) (pc.cpp:9753-9757).
    /// </summary>
    void CloseButton(int charId, int npcId);
    /// <summary>ZC_CLEAR_DIALOG (clif_scriptclear): empties the window for the script <c>clear</c> command only.</summary>
    void Clear(int charId, int npcId);
    void Cutin(int charId, byte[] image, int position);
}

public enum DialogStep { Running, WaitNext, WaitMenu, WaitNumber, WaitText, WaitClose, Sleeping, Closed }

public enum CancelReason
{
    Disconnected, Died, Warped, TooFar, Timeout,
    /// <summary>The content NPC was unloaded (content hot reload).</summary>
    Reloaded,
    /// <summary>The player closed the window at a menu or an input box (npc_scriptcont closing: RERUNLINE -> END).</summary>
    Closed,
}

/// <summary>sd->npc_idle_type (enum npc_timeout_type, pc.hpp:196-200): which secure.hpp timeout the idle check uses.</summary>
public enum DialogIdleType { Wait, Menu, Input }

public sealed class DialogSession
{
    internal DialogSession(long id, int charId, int npcId) { Id = id; CharId = charId; NpcId = npcId; }
    public long Id { get; }
    public int CharId { get; }
    public int NpcId { get; }
    public DialogStep Step { get; internal set; } = DialogStep.Running;
    /// <summary>sd->npc_menu: the options of the last menu shown, then the option picked (clif_parse_NpcSelectMenu).</summary>
    public int MenuCount { get; internal set; }
    public CancelReason? CancelledBy { get; internal set; }
    /// <summary>sd->npc_idle_tick: the game clock (ms) of the last answer other than a close, or of the start.</summary>
    public long IdleTick { get; internal set; }
    /// <summary>The script waits at <c>close</c> (st->state CLOSE): the idle timer stops (npc.cpp:1157-1162).</summary>
    internal bool Closing;
    /// <summary>When the idle check that is scheduled runs (game clock, 0 for none) and which one it is: one per dialog.</summary>
    internal long TimerDue;
    internal int TimerNo;
    internal TaskCompletionSource<(ResultCode Code, int Number, byte[]? Text)>? Waiting;
}

/// <summary>
/// The dialog sessions of the world. <paramref name="now"/> is the game clock (gettick); <paramref name="schedule"/>
/// runs a job for the character at a game clock time (the idle timeout check, on the player's map queue). Without
/// them (unit tests of the state machine alone) there is no idle timeout.
/// </summary>
public sealed class DialogSessions(IDialogOutput output, Func<long>? now = null, Action<int, long, Action>? schedule = null)
{
    /// <summary>NPC_SECURE_TIMEOUT_INPUT / _MENU / _NEXT (src/config/secure.hpp:22-38), in seconds.</summary>
    public const int TimeoutInputSeconds = 180, TimeoutMenuSeconds = 60, TimeoutNextSeconds = 60;

    private readonly object _gate = new();
    private readonly Dictionary<int, DialogSession> _byChar = new();
    /// <summary>sd->npc_idle_type: set by next, menu and input and kept between dialogs (NPCT_INPUT at login, pc.cpp:2140).</summary>
    private readonly Dictionary<int, DialogIdleType> _idleType = new();
    private long _nextId;

    private long Now => now?.Invoke() ?? 0;

    public DialogSession? Current(int charId) { lock (_gate) return _byChar.GetValueOrDefault(charId); }

    public ApiResult<long> Open(int charId, int npcId)
    {
        lock (_gate)
        {
            if (_byChar.TryGetValue(charId, out var s) && s.Step != DialogStep.Closed) return ResultCode.Unavailable;
            var session = new DialogSession(++_nextId, charId, npcId) { IdleTick = Now }; // script_attach_state (script.cpp:4364-4369)
            _byChar[charId] = session;
            return ApiResult<long>.Success(session.Id);
        }
    }

    private DialogSession? Running(CallContext ctx)
    {
        var s = Current(ctx.Subject);
        return s is not null && s.Id == ctx.Session && s.Step == DialogStep.Running ? s : null;
    }

    public ApiResult Say(CallContext ctx, byte[] text)
    {
        if (Running(ctx) is not { } s) return ResultCode.SessionClosed;
        output.Say(s.CharId, s.NpcId, text);
        return ApiResult.Success;
    }

    public ApiResult Cutin(CallContext ctx, byte[] image, int position)
    {
        if (Running(ctx) is not { } s) return ResultCode.SessionClosed;
        output.Cutin(s.CharId, image, position);
        return ApiResult.Success;
    }

    private Task<(ResultCode Code, int Number, byte[]? Text)> Wait(DialogSession s, DialogStep step, bool closing = false)
    {
        s.Step = step;
        s.Closing = closing;
        s.Waiting = new TaskCompletionSource<(ResultCode, int, byte[]?)>();
        var task = s.Waiting.Task;
        switch (step)
        {
            // buildin_next and buildin_input set NPCT_WAIT (script.cpp:4964, 6162): input waits 60 s like next; the
            // 180 s NPCT_INPUT is only the value a character starts with (pc.cpp:2140)
            case DialogStep.WaitNext or DialogStep.WaitNumber or DialogStep.WaitText: SetIdleType(s.CharId, DialogIdleType.Wait); break;
            case DialogStep.WaitMenu: SetIdleType(s.CharId, DialogIdleType.Menu); break; // menu, select, prompt (script.cpp:5110, 5235, 5312)
        }
        ArmTimeout(s);
        return task;
    }

    private void SetIdleType(int charId, DialogIdleType type) { lock (_gate) _idleType[charId] = type; }

    /// <summary>sd->npc_idle_type of the character: NPCT_INPUT until a next, menu or input sets it (pc.cpp:2140).</summary>
    public DialogIdleType IdleType(int charId) { lock (_gate) return _idleType.GetValueOrDefault(charId, DialogIdleType.Input); }

    public async ValueTask<ApiResult> Next(CallContext ctx)
    {
        if (Running(ctx) is not { } s) return ResultCode.SessionClosed;
        output.NextButton(s.CharId, s.NpcId);
        return (await Wait(s, DialogStep.WaitNext)).Code;
    }

    public async ValueTask<ApiResult<int>> Choose(CallContext ctx, byte[] menu)
    {
        if (Running(ctx) is not { } s) return ResultCode.SessionClosed;
        s.MenuCount = CountOptions(menu);
        output.Menu(s.CharId, s.NpcId, menu);
        var r = await Wait(s, DialogStep.WaitMenu);
        return new(r.Code, r.Number);
    }

    public async ValueTask<ApiResult<int>> InputNumber(CallContext ctx)
    {
        if (Running(ctx) is not { } s) return ResultCode.SessionClosed;
        output.InputNumber(s.CharId, s.NpcId);
        var r = await Wait(s, DialogStep.WaitNumber);
        return new(r.Code, r.Number);
    }

    public async ValueTask<ApiResult<TextBytes>> InputText(CallContext ctx)
    {
        if (Running(ctx) is not { } s) return ResultCode.SessionClosed;
        output.InputText(s.CharId, s.NpcId);
        var r = await Wait(s, DialogStep.WaitText);
        return new(r.Code, r.Text is null ? null : new TextBytes(r.Text));
    }

    public async ValueTask<ApiResult> Close(CallContext ctx)
    {
        if (Running(ctx) is not { } s) return ResultCode.SessionClosed;
        output.CloseButton(s.CharId, s.NpcId);
        var r = await Wait(s, DialogStep.WaitClose, closing: true);
        Finish(s);
        return r.Code;
    }

    /// <summary>close2: the close button; the session stays open once it is pressed.</summary>
    public async ValueTask<ApiResult> CloseButton(CallContext ctx)
    {
        if (Running(ctx) is not { } s) return ResultCode.SessionClosed;
        output.CloseButton(s.CharId, s.NpcId);
        return (await Wait(s, DialogStep.WaitClose)).Code;
    }

    /// <summary>The script ended (script_detach_state): nothing is sent; a waiting step gets SessionClosed.</summary>
    public ApiResult Release(CallContext ctx)
    {
        var s = Current(ctx.Subject);
        if (s is null || s.Id != ctx.Session || s.Step == DialogStep.Closed) return ResultCode.SessionClosed;
        Finish(s);
        var w = s.Waiting;
        s.Waiting = null;
        w?.SetResult((ResultCode.SessionClosed, 0, null));
        return ApiResult.Success;
    }

    /// <summary>
    /// The script ends the dialog: ZC_CLOSE_DIALOG, like buildin_end / pc_close_npc (pc.cpp:9753-9757) end a dialog
    /// with its window open; the client's close then finds no session.
    /// </summary>
    public ApiResult End(CallContext ctx)
    {
        if (Running(ctx) is not { } s) return ResultCode.SessionClosed;
        output.CloseButton(s.CharId, s.NpcId);
        Finish(s);
        return ApiResult.Success;
    }

    private void Finish(DialogSession s)
    {
        s.Step = DialogStep.Closed;
        lock (_gate) if (_byChar.GetValueOrDefault(s.CharId) == s) _byChar.Remove(s.CharId);
    }

    // ---- player answers (map server calls these on the player's map queue) ----

    private bool Answer(int charId, int npcId, DialogStep expected, ResultCode code, int number, byte[]? text, bool closing = false)
    {
        var s = Current(charId);
        if (s is null || s.NpcId != npcId || s.Step != expected || s.Waiting is null) return false; // stale or wrong step: drop
        var w = s.Waiting;
        s.Waiting = null;
        s.Step = DialogStep.Running;
        if (!closing && expected != DialogStep.WaitClose) s.IdleTick = Now; // npc_scriptcont: !closing updates npc_idle_tick (npc.cpp:2317-2320)
        w.SetResult((code, number, text));
        return true;
    }

    public bool AnswerNext(int charId, int npcId) => Answer(charId, npcId, DialogStep.WaitNext, ResultCode.Ok, 0, null);

    /// <summary>Choice 255 is the client's cancel; rAthena ends the script (clif_parse_NpcSelectMenu).</summary>
    public bool AnswerMenu(int charId, int npcId, int choice)
    {
        if (choice == 255)
        {
            var s = Current(charId);
            if (s is null || s.NpcId != npcId || s.Step != DialogStep.WaitMenu) return false;
            Cancel(charId, CancelReason.Disconnected, clear: false, code: ResultCode.Cancelled);
            return true;
        }
        if (Current(charId) is { } open && open.NpcId == npcId && open.Step == DialogStep.WaitMenu) open.MenuCount = choice;
        return Answer(charId, npcId, DialogStep.WaitMenu, ResultCode.Ok, choice, null);
    }

    /// <summary>
    /// clif_parse_NpcSelectMenu (rathena src/map/clif.cpp:13328-13333, commit 1c33058, GPL-3.0): an answer of 0, or
    /// past the options of the menu (sd->npc_menu) other than the cancel 255, gets the player kicked
    /// (clif_GM_kick, SC_NOTIFY_BAN 15). The map server checks this before AnswerMenu. Only while the character has a
    /// dialog session: rathena's sd->npc_menu outlives the dialog, a stray answer with no NPC talking is not followed here.
    /// </summary>
    public bool MenuAnswerKicks(int charId, int choice) =>
        Current(charId) is { } s && ((choice > s.MenuCount && choice != 0xff) || choice == 0);

    /// <summary>menu_countoptions over the whole menu (script.cpp:5048-5082): the non-empty ':'-separated options.</summary>
    internal static int CountOptions(ReadOnlySpan<byte> menu)
    {
        var count = 0;
        var inOption = false;
        foreach (var b in menu)
        {
            if (b == (byte)':') inOption = false;
            else if (!inOption) { inOption = true; count++; }
        }
        return count;
    }

    public bool AnswerNumber(int charId, int npcId, int value) => Answer(charId, npcId, DialogStep.WaitNumber, ResultCode.Ok, value, null);
    public bool AnswerText(int charId, int npcId, byte[] text) => Answer(charId, npcId, DialogStep.WaitText, ResultCode.Ok, 0, text);

    /// <summary>
    /// CZ_CLOSE_DIALOG, npc_scriptcont(sd, id, closing = true) (npc.cpp:2331-2352): at close / close2 the script goes on
    /// (CLOSE -> END, STOP -> RUN); at next (STOP) it goes on too, and the next mes opens the window again; at a menu
    /// or an input box (RERUNLINE) the script ends with nothing sent. A script that is not waiting for the player
    /// (running, sleeping) keeps going: the answer is dropped. False when nothing took it.
    /// </summary>
    public bool AnswerClose(int charId, int npcId)
    {
        var s = Current(charId);
        if (s is null || s.NpcId != npcId || s.Waiting is null) return false; // id != sd->npc_id: dropped
        switch (s.Step)
        {
            case DialogStep.WaitClose: return Answer(charId, npcId, DialogStep.WaitClose, ResultCode.Ok, 0, null);
            case DialogStep.WaitNext: return Answer(charId, npcId, DialogStep.WaitNext, ResultCode.Ok, 0, null, closing: true);
            case DialogStep.WaitMenu or DialogStep.WaitNumber or DialogStep.WaitText:
                return Cancel(charId, CancelReason.Closed, clear: false, code: ResultCode.SessionClosed);
            default: return false;
        }
    }

    // ---- the idle timeout (SECURE_NPCTIMEOUT) ----

    /// <summary>The idle timeout of the step in ms; 0 for none (no clock, or the script waits at close).</summary>
    private long TimeoutMs(DialogSession s)
    {
        if (now is null || s.Waiting is null || s.Closing) return 0; // st->state CLOSE: the timer stops (npc.cpp:1157-1162)
        return IdleType(s.CharId) switch
        {
            DialogIdleType.Input => TimeoutInputSeconds,
            DialogIdleType.Menu => TimeoutMenuSeconds,
            _ => TimeoutNextSeconds,
        } * 1000L;
    }

    /// <summary>
    /// npc_idle_timer: one check for a dialog. The one scheduled stays when it runs no later than this step needs (it looks
    /// again then); otherwise it is replaced and does nothing. Each step used to add another one (code review R8-4d).
    /// </summary>
    private void ArmTimeout(DialogSession s)
    {
        if (schedule is null || TimeoutMs(s) is not (> 0 and var ms)) return;
        var due = s.IdleTick + ms + 1;
        if (s.TimerDue > Now && s.TimerDue <= due) return;
        s.TimerDue = due;
        var no = ++s.TimerNo;
        schedule(s.CharId, due, () =>
        {
            if (s.TimerNo != no) return;
            s.TimerDue = 0;
            CheckTimeout(s.CharId, s.Id);
        });
    }

    /// <summary>
    /// npc_secure_timeout_timer (npc.cpp:1137-1168): past the timeout since the last answer, pc_close_npc(sd, 1) ends
    /// the dialog; with a mes window open (every waiting step but close2's button) the close button is sent. Too early
    /// (an answer moved the idle tick): checks again later. True when the dialog was ended.
    /// </summary>
    public bool CheckTimeout(int charId, long sessionId)
    {
        var s = Current(charId);
        if (s is null || s.Id != sessionId || TimeoutMs(s) is not (> 0 and var ms)) return false;
        if (Now - s.IdleTick <= ms)
        {
            ArmTimeout(s);
            return false;
        }
        var mesActive = s.Step != DialogStep.WaitClose; // close2 cleared st->mes_active (script.cpp:5039)
        return Cancel(charId, CancelReason.Timeout, clear: mesActive, code: ResultCode.SessionClosed);
    }

    /// <summary>
    /// Ends the character's session; a waiting script gets <paramref name="code"/>. With <paramref name="clear"/> the
    /// close button is sent and the cutin taken away (pc_close_npc(sd, 1) with a mes window open, pc.cpp:9753-9757),
    /// never to a player who left.
    /// </summary>
    public bool Cancel(int charId, CancelReason reason, bool clear = true, ResultCode code = ResultCode.Cancelled)
    {
        DialogSession? s;
        lock (_gate)
        {
            if (!_byChar.Remove(charId, out s)) return false;
        }
        s.CancelledBy = reason;
        s.Step = DialogStep.Closed;
        if (reason is CancelReason.Disconnected) lock (_gate) _idleType.Remove(charId);
        if (clear && reason is not CancelReason.Disconnected)
        {
            output.CloseButton(s.CharId, s.NpcId);
            output.Cutin(s.CharId, [], 255); // Force to end cutin
        }
        var w = s.Waiting;
        s.Waiting = null;
        w?.SetResult((code, 0, null));
        return true;
    }
}
