// getrandomoptinfo in random option scripts (ItemScriptRunner), and getequiprandomoption, setrandomoption,
// randomoptgroup and open_roulette over a fake ItemUi group (Scripting/Commands/*.cs).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class RandomOptionRouletteCommandTests
{
    private const int CharId = 150001;
    private const int SpStr = 13; // map.hpp SP_STR

    // Own environment: ItemScriptRunner serialises on its own lock (see ItemScriptTests).
    private static readonly Lazy<ScriptEnvironment> Env = new(() => ScriptEnvironment.Load(TestPaths.RathenaRoot));

    private static (List<StatusModifier> Mods, List<string> Log) RunOption(string script, int optIndex, int optId, int value, int param)
    {
        var (status, sf) = FakeGroup.Create<IStatusApi>();
        var (game, gf) = FakeGroup.Create<IGameApi>();
        gf.Handlers["get_Status"] = _ => status;
        var mods = new List<StatusModifier>();
        sf.Handlers["AddModifier"] = a => { mods.Add((StatusModifier)a[1]!); return ApiResult.Success; };
        var log = new List<string>();
        var runner = new ItemScriptRunner(Env.Value, game) { Log = log.Add };
        var r = runner.Run(new ItemScriptContext(CharId, 2302, ItemScriptRunKind.Bonus, script, EquipItemId: 2302,
            OptionIndex: optIndex, OptionId: optId, OptionValue: value, OptionParam: param));
        Assert.Equal(RunStatus.Ended, r.Status);
        return (mods, log);
    }

    [Fact]
    public void GetrandomoptinfoReadsTheRunningOption()
    {
        // item_randomopt_db.yml VAR_STRAMOUNT
        var (mods, log) = RunOption("bonus bStr,getrandomoptinfo(ROA_VALUE);", 1, 3, 4, 0);
        Assert.Equal([(SpStr, 4)], mods.Select(m => (m.Type, m.Values.Single())));
        Assert.Empty(log);
        (mods, _) = RunOption("bonus bStr,getrandomoptinfo(ROA_ID) + getrandomoptinfo(ROA_PARAM);", 0, 3, 4, 2);
        Assert.Equal([(SpStr, 5)], mods.Select(m => (m.Type, m.Values.Single())));
    }

    [Fact]
    public void GetrandomoptinfoOutsideAnOptionScriptIsZero()
    {
        var (mods, _) = RunOption("bonus bStr,1 + getrandomoptinfo(ROA_VALUE);", -1, 0, 0, 0);
        Assert.Equal([(SpStr, 1)], mods.Select(m => (m.Type, m.Values.Single())));
        var (_, log) = RunOption("bonus bStr,1 + getrandomoptinfo(7);", 0, 3, 4, 0);
        Assert.Contains(log, l => l.Contains("Invalid attribute type 7"));
    }

    private static (NpcTestApi T, FakeGroup Ui) New()
    {
        var t = new NpcTestApi();
        var (ui, f) = FakeGroup.Create<IItemUiApi>();
        t.Game.Handlers["get_ItemUi"] = _ => ui;
        return (t, f);
    }

    [Fact]
    public void GetequiprandomoptionReadsASlot()
    {
        var (t, f) = New();
        f.Handlers["GetEquipOptions"] = a => (int)a[1]! == 7
            ? ApiResult<IReadOnlyList<RandomOptionValue>>.Success([new(3, 4, 1), new(0, 0, 0), new(0, 0, 0), new(0, 0, 0), new(0, 0, 0)])
            : (ApiResult<IReadOnlyList<RandomOptionValue>>)ResultCode.NotFound;
        t.Click("""
            {
                $@id = getequiprandomoption(EQI_ARMOR, 0, ROA_ID);
                $@val = getequiprandomoption(EQI_ARMOR, 0, ROA_VALUE);
                $@par = getequiprandomoption(EQI_ARMOR, 0, ROA_PARAM);
                $@empty = getequiprandomoption(EQI_ARMOR, 1, ROA_ID);
                $@none = getequiprandomoption(EQI_HEAD_TOP, 0, ROA_ID);
                end;
            }
            """);
        Assert.Equal((3, 4, 1, 0), (t.Global("$@id"), t.Global("$@val"), t.Global("$@par"), t.Global("$@empty")));
        Assert.Equal(-1, t.Global("$@none"));
        Assert.Equal(NpcTestApi.CharId, ((CallContext)f.Calls[0].Args[0]!).Subject);
    }

    [Fact]
    public void SetrandomoptionPassesTheOption()
    {
        var (t, f) = New();
        f.Handlers["SetEquipOption"] = a => (int)a[1]! == 7 ? ApiResult.Success : (ApiResult)ResultCode.NotFound;
        f.Handlers["GetEquipOptions"] = _ => (ApiResult<IReadOnlyList<RandomOptionValue>>)ResultCode.NotFound;
        t.Click("""{ $@ok = setrandomoption(EQI_ARMOR, 2, 3, 5, 0); $@bad = setrandomoption(EQI_HEAD_TOP, 0, 3, 5, 0); end; }""");
        Assert.Equal((1, 0), (t.Global("$@ok"), t.Global("$@bad")));
        var call = f.Calls.First(c => c.Method == "SetEquipOption");
        Assert.Equal((7, 2, new RandomOptionValue(3, 5, 0)), ((int)call.Args[1]!, (int)call.Args[2]!, (RandomOptionValue)call.Args[3]!));
        Assert.Contains(t.Errors, e => e.Contains("No item equipped at pos"));
    }

    [Fact]
    public void RandomoptgroupFillsTheArrays()
    {
        var (t, f) = New();
        f.Handlers["RollGroup"] = a => (int)a[1]! == 1
            ? ApiResult<IReadOnlyList<RandomOptionValue>>.Success([new(3, 4, 0), new(9, 50, 2), new(0, 0, 0), new(0, 0, 0), new(0, 0, 0)])
            : (ApiResult<IReadOnlyList<RandomOptionValue>>)ResultCode.NotFound;
        t.Click("""
            {
                randomoptgroup(1);
                $@id0 = .@opt_id[0]; $@v0 = .@opt_value[0];
                $@id1 = .@opt_id[1]; $@v1 = .@opt_value[1]; $@p1 = .@opt_param[1];
                $@n = getarraysize(.@opt_id);
                end;
            }
            """);
        Assert.Equal((3, 4, 9, 50, 2), (t.Global("$@id0"), t.Global("$@v0"), t.Global("$@id1"), t.Global("$@v1"), t.Global("$@p1")));
        Assert.Equal(2, t.Global("$@n")); // trailing zeros are not array entries
    }

    [Fact]
    public void OpenRouletteOpensForTheAttachedPlayer()
    {
        var (t, f) = New();
        f.Handlers["OpenRoulette"] = _ => ApiResult.Success;
        t.Click("""{ open_roulette; $@after = 1; end; }""");
        Assert.Equal(1, t.Global("$@after"));
        Assert.Equal(NpcTestApi.CharId, ((CallContext)Assert.Single(f.Calls).Args[0]!).Subject);
    }
}
