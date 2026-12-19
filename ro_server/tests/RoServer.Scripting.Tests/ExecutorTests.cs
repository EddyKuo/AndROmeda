using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

/// <summary>The S1 commands and the run_script_main state machine.</summary>
[Collection(SharedEnvWriters.Name)]
public sealed class ExecutorTests
{
    [Fact]
    public void SleepPausesWithoutAThreadAndResumes()
    {
        var r = new ScriptRunner();
        var (st, res) = r.Run("{ $@sleep_a = 1; sleep 500; $@sleep_b = 2; sleep 250; $@sleep_c = 3; end; }");

        Assert.Equal(new RunResult(RunStatus.Sleeping, 500), res);
        Assert.Equal(ScriptRunState.RerunLine, st.State);
        Assert.Equal(0, st.Rid); // sleep detaches the player
        Assert.Equal(1, r.Global("$@sleep_a"));
        Assert.Equal(0, r.Global("$@sleep_b"));

        Assert.Equal(new RunResult(RunStatus.Sleeping, 250), r.Vm.Resume(st));
        Assert.Equal(2, r.Global("$@sleep_b"));
        Assert.Equal(0, r.Global("$@sleep_c"));

        Assert.Equal(RunStatus.Ended, r.Vm.Resume(st).Status);
        Assert.Equal(3, r.Global("$@sleep_c"));
    }

    [Fact]
    public void Sleep2KeepsThePlayerAndEndsWhenTheyLeave()
    {
        var r = new ScriptRunner();
        var (st, res) = r.Run("{ sleep2 100; $@sleep2_a = 1; sleep2 100; $@sleep2_b = 1; end; }");
        Assert.Equal(RunStatus.Sleeping, res.Status);
        Assert.Equal(ScriptRunner.Player, st.Rid);

        Assert.Equal(RunStatus.Sleeping, r.Vm.Resume(st).Status);
        Assert.Equal(1, r.Global("$@sleep2_a"));

        r.Host.Players.Clear(); // the player logs out while the script sleeps
        Assert.Equal(RunStatus.Ended, r.Vm.Resume(st).Status);
        Assert.Equal(0, r.Global("$@sleep2_b"));
    }

    [Fact]
    public void SleepKeepsScopeVariables()
    {
        var r = new ScriptRunner();
        var (st, _) = r.Run("{ .@keep = 41; sleep 10; $@keep_r = .@keep + 1; end; }");
        r.Vm.Resume(st);
        Assert.Equal(42, r.Global("$@keep_r"));
    }

    [Fact]
    public void ArrayCommands()
    {
        var r = new ScriptRunner();
        r.Run("""
            {
                setarray $@arr_a[0], 10, 20, 30;
                $@arr_size = getarraysize($@arr_a);
                $@arr_1 = $@arr_a[1];
                setarray $@arr_a[5], 60;
                $@arr_size2 = getarraysize($@arr_a);
                copyarray $@arr_b[0], $@arr_a[1], 2;
                cleararray $@arr_a[0], 7, 2;
                setarray $@arr_s$[0], "x", "y";
                $@arr_ssize = getarraysize($@arr_s$);
                copyarray $@arr_a[1], $@arr_a[0], 3; // overlapping, copied backwards
                end;
            }
            """);
        Assert.Equal(3, r.Global("$@arr_size"));
        Assert.Equal(20, r.Global("$@arr_1"));
        Assert.Equal(6, r.Global("$@arr_size2"));
        Assert.Equal(20, r.Global("$@arr_b", 0));
        Assert.Equal(30, r.Global("$@arr_b", 1));
        Assert.Equal(2, r.Global("$@arr_ssize"));
        Assert.Equal("y", r.GlobalStr("$@arr_s$", 1));
        // after cleararray: 7 7 30 0 0 60; after the overlapping copy: 7 7 7 30 0 60
        Assert.Equal([7, 7, 7, 30, 0, 60], Enumerable.Range(0, 6).Select(i => r.Global("$@arr_a", (uint)i)));
    }

    [Fact]
    public void GetarraysizeCountsIndexZeroOnlyWhenSet()
    {
        var r = new ScriptRunner();
        r.Run("{ $@gz[3] = 1; $@gz_n = getarraysize($@gz); $@gz[3] = 0; $@gz_m = getarraysize($@gz); end; }");
        Assert.Equal(4, r.Global("$@gz_n"));
        Assert.Equal(0, r.Global("$@gz_m"));
    }

    [Fact]
    public void PostAndPreIncrement()
    {
        var r = new ScriptRunner();
        r.Run("{ .@i = 5; $@inc_post = .@i++; $@inc_pre = ++.@i; $@inc_v = .@i; .@i += 3; .@i <<= 1; $@inc_w = .@i; end; }");
        Assert.Equal(5, r.Global("$@inc_post"));
        Assert.Equal(7, r.Global("$@inc_pre"));
        Assert.Equal(7, r.Global("$@inc_v"));
        Assert.Equal(20, r.Global("$@inc_w"));
    }

