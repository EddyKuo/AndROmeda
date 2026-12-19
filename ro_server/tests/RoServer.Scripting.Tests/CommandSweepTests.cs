// Every adapted command (BUILDIN_DEF in rathena src/map/script.cpp buildin_func[], commit 1c33058), called with
// arguments built from its argument string, in three settings that rathena's BUILDIN_FUNCs all have to survive:
// no game behind the script host, a game whose every lookup fails (map_id2sd, npc_name2id, mob_db ... returning
// nullptr), and no player attached (script_rid2sd failing). Nothing may throw, and with no player attached no command
// may act on that player: rathena never reaches the sd it does not have.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class CommandSweepTests
{
    /// <summary>
    /// Calls from the argument string (script.cpp BUILDIN_DEF: i int, s string, v either, r variable, l label, ? optional,
    /// * more): the required arguments only and then with every optional one, once with numbers and once with strings.
    /// </summary>
    internal static IEnumerable<string> Calls(BuildinDef f)
    {
        var required = f.Args.TakeWhile(c => c is not ('?' or '*')).ToList();
        var optional = f.Args.Count(c => c is '?' or '*');
        string Arg(char c, bool str) => c switch { 'i' => "1", 's' => "\"a\"", 'r' => ".@r", 'l' => "L_End", _ => str ? "\"a\"" : "1" };
        var calls = new List<string>();
        foreach (var str in new[] { false, true })
        {
            var args = required.Select(c => Arg(c, str)).ToList();
            calls.Add(string.Join(", ", args));
            if (optional > 0) calls.Add(string.Join(", ", args.Concat(Enumerable.Repeat(str ? "\"a\"" : "1", optional))));
        }
        return calls.Distinct().Select(a => "{ " + f.Name + (a.Length > 0 ? " " + a : "") + "; end; L_End: end; }");
    }

    private static IEnumerable<string> Scripts()
    {
        var registry = CommandRegistry.CreateDefault();
        return ScriptTestEnv.Env.Buildins.Where(f => registry.IsAdapted(f.Name)).SelectMany(Calls);
    }

    [Fact]
    public void EveryCommandIsCalled()
    {
        var registry = CommandRegistry.CreateDefault();
        Assert.All(registry.Names, n => Assert.Contains(ScriptTestEnv.Env.Buildins, f => f.Name == n));
    }

    [Fact]
    public void WithoutAGameNoCommandThrows()
    {
        var failures = new List<string>();
        foreach (var body in Scripts())
        {
            var r = new ScriptRunner();
            try { r.Vm.RunScript(ScriptTestEnv.Compile(body), 0, ScriptRunner.Player); }
            catch (Exception ex) { failures.Add($"{body}: {ex.GetType().Name} {ex.Message}"); }
        }
        Assert.Empty(failures);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhenEveryLookupFailsNoCommandThrows(bool attached)
    {
        var failures = new List<string>();
        foreach (var body in Scripts())
        {
            var e = new CommandEnv();
            foreach (var g in e.Groups) g.Fallback = ResultCode.NotFound;
            e.Click(attached ? body : "{ detachrid; " + body[1..]);
            e.T.Scheduler.RunAll();
            failures.AddRange(e.Errors.Where(m => m.Contains("Exception")).Select(m => $"{body}: {m.Split('\n')[0]}"));
            if (attached) continue;
            foreach (var g in e.Groups)
                foreach (var (method, args) in g.Calls)
                    if (method != "Get" && (args.OfType<CallContext>().Any(c => c.Subject == NpcTestApi.CharId)
                                            || args.Skip(1).Take(1).OfType<int>().Any(x => x == NpcTestApi.CharId)))
                        failures.Add($"{body}: {method} on the detached player");
        }
        Assert.Empty(failures);
    }
}
