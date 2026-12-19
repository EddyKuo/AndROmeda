// The script commands no test ran before 2026-12-18 (ro_server/tools/gate/branch_coverage.py "commandsNeverRun": 32
// adapters) over fake Game API groups: which operation each one calls with which arguments, and what it pushes back.
// Expected values follow rathena src/map/script.cpp (commit 1c33058); the line ranges are in each Commands/*.cs.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class UncoveredCommandTests
{
    private sealed class Env
    {
        public NpcTestApi T { get; } = new();
        public Dictionary<string, FakeGroup> Groups { get; } = [];

        public Env()
        {
            Add<ICastleApi>("Castle");
            Add<IStatusApi>("Status");
            Add<IMarketApi>("Market");
            Add<IWaitingRoomApi>("WaitingRoom");
            Add<IBattlegroundApi>("Battleground");
            Add<IInstanceApi>("Instance");
            Add<IItemUiApi>("ItemUi");
            Add<IHomunculusApi>("Homunculus");
            T.Npc.Handlers["Find"] = a => (string)a[1]! == "Room#1" ? ApiResult<int>.Success(4321) : (ApiResult<int>)ResultCode.NotFound;
            T.Player.Handlers["Heal"] = _ => ApiResult<int>.Success(1);
        }

        private void Add<TApi>(string name) where TApi : class
        {
            var (api, f) = FakeGroup.Create<TApi>();
            T.Game.Handlers["get_" + name] = _ => api;
            Groups[name] = f;
        }

        public FakeGroup this[string name] => Groups[name];

        public object?[] Single(string group, string method) => Assert.Single(this[group].Calls, c => c.Method == method).Args;
    }

    private static FakeGroup Player(Env e) => e.T.Player;

    [Fact]
    public void AgitStartAndEndTheirEdition()
    {
        var e = new Env();
        e["Castle"].Handlers["AgitStart"] = _ => ApiResult<bool>.Success(true);
        e["Castle"].Handlers["AgitEnd"] = _ => ApiResult<bool>.Success(true);
        e.T.Click("{ agitstart3; agitend2; agitend3; end; }");
        Assert.Equal([("AgitStart", 3), ("AgitEnd", 2), ("AgitEnd", 3)], e["Castle"].Calls.Select(c => (c.Method, (int)c.Args[1]!)));
    }

    [Fact]
    public void HealAndPercentHealGoToTheAttachedPlayer()
    {
        var e = new Env();
        e["Status"].Handlers["PercentHeal"] = _ => ApiResult<int>.Success(1);
        e.T.Click("{ heal 100, -5; percentheal 50, 25; end; }");
        var heal = Assert.Single(Player(e).Calls, c => c.Method == "Heal").Args;
        Assert.Equal((NpcTestApi.CharId, 100, -5), (((CallContext)heal[0]!).Subject, (int)heal[1]!, (int)heal[2]!));
        var pct = e.Single("Status", "PercentHeal");
        Assert.Equal((NpcTestApi.CharId, 50, 25), (((CallContext)pct[0]!).Subject, (int)pct[1]!, (int)pct[2]!));
        Assert.Empty(e.T.Errors);
    }

    [Fact]
    public void SetcartDefaultsToTypeOne()
    {
        var e = new Env();
        e["Market"].Handlers["SetCart"] = _ => ApiResult.Success;
        e.T.Click("{ setcart; setcart 0; end; }"); // script.cpp:10647-10661: int32 type = 1 unless given
        Assert.Equal([1, 0], e["Market"].Calls.Where(c => c.Method == "SetCart").Select(c => (int)c.Args[1]!));
    }

    [Fact]
    public void TheEquipReadsPushWhatTheSlotHolds()
    {
        var e = new Env();
        e["Market"].Handlers["GetEquip"] = a => (int)a[1]! switch
        {
            1 => ApiResult<EquipSlotInfo>.Success(new EquipSlotInfo(2301, "Cotton_Shirt", 4, true)),
            2 => ApiResult<EquipSlotInfo>.Success(new EquipSlotInfo(2104, "Guard", 0, false)),
            _ => (ApiResult<EquipSlotInfo>)ResultCode.NotFound,
        };
        e["Market"].Handlers["RefineChance"] = a => ApiResult<int>.Success((bool)a[2]! ? 90 : 60);
        e.T.Click("""
            {
                $@name$ = getequipname(1); $@none$ = getequipname(3);
                $@worn1 = getequipisequiped(1); $@worn3 = getequipisequiped(3);
                $@ref1 = getequipisenableref(1); $@ref2 = getequipisenableref(2);
                $@cnt1 = getequiprefinerycnt(1); $@cnt3 = getequiprefinerycnt(3);
                $@pct = getequippercentrefinery(1); $@pcte = getequippercentrefinery(1, true);
                end;
            }
            """);
        Assert.Equal(("Cotton_Shirt", ""), (e.T.GlobalStr("$@name$"), e.T.GlobalStr("$@none$"))); // "" when nothing is worn
        Assert.Equal((1L, 0L), (e.T.Global("$@worn1"), e.T.Global("$@worn3")));
        Assert.Equal((1L, 0L), (e.T.Global("$@ref1"), e.T.Global("$@ref2"))); // not refineable: 0
        Assert.Equal((4L, 0L), (e.T.Global("$@cnt1"), e.T.Global("$@cnt3")));
        Assert.Equal((60L, 90L), (e.T.Global("$@pct"), e.T.Global("$@pcte"))); // enriched ores
    }

    [Fact]
    public void RefineResultsAndTheirDefaults()
    {
        var e = new Env();
        e["Market"].Handlers["RefineSuccess"] = a => (int)a[1]! == 1 ? ApiResult<int>.Success(4 + (int)a[2]!) : (ApiResult<int>)ResultCode.NotFound;
        e["Market"].Handlers["RefineDowngrade"] = a => (int)a[1]! == 1 ? ApiResult<int>.Success(7 - (int)a[2]!) : (ApiResult<int>)ResultCode.NotFound;
        e["Market"].Handlers["RefineFail"] = a => (int)a[1]! == 1 ? ApiResult.Success : (ApiResult)ResultCode.NotFound;
        e.T.Click("{ $@up = successrefitem(1); $@up3 = successrefitem(1, 3); $@down = downrefitem(1); $@fail = failedrefitem(1); end; }");
        // successrefitem/downrefitem: the count defaults to 1 (script.cpp:9728-9797, 9836-9876) and the new refine is pushed;
        // failedrefitem pushes 1 when an item was there (9802-9831)
        Assert.Equal((5L, 7L, 6L, 1L), (e.T.Global("$@up"), e.T.Global("$@up3"), e.T.Global("$@down"), e.T.Global("$@fail")));
        Assert.Equal([1, 3], e["Market"].Calls.Where(c => c.Method == "RefineSuccess").Select(c => (int)c.Args[2]!));

        // nothing at the position: logged and -1 / 0 pushed; SCRIPT_CMD_FAILURE only warns, the script goes on
        // (run_func, script.cpp:4134-4138)
        foreach (var (cmd, miss) in new[] { ("successrefitem", -1L), ("failedrefitem", 0L), ("downrefitem", -1L) })
        {
            var m = new Env();
            foreach (var (k, v) in e["Market"].Handlers) m["Market"].Handlers[k] = v;
            m.T.Click($"{{ $@miss = {cmd}(9); $@after = 1; end; }}");
            Assert.Equal((miss, 1L), (m.T.Global("$@miss"), m.T.Global("$@after")));
            Assert.Contains(m.T.Errors, x => x.Contains($"Script command '{cmd}' returned failure."));
            Assert.Contains(m.T.Errors, x => x.Contains($"buildin_{cmd}: No item equipped at pos 9"));
        }
    }

    [Fact]
    public void SearchstoresChecksItsArgumentsFirst()
    {
        var e = new Env();
        e["Market"].Handlers["OpenSearchStore"] = _ => ApiResult.Success;
        foreach (var (args, error) in new[] { ("0, 0", "The amount of uses must be a number between 1 and 255"),
                     ("256, 0", "The amount of uses must be a number between 1 and 255"), ("5, 2", "Invalid effect id 2") })
        {
            var bad = new Env();
            bad.T.Click($"{{ searchstores {args}; end; }}");
            Assert.Empty(bad["Market"].Calls); // script.cpp:22686-22741: uses 1..UINT8_MAX, effect NORMAL or EFFECT_MAX-1
            Assert.Contains(bad.T.Errors, m => m.Contains(error));
        }
        e.T.Click("""{ searchstores 10, 1, "all"; searchstores 3, 0, "payon"; end; }""");
        var maps = e["Market"].Calls.Select(c => ((int)c.Args[1]!, (int)c.Args[2]!, (string?)c.Args[3])).ToList();
        Assert.Equal([(10, 1, null), (3, 0, "payon")], maps); // "all": every map (map id 0)
    }

    [Fact]
    public void UiCommandsOpenTheirWindow()
    {
        var e = new Env();
        e["Market"].Handlers["OpenRefineUi"] = _ => ApiResult.Success;
        e["Market"].Handlers["SetupBuyingStore"] = _ => ApiResult<int>.Success(0);
        e["ItemUi"].Handlers["OpenEnchantGrade"] = _ => ApiResult.Success;
        e["ItemUi"].Handlers["OpenEnchant"] = a => (long)a[1]! == 7 ? ApiResult.Success : (ApiResult)ResultCode.NotFound;
        e.T.Click("{ refineui; buyingstore 5; enchantgradeui; item_enchant 7; end; }");
        Assert.Single(e["Market"].Calls, c => c.Method == "OpenRefineUi");
        Assert.Equal(5, (int)e.Single("Market", "SetupBuyingStore")[1]!);
        Assert.Single(e["ItemUi"].Calls, c => c.Method == "OpenEnchantGrade");
        Assert.Empty(e.T.Errors);
        var bad = new Env();
        bad["ItemUi"].Handlers["OpenEnchant"] = _ => (ApiResult)ResultCode.NotFound;
        bad.T.Click("{ item_enchant 8; end; }");
        Assert.Contains(bad.T.Errors, m => m.Contains("8 is not a valid item enchant index")); // script.cpp:27391-27415
    }

    [Fact]
    public void HomevolutionChecksTheIntimacy()
    {
        var e = new Env();
        e["Homunculus"].Handlers["Evolve"] = _ => ApiResult.Success;
        e.T.Click("{ homevolution; end; }");
        Assert.True((bool)e.Single("Homunculus", "Evolve")[1]!); // homunculus_evo_intimacy_need (script.cpp:12700-12715)
    }

    [Fact]
    public void InstanceCheckGuildAndClan()
    {
        var e = new Env();
        e["Instance"].Handlers["CheckGuild"] = a => (int)a[1]! == 7 ? ApiResult<bool>.Success((int)a[2]! <= 2) : (ApiResult<bool>)ResultCode.NotFound;
        e["Instance"].Handlers["CheckClan"] = a => ApiResult<bool>.Success(true);
        e.T.Click("{ $@ok = instance_check_guild(7, 2, 10, 99); $@few = instance_check_guild(7, 3); $@clan = instance_check_clan(1); $@none = instance_check_guild(8); $@after = 1; end; }");
        // an unknown guild pushes 0 and returns SCRIPT_CMD_FAILURE (script.cpp:22104-22156), a warning only
        Assert.Equal((1L, 0L, 1L, 0L, 1L), (e.T.Global("$@ok"), e.T.Global("$@few"), e.T.Global("$@clan"), e.T.Global("$@none"), e.T.Global("$@after")));
        var guild = e["Instance"].Calls.First(c => c.Method == "CheckGuild").Args;
        Assert.Equal((2, 10, 99), ((int)guild[2]!, (int)guild[3]!, (int)guild[4]!));
        // defaults: amount 1, min level 1, max level MAX_LEVEL (script.cpp:22104-22156)
        var clan = e.Single("Instance", "CheckClan");
        Assert.Equal((1, 1), ((int)clan[2]!, (int)clan[3]!));
        var bad = new Env();
        bad.T.Click("{ $@bad = instance_check_guild(7, 1, 0); end; }");
        Assert.Contains(bad.T.Errors, m => m.Contains("buildin_instance_check_guild: Invalid min level, 0"));
        Assert.Empty(bad["Instance"].Calls);
    }

    [Fact]
    public void WaitingRoomAndBattlegroundCommands()
    {
        var e = new Env();
        e["WaitingRoom"].Handlers["Kick"] = _ => ApiResult.Success;
        e["WaitingRoom"].Handlers["Users"] = a => (int)a[1]! == 4321 ? ApiResult<IReadOnlyList<int>>.Success([2000001, 2000002]) : (ApiResult<IReadOnlyList<int>>)ResultCode.NotFound;
        e["Battleground"].Handlers["Warp"] = _ => ApiResult.Success;
        e["Battleground"].Handlers["JoinFirstWaiting"] = a => (string?)a[3] == "nomap" ? (ApiResult<bool>)ResultCode.InvalidArgument : ApiResult<bool>.Success(true);
        e.T.Click("""
            {
                waitingroomkick "Room#1", "Tester";
                waitingroomkick "Nobody#1", "Tester";
                getwaitingroomusers "Room#1";
                $@count = .@waitingroom_usercount;
                $@second = .@waitingroom_users[1];
                bg_warp 3, "bat_a01", 50, 60;
                $@joined = waitingroom2bg_single(3, "bat_a01", 10, 20, "Room#1");
                $@bad = waitingroom2bg_single(3, "nomap", 10, 20, "Room#1");
                end;
            }
            """);
        var kick = e.Single("WaitingRoom", "Kick"); // an unknown NPC kicks nobody
        Assert.Equal((4321, "Tester"), ((int)kick[1]!, System.Text.Encoding.Latin1.GetString((byte[])kick[2]!)));
        Assert.Equal((2L, 2000002L), (e.T.Global("$@count"), e.T.Global("$@second")));
        var warp = e.Single("Battleground", "Warp");
        Assert.Equal((3, "bat_a01", 50, 60), ((int)warp[1]!, (string)warp[2]!, (int)warp[3]!, (int)warp[4]!));
        Assert.Equal((1L, 0L), (e.T.Global("$@joined"), e.T.Global("$@bad")));
        Assert.Contains(e.T.Errors, m => m.Contains("Map nomap requires the mapflag MF_BATTLEGROUND"));
    }

    [Fact]
    public void GettimetickTypes()
    {
        var e = new Env();
        var before = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        e.T.Click("{ $@sys = gettimetick(0); $@day = gettimetick(1); $@unix = gettimetick(2); end; }");
        var after = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Assert.Equal(e.T.Scheduler.NowMs, e.T.Global("$@sys")); // gettick(), here the scheduler's clock
        Assert.InRange(e.T.Global("$@day"), 0, 86399); // seconds since midnight
        Assert.InRange(e.T.Global("$@unix"), before, after); // time(nullptr)
    }

    [Fact]
    public void CmdothernpcRunsOnCommandLabels()
    {
        var e = new Env();
        var target = ScriptTestEnv.Compile("{ end; OnCommandGo: $@went = 1; end; }", ParseOptions.UseLabelDb);
        e.T.Runtime.Register(new Runtime.NpcScriptEntry(NpcTestApi.NpcId + 1, "Other", "Other", target));
        e.T.Click("{ $@found = cmdothernpc(\"Other\", \"Go\"); $@missing = cmdothernpc(\"Other\", \"Stop\"); end; }");
        e.T.Scheduler.RunAll();
        // script.cpp:11630-11648: npc_event_do("<npc>::OnCommand<command>"), 1 when it ran
        Assert.Equal((1L, 0L, 1L), (e.T.Global("$@found"), e.T.Global("$@missing"), e.T.Global("$@went")));
        Assert.Contains(e.T.Errors, m => m.Contains("NPCEvent 'Other::OnCommandStop' not found!"));
    }

    [Fact]
    public void DoeventRunsTheLabelForTheAttachedPlayer()
    {
        var e = new Env();
        var target = ScriptTestEnv.Compile("{ end; OnGo: $@rid = getcharid(0); end; }", ParseOptions.UseLabelDb);
        e.T.Runtime.Register(new Runtime.NpcScriptEntry(NpcTestApi.NpcId + 1, "Other", "Other", target));
        e.T.Click("{ doevent \"Other::OnGo\"; end; }");
        e.T.Scheduler.RunAll();
        Assert.Equal(NpcTestApi.CharId, e.T.Global("$@rid")); // npc_event(sd, ...): runs with the player attached
    }

    [Fact]
    public void AttachAndDetachTheNpcTimer()
    {
        var e = new Env();
        e.T.Click("{ $@a = attachnpctimer(); $@d = detachnpctimer(); $@a2 = attachnpctimer(\"Tester\"); end; }");
        Assert.Equal((0L, 0L, 0L), (e.T.Global("$@a"), e.T.Global("$@d"), e.T.Global("$@a2"))); // 0 on success
        // script.cpp:11894-11940: an unknown player or NPC is an error that ends the script
        var bad = new Env();
        bad.T.Click("{ attachnpctimer \"Nobody\"; end; }");
        Assert.Contains(bad.T.Errors, m => m.Contains("attachnpctimer: Invalid player."));
        var bad2 = new Env();
        bad2.T.Click("{ detachnpctimer \"Nobody#9\"; end; }");
        Assert.Contains(bad2.T.Errors, m => m.Contains("detachnpctimer: Invalid NPC."));
    }

    [Fact]
    public void GetenchantgradeOutsideAnItemScript()
    {
        // script.cpp:26788-26818: -1 when the slot holds nothing known; an index past EQI_MAX is logged
        var e = new Env();
        e.T.Click("{ $@cur = getenchantgrade(); $@slot = getenchantgrade(EQI_ARMOR); $@bad = getenchantgrade(99); end; }");
        Assert.Equal((-1L, -1L, -1L), (e.T.Global("$@cur"), e.T.Global("$@slot"), e.T.Global("$@bad")));
        Assert.Contains(e.T.Errors, m => m.Contains("buildin_getenchantgrade: Unknown equip index '99'"));
    }
}
