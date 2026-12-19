// ItemScriptRunner.Run without a global lock (918-code-review-and-refactor-plan.md §4.3 axis C 1): many players run item
// scripts at the same time, as they do on different map actors. Each run adds names to the shared string table at run
// time (setd/getd, rathena script.cpp buildin_setd -> add_str), rolls rand (rnd_value) and writes the player's own
// variables; meanwhile new item scripts are parsed. Nothing may be lost or mixed up between players.
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class ItemScriptConcurrencyTests
{
    // Own environment: no other test class parses against this string table.
    private static readonly Lazy<ScriptEnvironment> Env = new(() => ScriptEnvironment.Load(TestPaths.RathenaRoot));

    private const string Script = """
        .@n = rand(1, 1000000);
        setd "@stress_" + .@n, .@n;
        if (getd("@stress_" + .@n) != .@n) @bad += 1;
        setd "@own_" + (.@n % 97), .@n;
        if (getd("@own_" + (.@n % 97)) != .@n) @bad += 1;
        @text$ = "x" + .@n;
        if (@text$ != "x" + .@n) @bad += 1;
        setarray @arr[0], 1, 2, 3;
        @sum += getarraysize(@arr);
        @runs += 1;
        """;

    [Theory]
    [InlineData(0)] // Random.Shared
    [InlineData(7)] // a seeded Random under its own lock
    public void ManyPlayersRunItemScriptsAtOnce(int seed)
    {
        const int players = 16, runs = 300;
        var env = Env.Value;
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var runner = new ItemScriptRunner(env, null, seed: seed) { Log = log.Enqueue };
        var start = new Barrier(players);
        var errors = new System.Collections.Concurrent.ConcurrentQueue<Exception>();
        var threads = Enumerable.Range(0, players).Select(i => new Thread(() =>
        {
            var charId = 150100 + i;
            try
            {
                start.SignalAndWait();
                for (var k = 0; k < runs; k++)
                {
                    var r = runner.Run(new ItemScriptContext(charId, 501, ItemScriptRunKind.Use, Script));
                    Assert.Equal(RunStatus.Ended, r.Status);
                    // a new script now and then: parsed under the runner's gate while the others run
                    if (k % 25 == 0)
                        runner.Run(new ItemScriptContext(charId, 502, ItemScriptRunKind.Use, $"@parsed_{seed}_{i}_{k} = {k}; @parsed += 1;"));
                }
            }
            catch (Exception e) { errors.Enqueue(e); }
        })).ToList();
        foreach (var t in threads) t.Start();
        foreach (var t in threads) Assert.True(t.Join(TimeSpan.FromMinutes(2)));
        Assert.Empty(errors);

        long Read(int charId, string name) =>
            runner.Variables.Get(VarScope.CharacterTemp, charId, 0)!.GetNum(RegDb.Uid(env.Str.Search(name), 0));
        for (var i = 0; i < players; i++)
        {
            var charId = 150100 + i;
            Assert.Equal(runs, Read(charId, "@runs"));
            Assert.Equal(3L * runs, Read(charId, "@sum"));
            Assert.Equal(0, Read(charId, "@bad"));
            Assert.Equal(runs / 25, Read(charId, "@parsed"));
        }

        // every name has one id and the id gives the name back (add_str under contention)
        for (var i = 0; i < players; i++)
            for (var k = 0; k < runs; k += 25)
            {
                var name = $"@parsed_{seed}_{i}_{k}";
                var id = env.Str.Search(name);
                Assert.True(id > 0, name);
                Assert.Equal(name, env.Str.GetString(id));
            }
        Assert.DoesNotContain(log, l => l.Contains("does not parse", StringComparison.Ordinal));
    }

    [Fact]
    public void StringTableAddIsAtomicUnderContention()
    {
        var table = new StringTable();
        const int threads = 8, names = 2000;
        var ids = new int[threads][];
        Parallel.For(0, threads, t =>
        {
            ids[t] = new int[names];
            for (var k = 0; k < names; k++) ids[t][k] = table.Add($"name_{(k + t * 7) % names}");
        });
        for (var k = 0; k < names; k++)
        {
            var id = table.Search($"NAME_{k}"); // case-insensitive, like search_str
            Assert.True(id >= StringTable.LabelStart);
            Assert.Equal($"name_{k}", table.GetString(id));
            for (var t = 0; t < threads; t++) Assert.Equal(id, ids[t][(k - t * 7 % names + names) % names]);
        }
        Assert.Equal(StringTable.LabelStart + names, table.Count);
    }
}
