using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

/// <summary>One environment loaded from the rathena junction, shared by the tests (loading takes ~0.5 s).</summary>
internal static class ScriptTestEnv
{
    private static readonly Lazy<ScriptEnvironment> Shared = new(() => ScriptEnvironment.Load(TestPaths.RathenaRoot));
    private static readonly Lock Gate = new();

    /// <summary>The parser touches the shared string table, so parsing is serialised.</summary>
    public static T WithParser<T>(Func<ScriptParser, T> f)
    {
        lock (Gate) return f(new ScriptParser(Shared.Value));
    }

    public static ScriptEnvironment Env => Shared.Value;

    public static ScriptCode Compile(string body, ParseOptions options = ParseOptions.None)
    {
        var r = WithParser(p => p.Parse(body, options));
        if (r.Error is not null) throw new InvalidOperationException($"line {r.Error.SourceLine}: {r.Error.Message}: {r.Error.LineText}");
        return r.Code!;
    }

    public static string Disasm(string body, ParseOptions options = ParseOptions.None)
    {
        var code = Compile(body, options);
        lock (Gate) return Disassembler.DisassembleText(code, Env.Str);
    }
}

/// <summary>An executor over the shared environment with in-memory variables.</summary>
internal sealed class ScriptRunner
{
    public const int Player = 150000;

    public ScriptRunner(bool attachPlayer = true)
    {
        if (attachPlayer) Host.Players.Add(Player);
        Vm = new ScriptVm(ScriptTestEnv.Env, Host, CommandRegistry.CreateDefault());
    }

    public InMemoryScriptHost Host { get; } = new();
    public ScriptVm Vm { get; }

    public (ScriptState State, RunResult Result) Run(string body, bool attach = true) =>
        Vm.RunScript(ScriptTestEnv.Compile(body), 0, attach ? Player : 0);

    private RegDb Store(VarScope scope) => Host.Variables.Get(scope, Player, Host.InstanceId)!;

    private static long Uid(string name, uint index)
    {
        var id = ScriptTestEnv.Env.Str.Search(name);
        Assert.True(id >= 0, $"{name} is not in the string table");
        return RegDb.Uid(id, index);
    }

    public long Num(VarScope scope, string name, uint index = 0) => Store(scope).GetNum(Uid(name, index));
    public string Str(VarScope scope, string name, uint index = 0) => System.Text.Encoding.Latin1.GetString(Store(scope).GetStr(Uid(name, index)) ?? []);
    public long Global(string name, uint index = 0) => Num(VarScope.GlobalTemp, name, index);
    public string GlobalStr(string name, uint index = 0) => Str(VarScope.GlobalTemp, name, index);
}
