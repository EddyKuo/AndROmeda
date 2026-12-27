using System.Reflection;
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Tests;

/// <summary>A Game API group answered by handlers per method name; unknown calls throw.</summary>
public class FakeGroup : DispatchProxy
{
    public Dictionary<string, Func<object?[], object?>> Handlers { get; } = new(StringComparer.Ordinal);
    public List<(string Method, object?[] Args)> Calls { get; } = [];

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        args ??= [];
        Calls.Add((method!.Name, args));
        if (Handlers.TryGetValue(method.Name, out var h)) return h(args);
        // an *Async member (PRD §5.12) answers with the handler of its blocking twin, already completed
        if (method.Name.EndsWith("Async", StringComparison.Ordinal) && method.ReturnType.IsGenericType
            && method.ReturnType.GetGenericTypeDefinition() == typeof(ValueTask<>)
            && Handlers.TryGetValue(method.Name[..^5], out var sync))
            return Activator.CreateInstance(method.ReturnType, sync(args));
        if (Fallback is { } code) return Failed(method.ReturnType, code);
        throw new NotImplementedException($"{method.DeclaringType!.Name}.{method.Name}");
    }

    /// <summary>When set, an operation without a handler fails with this code instead of throwing.</summary>
    public ResultCode? Fallback { get; set; }

    private static object? Failed(Type type, ResultCode code)
    {
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ValueTask<>))
            return Activator.CreateInstance(type, Failed(type.GetGenericArguments()[0], code));
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(type.GetGenericArguments()[0])
                .Invoke(null, [Failed(type.GetGenericArguments()[0], code)]);
        if (type == typeof(ApiResult) || type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ApiResult<>))
            return type.GetMethod("op_Implicit", [typeof(ResultCode)])!.Invoke(null, [code]);
        if (type == typeof(void)) return null;
        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }

    public static (T Api, FakeGroup Fake) Create<T>() where T : class
    {
        var p = Create<T, FakeGroup>();
        return (p, (FakeGroup)(object)p);
    }
}

/// <summary>The dialog as the client sees it: every step is recorded, waits are completed by the test.</summary>
public sealed class FakeDialog : IDialogApi
{
    private long _next;
    public long Session { get; private set; }
    public bool Open { get; private set; }
    public List<string> Log { get; } = [];
    private TaskCompletionSource<object>? _wait;
    private string _waiting = "";

    public string Waiting => _wait is null ? "" : _waiting;

    /// <summary>Runs inside Open, after the session exists (a test hook for what happens meanwhile).</summary>
    public Action? OnOpen { get; set; }

    ApiResult<long> IDialogApi.Open(CallContext ctx, int npcId)
    {
        if (Open) return ResultCode.Unavailable;
        Open = true;
        Session = ++_next;
        Log.Add($"open {npcId}");
        OnOpen?.Invoke();
        return ApiResult<long>.Success(Session);
    }

    private bool Valid(CallContext ctx) => Open && ctx.Session == Session;

    public ApiResult Say(CallContext ctx, TextBytes line)
    {
        if (!Valid(ctx)) return ResultCode.SessionClosed;
        Log.Add("mes " + line);
        return ApiResult.Success;
    }

    private async ValueTask<T> Wait<T>(string what, Func<object, T> map)
    {
        _waiting = what;
        _wait = new TaskCompletionSource<object>();
        var r = await _wait.Task;
        return map(r);
    }

    public ValueTask<ApiResult> Next(CallContext ctx)
    {
        if (!Valid(ctx)) return ValueTask.FromResult<ApiResult>(ResultCode.SessionClosed);
        Log.Add("next");
        return Wait("next", r => r is ResultCode c ? c : (ApiResult)r);
    }

    public ValueTask<ApiResult<int>> Choose(CallContext ctx, TextBytes menu)
    {
        if (!Valid(ctx)) return ValueTask.FromResult<ApiResult<int>>(ResultCode.SessionClosed);
        Log.Add("menu " + menu);
        return Wait("menu", r => r is ResultCode c ? c : (ApiResult<int>)r);
    }

    public ValueTask<ApiResult<int>> InputNumber(CallContext ctx)
    {
        if (!Valid(ctx)) return ValueTask.FromResult<ApiResult<int>>(ResultCode.SessionClosed);
        Log.Add("input number");
        return Wait("number", r => r is ResultCode c ? c : (ApiResult<int>)r);
    }

    public ValueTask<ApiResult<TextBytes>> InputText(CallContext ctx)
    {
        if (!Valid(ctx)) return ValueTask.FromResult<ApiResult<TextBytes>>(ResultCode.SessionClosed);
        Log.Add("input text");
        return Wait("text", r => r is ResultCode c ? c : (ApiResult<TextBytes>)r);
    }