    [Fact]
    public void CallfuncRunsAGlobalFunctionWithItsOwnScope()
    {
        var env = ScriptTestEnv.Env;
        var fn = ScriptTestEnv.Compile("{ .@x = getarg(0) + getarg(1, 100); if (getargcount() > 2) set getarg(2), .@x; return .@x * 2; }", ParseOptions.ReturnEmptyScript);
        env.UserFunctions["F_ExecutorTestAdd"] = fn;
        var r = new ScriptRunner();
        r.Run("""
            {
                .@x = 1;
                $@cf_a = callfunc("F_ExecutorTestAdd", 2, 3, .@out);
                $@cf_b = callfunc("F_ExecutorTestAdd", 5);
                $@cf_x = .@x;
                $@cf_out = .@out;
                end;
            }
            """);
        Assert.Equal(10, r.Global("$@cf_a"));
        Assert.Equal(210, r.Global("$@cf_b"));
        Assert.Equal(1, r.Global("$@cf_x")); // the caller's .@x is not touched
        Assert.Equal(5, r.Global("$@cf_out")); // .@ references passed in write the caller's scope
    }

    [Fact]
    public void CallfuncOfAMissingFunctionEnds()
    {
        var r = new ScriptRunner();
        var (st, res) = r.Run("""{ callfunc "F_NotLoadedAnywhere"; $@cfm = 1; end; }""");
        Assert.Equal(RunStatus.Ended, res.Status);
        Assert.Equal(0, r.Global("$@cfm"));
        Assert.Contains("Function not found", st.LastError);
    }

    [Fact]
    public void GetargWithoutDefaultOutOfRangeEnds()
    {
        var r = new ScriptRunner();
        var (st, _) = r.Run("{ callsub S_Arg, 1; $@ga = 1; end; S_Arg: $@ga_v = getarg(1); return; }");
        Assert.Equal(0, r.Global("$@ga"));
        Assert.Contains("out of range", st.LastError);
    }

    [Fact]
    public void RandStaysInRange()
    {
        var r = new ScriptRunner();
        r.Run("{ for (.@i = 0; .@i < 200; .@i++) { .@v = rand(3); .@w = rand(5, 7); if (.@v < 0 || .@v > 2 || .@w < 5 || .@w > 7) $@rand_bad++; } end; }");
        Assert.Equal(0, r.Global("$@rand_bad"));

        var (st, _) = r.Run("{ .@v = rand(1); $@rand_after = 1; end; }");
        Assert.Contains("too small", st.LastError);
        Assert.Equal(0, r.Global("$@rand_after"));
    }

    [Fact]
    public void StringAndMathHelpers()
    {
        var r = new ScriptRunner();
        r.Run("""
            {
                $@h_len = getstrlen("hello");
                $@h_ch$ = charat("hello", 1);
                $@h_up$ = strtoupper("abC1");
                $@h_lo$ = strtolower("ABc1");
                $@h_pow = pow(2, 10);
                $@h_sqrt = sqrt(99);
                $@h_cap = cap_value(15, 0, 10);
                end;
            }
            """);
        Assert.Equal(5, r.Global("$@h_len"));
        Assert.Equal("e", r.GlobalStr("$@h_ch$"));
        Assert.Equal("ABC1", r.GlobalStr("$@h_up$"));
        Assert.Equal("abc1", r.GlobalStr("$@h_lo$"));
        Assert.Equal(1024, r.Global("$@h_pow"));
        Assert.Equal(9, r.Global("$@h_sqrt"));
        Assert.Equal(10, r.Global("$@h_cap"));
    }

    [Fact]
    public void CommandWithoutAdapterEndsTheScript()
    {
        var r = new ScriptRunner();
        var (st, res) = r.Run("""{ $@na_a = 1; pcfollow 1, 2; $@na_b = 1; end; }""");
        Assert.Equal(RunStatus.Ended, res.Status);
        Assert.Equal(1, r.Global("$@na_a"));
        Assert.Equal(0, r.Global("$@na_b"));
        Assert.Contains("'pcfollow' is not adapted", st.LastError);
    }

    [Fact]
    public void DivisionByZeroEnds()
    {
        var r = new ScriptRunner();
        var (st, _) = r.Run("{ .@z = 0; $@div = 5 / .@z; $@div_after = 1; end; }");
        Assert.Equal(0, r.Global("$@div_after"));
        Assert.Contains("division by zero", st.LastError);
    }

    [Fact]
    public void EndlessLoopIsStopped()
    {
        var r = new ScriptRunner();
        var (st, res) = r.Run("{ L_Spin: goto L_Spin; }");
        Assert.Equal(RunStatus.Ended, res.Status);
        Assert.Contains("infinity loop", st.LastError);
    }
}
