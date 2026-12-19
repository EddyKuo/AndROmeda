// Dialog sessions (PRD §5.7). One session per character; the waiting step
// decides which player answer is accepted; cancelling wakes the script with
// Cancelled and every later dialog call gets SessionClosed.
// rAthena: map_session_data.npc_id (src/map/pc.hpp:501), clif_parse_NpcSelectMenu
// (src/map/clif.cpp:13318), npc_event_dequeue (src/map/npc.cpp:1175).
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
    void CloseButton(int charId, int npcId);
    /// <summary>Removes the dialog window without a button (end, cancel).</summary>
    void Clear(int charId, int npcId);
    void Cutin(int charId, byte[] image, int position);
}

public enum DialogStep { Running, WaitNext, WaitMenu, WaitNumber, WaitText, WaitClose, Sleeping, Closed }

public enum CancelReason { Disconnected, Died, Warped, TooFar, Timeout, /* the content NPC was unloaded (content hot reload) */ Reloaded }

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
    internal TaskCompletionSource<(ResultCode Code, int Number, byte[]? Text)>? Waiting;
}

public sealed class DialogSessions(IDialogOutput output)
{
    private readonly object _gate = new();
    private readonly Dictionary<int, DialogSession> _byChar = new();
    private long _nextId;

    public DialogSession? Current(int charId) { lock (_gate) return _byChar.GetValueOrDefault(charId); }

    public ApiResult<long> Open(int charId, int npcId)
    {
        lock (_gate)
        {
            if (_byChar.TryGetValue(charId, out var s) && s.Step != DialogStep.Closed) return ResultCode.Unavailable;
            var session = new DialogSession(++_nextId, charId, npcId);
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

    private Task<(ResultCode Code, int Number, byte[]? Text)> Wait(DialogSession s, DialogStep step)
    {
        s.Step = step;
        s.Waiting = new TaskCompletionSource<(ResultCode, int, byte[]?)>();
        return s.Waiting.Task;
    }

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
        var r = await Wait(s, DialogStep.WaitClose);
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

    public ApiResult End(CallContext ctx)
    {
        if (Running(ctx) is not { } s) return ResultCode.SessionClosed;
        output.Clear(s.CharId, s.NpcId);
        Finish(s);
        return ApiResult.Success;
    }

    private void Finish(DialogSession s)
    {
        s.Step = DialogStep.Closed;
        lock (_gate) if (_byChar.GetValueOrDefault(s.CharId) == s) _byChar.Remove(s.CharId);
    }

    // ---- player answers (map server calls these on the player's map queue) ----

    private bool Answer(int charId, int npcId, DialogStep expected, ResultCode code, int number, byte[]? text)
    {
        var s = Current(charId);
        if (s is null || s.NpcId != npcId || s.Step != expected || s.Waiting is null) return false; // stale or wrong step: drop
        var w = s.Waiting;
        s.Waiting = null;
        s.Step = DialogStep.Running;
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
    public bool AnswerClose(int charId, int npcId) => Answer(charId, npcId, DialogStep.WaitClose, ResultCode.Ok, 0, null);

    /// <summary>Ends the character's session; a waiting script gets Cancelled.</summary>
    public bool Cancel(int charId, CancelReason reason, bool clear = true, ResultCode code = ResultCode.Cancelled)
    {
        DialogSession? s;
        lock (_gate)
        {
            if (!_byChar.Remove(charId, out s)) return false;
        }
        s.CancelledBy = reason;
        s.Step = DialogStep.Closed;
        if (clear && reason is not CancelReason.Disconnected) output.Clear(s.CharId, s.NpcId);
        var w = s.Waiting;
        s.Waiting = null;
        w?.SetResult((code, 0, null));
        return true;
    }
}