    public ValueTask<ApiResult> Close(CallContext ctx)
    {
        if (!Valid(ctx)) return ValueTask.FromResult<ApiResult>(ResultCode.SessionClosed);
        Log.Add("close");
        return Wait("close", r => { Open = false; return r is ResultCode c ? c : (ApiResult)r; });
    }

    public ValueTask<ApiResult> CloseButton(CallContext ctx)
    {
        if (!Valid(ctx)) return ValueTask.FromResult<ApiResult>(ResultCode.SessionClosed);
        Log.Add("close2");
        return Wait("close", r => r is ResultCode c ? c : (ApiResult)r);
    }

    public ApiResult End(CallContext ctx)
    {
        if (!Valid(ctx)) return ResultCode.SessionClosed;
        Log.Add("clear");
        Open = false;
        return ApiResult.Success;
    }

    public ApiResult Release(CallContext ctx)
    {
        if (!Valid(ctx)) return ResultCode.SessionClosed;
        Log.Add("release");
        Open = false;
        Answer(ResultCode.SessionClosed);
        return ApiResult.Success;
    }

    public ApiResult Cutin(CallContext ctx, TextBytes image, int position)
    {
        if (!Valid(ctx)) return ResultCode.SessionClosed;
        Log.Add($"cutin {image},{position}");
        return ApiResult.Success;
    }

    /// <summary>The player answers the waiting step (or it gets cancelled).</summary>
    public void Answer(object result)
    {
        var w = _wait;
        _wait = null;
        w?.SetResult(result);
    }

    /// <summary>Like DialogSessions.AnswerMenu(255): the session ends and the wait gets Cancelled.</summary>
    public void CancelMenu()
    {
        Open = false;
        Log.Add("cancelled");
        Answer(ResultCode.Cancelled);
    }
}

/// <summary>
/// Jobs run when the test says so (the map queues and the NPC event actor are one queue here). With Timed set,
/// After / AfterNpc wait on a virtual clock that Advance moves; otherwise they run at the next RunAll.
/// </summary>
public sealed class ManualScheduler : IScriptScheduler
{
    private readonly Queue<(bool Npc, Action Job)> _jobs = new();
    private readonly List<(long Due, long Seq, Action Job)> _timers = [];
    private long _seq;
    public List<int> Sleeps { get; } = [];
    public bool Timed { get; set; }
    public long Now { get; private set; } = 1_000_000;

    public long NowMs => Now;

    public void Post(int charId, Action job) { lock (_jobs) _jobs.Enqueue((charId == 0, job)); }

    public void PostNpc(Action job) => Post(0, job);

    public bool OnNpcActor { get; private set; }

    public void After(int charId, int ms, Action job)
    {
        Sleeps.Add(ms);
        if (!Timed) { Post(charId, job); return; }
        lock (_jobs) _timers.Add((Now + Math.Max(ms, 0), ++_seq, job));
    }

    public void AfterNpc(int ms, Action job) => After(0, ms, job);

    public int RunAll()
    {
        var n = 0;
        while (true)
        {
            (bool Npc, Action Job) next;
            lock (_jobs) if (!_jobs.TryDequeue(out next)) return n;
            OnNpcActor = next.Npc;
            try { next.Job(); }
            finally { OnNpcActor = false; }
            n++;
        }
    }

    /// <summary>Moves the clock by ms, firing the timers that come due in order (and the jobs they post).</summary>
    public void Advance(long ms)
    {
        var end = Now + ms;
        RunAll();
        while (true)
        {
            (long Due, long Seq, Action Job) next;
            lock (_jobs)
            {
                var due = _timers.Where(t => t.Due <= end).OrderBy(t => t.Due).ThenBy(t => t.Seq).ToList();
                if (due.Count == 0) break;
                next = due[0];
                _timers.Remove(next);
            }
            Now = Math.Max(Now, next.Due);
            next.Job();
            RunAll();
        }
        Now = end;
    }
}

/// <summary>An NpcRuntime over fake Game API groups, one player (CharId) and one NPC (NpcId).</summary>
public sealed class NpcTestApi
{
    public const int CharId = 150001, AccountId = 2000001, NpcId = 110000001;

    public FakeDialog Dialog { get; } = new();
    public FakeGroup Player { get; }
    public FakeGroup Movement { get; }
    public FakeGroup Inventory { get; }
    public FakeGroup Npc { get; }
    public FakeGroup Quest { get; }
    public FakeGroup Storage { get; }
    /// <summary>The IGameApi itself: tests add groups with Handlers["get_&lt;Group&gt;"].</summary>
    public FakeGroup Game { get; }
    public ManualScheduler Scheduler { get; } = new();
    public NpcRuntime Runtime { get; }
    public List<string> Errors { get; } = [];
    public int Zeny { get; set; } = 1000;
    public bool Online { get; set; } = true;

    public NpcTestApi()
    {
        var (player, pf) = FakeGroup.Create<IPlayerApi>();
        var (movement, mf) = FakeGroup.Create<IMovementApi>();
        var (inventory, inf) = FakeGroup.Create<IInventoryApi>();
        var (npc, nf) = FakeGroup.Create<INpcApi>();
        var (game, gf) = FakeGroup.Create<IGameApi>();
        var (quest, qf) = FakeGroup.Create<IQuestApi>();
        var (storage, sf) = FakeGroup.Create<IStorageApi>();
        Quest = qf;
        Storage = sf;
        gf.Handlers["get_Quest"] = _ => quest;
        gf.Handlers["get_Storage"] = _ => storage;
        Player = pf;
        Movement = mf;
        Inventory = inf;
        Npc = nf;
        gf.Handlers["get_Dialog"] = _ => Dialog;
        gf.Handlers["get_Player"] = _ => player;
        gf.Handlers["get_Movement"] = _ => movement;
        gf.Handlers["get_Inventory"] = _ => inventory;
        gf.Handlers["get_Npc"] = _ => npc;
        Game = gf;

        pf.Handlers["Get"] = a => (int)a[1]! == CharId && Online ? ApiResult<PlayerInfo>.Success(Info()) : (ApiResult<PlayerInfo>)ResultCode.NotFound;
        pf.Handlers["GetByName"] = a => (string)a[1]! == "Tester" ? ApiResult<PlayerInfo>.Success(Info()) : (ApiResult<PlayerInfo>)ResultCode.NotFound;
        pf.Handlers["Online"] = _ => ApiResult<IReadOnlyList<int>>.Success(Online ? [CharId] : []);
        pf.Handlers["CharOfAccount"] = a => (int)a[1]! == AccountId && Online ? ApiResult<int>.Success(CharId) : (ApiResult<int>)ResultCode.NotFound;
        pf.Handlers["GetDetail"] = _ => ApiResult<PlayerDetail>.Success(new PlayerDetail(Info(), 9, 8, 7, 6, 5, 4, 48, 3, 0, false, 120, 2400, []));
        pf.Handlers["AddZeny"] = a =>
        {
            var amount = (int)a[1]!;
            if (Zeny + amount < 0) return (ApiResult<int>)ResultCode.NotEnoughZeny;
            Zeny += amount;
            return ApiResult<int>.Success(Zeny);
        };
        mf.Handlers["Warp"] = _ => ValueTask.FromResult(ApiResult.Success);
        inf.Handlers["FindItem"] = a => (string)a[1]! switch
        {
            "501" or "Red_Potion" => ApiResult<int>.Success(501),
            "909" or "Jellopy" => ApiResult<int>.Success(909),
            _ => (ApiResult<int>)ResultCode.NotFound,
        };
        inf.Handlers["Give"] = _ => ApiResult.Success;
        inf.Handlers["ItemInfo"] = _ => (ApiResult<ItemInfo>)ResultCode.NotFound; // getitem: treated as stackable
        inf.Handlers["Take"] = a => ((ItemAmount)a[1]!).Amount <= 3 ? ApiResult.Success : (ApiResult)ResultCode.NotEnoughItems;
        inf.Handlers["Count"] = a => ApiResult<int>.Success((int)a[1]! == 909 ? 3 : 0);
        nf.Handlers["Talk"] = _ => ApiResult.Success;
        nf.Handlers["Emotion"] = _ => ApiResult.Success;
        nf.Handlers["Get"] = _ => (ApiResult<NpcInfo>)ResultCode.NotFound; // event NPCs are not on a map here

        Runtime = ScriptTestEnv.WithParser(_ => new NpcRuntime(ScriptTestEnv.Env, CommandRegistry.CreateDefault(), game, Scheduler, Errors.Add, seed: 1));
    }

    public PlayerInfo Info() => new(CharId, AccountId, "Tester", 0, 12, 7, 30, 4, Zeny, 40, 50, 9, 11,
        new MapPosition("prontera", 150, 180), new MapPosition("izlude", 128, 114), 0);

    /// <summary>Registers the script as NPC NpcId and clicks it.</summary>
    public void Click(string body, string exName = "test_npc")
    {
        var code = ScriptTestEnv.Compile(body);
        Runtime.Register(new NpcScriptEntry(NpcId, exName, exName, code));
        Assert.True(Runtime.Click(NpcId, CharId));
    }

    /// <summary>The player answers, then the map queue runs.</summary>
    public void Answer(object result)
    {
        Dialog.Answer(result);
        Scheduler.RunAll();
    }

    private RegDb Globals => Runtime.Variables.Get(VarScope.GlobalTemp, 0, 0)!;

    private static long Uid(string name) => RegDb.Uid(ScriptTestEnv.Env.Str.Search(name), 0);

    public long Global(string name) => Globals.GetNum(Uid(name));

    public string GlobalStr(string name) => Encoding.Latin1.GetString(Globals.GetStr(Uid(name)) ?? []);
}
