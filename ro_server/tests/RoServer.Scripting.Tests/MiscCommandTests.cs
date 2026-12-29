// The last script commands ScriptCheck needed (Commands/Openstylist.cs, Skilleffect.cs, Resetlvl.cs, Rid2name.cs,
// Gethominfo.cs, Getinventorylist.cs, Bindatcmd.cs, BonusScript.cs, Produce.cs) over a fake Unit group, and bindatcmd /
// addrid in the runtime. Expected values follow rathena src/map/script.cpp (commit 1c33058).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Tests;

public sealed class MiscCommandTests
{
    private static (NpcTestApi T, FakeGroup Unit) New()
    {
        var t = new NpcTestApi();
        var (unit, f) = FakeGroup.Create<IUnitApi>();
        t.Game.Handlers["get_Unit"] = _ => unit;
        foreach (var m in new[] { "OpenStylist", "SetLook", "SkillEffect", "SetOption", "ResetLevel", "ResetStats", "DisplayMessage",
                     "AddMercenaryFaith", "Repair", "OpenBank", "DeleteItemExact", "SetBattleFlag", "OpenProduceList", "RunAtCommand", "ShowScript", "SpecialPopup" })
            f.Handlers[m] = _ => ApiResult.Success;
        f.Handlers["GetLook"] = a => ApiResult<int>.Success((int)a[1]! == 1 ? 7 : -1);
        f.Handlers["OpenMergeItem"] = _ => ApiResult<int>.Success(2);
        f.Handlers["RepairAll"] = _ => ApiResult<int>.Success(1);
        f.Handlers["BrokenItem"] = a => ApiResult<int>.Success((int)a[1]! == 1 ? 1201 : 0);
        f.Handlers["MercenaryFaith"] = a => ApiResult<int>.Success((int)a[1]! * 10);
        f.Handlers["ReputationPoints"] = a => (long)a[1]! == 1 ? ApiResult<long>.Success(-20) : (ApiResult<long>)ResultCode.NotFound;
        f.Handlers["AddReputationPoints"] = a => ApiResult<long>.Success((long)a[2]!);
        f.Handlers["Identify"] = a => (int)a[1]! == 5 ? ApiResult<UnitIdentity>.Success(new UnitIdentity(0x2, "Poring")) : (ApiResult<UnitIdentity>)ResultCode.NotFound;
        f.Handlers["CountItemExact"] = a => ApiResult<int>.Success(((ItemDetails)a[2]!).Refine == 4 ? 1 : 0);
        f.Handlers["FreeCell"] = a => ApiResult<MapPosition>.Success(new MapPosition((string)a[1]!, 33, 44));
        f.Handlers["AddBonusScript"] = _ => ApiResult<bool>.Success(true);
        f.Handlers["ClearBonusScripts"] = _ => ApiResult<int>.Success(1);
        f.Handlers["StatusUp"] = a => ApiResult<int>.Success(5);
        f.Handlers["NeededStatusPoints"] = a => ApiResult<int>.Success((int)a[2]! * 2);
        f.Handlers["ItemDetail"] = a => (int)a[1]! == 1201
            ? ApiResult<ItemDetail>.Success(new ItemDetail(1201, "Knife", "Knife", 50, 25, 5, 0, 2, 2, 400, 17, 0, 1, 3, 1, 1, 1, 0, 1, 0, 1, 0))
            : (ApiResult<ItemDetail>)ResultCode.NotFound;
        var find = t.Inventory.Handlers["FindItem"];
        t.Inventory.Handlers["FindItem"] = a => (string)a[1]! is "1201" or "Knife" ? ApiResult<int>.Success(1201) : find(a);
        f.Handlers["InventoryList"] = _ => ApiResult<IReadOnlyList<InventoryRow>>.Success(
            [new InventoryRow(3, 1201, 1, 0, 4, true, 0, [0, 0, 0, 0], 0, 0, 0, [new(0, 0, 0), new(0, 0, 0), new(0, 0, 0), new(0, 0, 0), new(0, 0, 0)], true, false)]);
        return (t, f);
    }

    private static object?[] Single(FakeGroup f, string method) => Assert.Single(f.Calls, c => c.Method == method).Args;

    [Fact]
    public void LookStylistAndMerge()
    {
        var (t, f) = New();
        t.Click("""{ openstylist; setlook LOOK_HAIR, 12; $@l = getlook(LOOK_HAIR); $@s = getlook(LOOK_SHOES); mergeitem; end; }""");
        Assert.Single(f.Calls, c => c.Method == "OpenStylist");
        var a = Single(f, "SetLook");
        Assert.Equal((1, 12), ((int)a[1]!, (int)a[2]!));
        Assert.Equal((7L, -1L), (t.Global("$@l"), t.Global("$@s")));
        Assert.Single(f.Calls, c => c.Method == "OpenMergeItem");
    }

    [Fact]
    public void DisguiseAndUndisguise()
    {
        // BUILDIN_FUNC(disguise) / (undisguise) (script.cpp:15117-15151, gm49): disguise gives the id or 0; undisguise gives
        // 0 when the player was disguised, 1 when not
        var (t, f) = New();
        f.Handlers["SetDisguise"] = a => (int)a[1]! == 1002 ? ApiResult<bool>.Success(true) : (ApiResult<bool>)ResultCode.InvalidArgument;
        var disguised = true;
        f.Handlers["Undisguise"] = _ => { var was = disguised; disguised = false; return ApiResult<bool>.Success(was); };
        t.Click("""{ $@a = disguise(1002); $@b = disguise(200); $@c = undisguise(); $@d = undisguise(); end; }""");
        Assert.Equal((1002L, 0L, 0L, 1L), (t.Global("$@a"), t.Global("$@b"), t.Global("$@c"), t.Global("$@d")));
        Assert.Equal(2, f.Calls.Count(c => c.Method == "SetDisguise"));
    }

    [Fact]
    public void MacroDetectorTakesANameOrAnAccount()
    {
        // BUILDIN_FUNC(macro_detector) (script.cpp:27543-27560): a string is script_nick2sd, a number script_accid2sd, none
        // the attached player; then pc_macro_detector_process with reporter -1 (Admin.StartMacroDetector)
        var (t, _) = New();
        var (admin, a) = FakeGroup.Create<IAdminApi>();
        t.Game.Handlers["get_Admin"] = _ => admin;
        a.Handlers["StartMacroDetector"] = _ => ApiResult.Success;
        t.Click($$"""{ macro_detector "Tester"; macro_detector {{NpcTestApi.AccountId}}; macro_detector; macro_detector "Nobody"; macro_detector 5; end; }""");
        var calls = a.Calls.Where(c => c.Method == "StartMacroDetector").Select(c => ((CallContext)c.Args[0]!).Subject).ToArray();
        Assert.Equal(new int?[] { NpcTestApi.CharId, NpcTestApi.CharId, NpcTestApi.CharId }, calls.Select(x => (int?)x).ToArray());
    }

    [Fact]
    public void SpecialpopupSendsTheIdToTheAttachedPlayer()
    {
        // BUILDIN_FUNC(specialpopup) (script.cpp:27635-27645): script_rid2sd, then clif_specialpopup(sd, id)
        var (t, f) = New();
        t.Click("""{ specialpopup(4); end; }""");
        var a = Single(f, "SpecialPopup");
        Assert.Equal(NpcTestApi.CharId, ((CallContext)a[0]!).Subject);
        Assert.Equal(4, (int)a[1]!);
    }

    [Fact]
    public void CheckidleAsksForTheAttachedOrNamedPlayer()
    {
        // BUILDIN_FUNC(checkidle) (script.cpp:18812-18820): script_nick2sd, DIFF_TICK(last_tick, sd->idletime), else 0
        var (t, _) = New();
        t.Player.Handlers["IdleSeconds"] = a => (int)a[1]! == NpcTestApi.CharId ? ApiResult<long>.Success(42) : (ApiResult<long>)ResultCode.NotFound;
        t.Click("""{ $@a = checkidle(); $@b = checkidle("Tester"); $@c = checkidle("Nobody"); end; }""");
        Assert.Equal((42L, 42L, 0L), (t.Global("$@a"), t.Global("$@b"), t.Global("$@c")));
    }

    [Fact]
    public void SkillEffectsTakeTheirUnit()
    {
        var (t, f) = New();
        t.Click("""{ skilleffect "AL_HEAL", 10; npcskilleffect 28, 5, 150, 150; skilleffect 28, 1, 777; end; }""");
        var calls = f.Calls.Where(c => c.Method == "SkillEffect").ToList();
        Assert.Equal(3, calls.Count);
        Assert.Equal((0, "AL_HEAL", 10), ((int)calls[0].Args[1]!, (string)calls[0].Args[2]!, (int)calls[0].Args[3]!));
        Assert.Equal(NpcTestApi.CharId, ((CallContext)calls[0].Args[0]!).Subject);
        Assert.Equal((NpcTestApi.NpcId, "28"), ((int)calls[1].Args[1]!, (string)calls[1].Args[2]!));
        Assert.Equal(777, (int)calls[2].Args[1]!);
    }

    [Fact]
    public void ResetsOptionsFaithAndReputation()
    {
        var (t, f) = New();
        t.Click("""
            {
                setoption 0; setoption 0x10, 1; resetlvl 4; resetstatus;
                mercenary_set_faith 1, 5; $@f = mercenary_get_faith(2);
                $@r = get_reputation_points(1); add_reputation_points 1, 30;
                get_reputation_points(9); $@after = 1;
                end;
            }
            """);
        var opts = f.Calls.Where(c => c.Method == "SetOption").ToList();
        Assert.Equal((0, (int?)null), ((int)opts[0].Args[1]!, (int?)opts[0].Args[2]));
        Assert.Equal((0x10, (int?)1), ((int)opts[1].Args[1]!, (int?)opts[1].Args[2]));
        Assert.Equal(4, (int)Single(f, "ResetLevel")[1]!);
        Assert.Single(f.Calls, c => c.Method == "ResetStats");
        Assert.Equal((1, 5), ((int)Single(f, "AddMercenaryFaith")[1]!, (int)Single(f, "AddMercenaryFaith")[2]!));
        Assert.Equal((20L, -20L, 1L), (t.Global("$@f"), t.Global("$@r"), t.Global("$@after")));
        Assert.Equal(30L, (long)Single(f, "AddReputationPoints")[2]!);
        Assert.Contains(t.Errors, e => e.Contains("Unknown reputation type 9"));
    }

    [Fact]
    public void InfoBrokenItemsAndBattleFlag()
    {
        var (t, f) = New();
        t.Click("""
            {
                $@t = getunittype(5); $@t2 = getunittype(6);
                $@n$ = rid2name(5); $@n2$ = rid2name(6);
                $@m$ = getsavepoint(0); $@x = getsavepoint(1);
                $@b = getbrokenid(1); repair 1; repairall;
                $@slots = getitemslots(1201);
                message "Tester", "hi";
                setbattleflag "base_exp_rate", 200;
                $@k = countitem2(1201, 1, 4, 0, 0, 0, 0, 0);
                end;
            }
            """);
        Assert.Equal((2L, -1L), (t.Global("$@t"), t.Global("$@t2")));
        Assert.Equal(("Poring", "(null)"), (t.GlobalStr("$@n$"), t.GlobalStr("$@n2$")));
        Assert.Equal(("izlude", 128L), (t.GlobalStr("$@m$"), t.Global("$@x")));
        Assert.Equal((1201L, 3L), (t.Global("$@b"), t.Global("$@slots")));
        Assert.Single(f.Calls, c => c.Method == "Repair");
        Assert.Single(f.Calls, c => c.Method == "RepairAll");
        Assert.Equal(("Tester", "hi"), ((string)Single(f, "DisplayMessage")[1]!, (string)Single(f, "DisplayMessage")[2]!));
        Assert.Equal(("base_exp_rate", "200"), ((string)Single(f, "SetBattleFlag")[1]!, (string)Single(f, "SetBattleFlag")[2]!));
        Assert.Equal(1L, t.Global("$@k"));
    }

    [Fact]
    public void CountinarrayAndGetfreecell()
    {
        var (t, f) = New();
        t.Click("""
            {
                setarray $@a, 1, 2, 3, 2; setarray $@b, 2, 5;
                $@c = countinarray($@a[0], $@b[0]);
                setarray $@s$, "x", "y"; setarray $@t$, "y", "y";
                $@c2 = countinarray($@s$[0], $@t$[0]);
                $@c3 = countinarray($@a[2], $@b[0]);
                getfreecell "prontera", $@fx, $@fy, 150, 150, 5, 5, 1;
                end;
            }
            """);
        Assert.Equal((2L, 2L, 1L), (t.Global("$@c"), t.Global("$@c2"), t.Global("$@c3")));
        Assert.Equal((33L, 44L), (t.Global("$@fx"), t.Global("$@fy")));
        var a = Single(f, "FreeCell");
        Assert.Equal(("prontera", 150, 150, 5, 5, 1), ((string)a[1]!, (int)a[2]!, (int)a[3]!, (int)a[4]!, (int)a[5]!, (int)a[6]!));
    }

    [Fact]
    public void BonusScriptProduceAtcommandAndDelitem2()
    {
        var (t, f) = New();
        t.Click("""
            {
                bonus_script "{ bonus bNoGemStone; }", 2147483, 1544;
                bonus_script "", 10;
                produce 1;
                atcommand "@changedress";
                delitem2 1201, 1, 1, 4, 0, 0, 0, 0, 0;
                end;
            }
            """);
        var b = Single(f, "AddBonusScript");
        Assert.Equal(("{ bonus bNoGemStone; }", 1544), ((string)b[1]!, (int)b[3]!));
        Assert.Equal(unchecked((uint)(1000 * 2147483)), (long)b[2]!); // the int overflow of script.cpp:23876
        Assert.Contains(t.Errors, e => e.Contains("buildin_bonus_script: Invalid!"));
        Assert.Equal(1, (int)Single(f, "OpenProduceList")[1]!);
        Assert.Equal("@changedress", (string)Single(f, "RunAtCommand")[1]!);
        Assert.Equal(1, (int)Single(f, "DeleteItemExact")[2]!);
    }

    [Fact]
    public void BindatcmdRunsTheEventWithItsParameters()
    {
        var t = new NpcTestApi();
        t.Game.Handlers["get_Events"] = _ => new FakeEvents();
        t.Scheduler.Timed = true;
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "cmd_npc", "cmd_npc", ScriptTestEnv.Compile("""
            {
                end;
            OnInit:
                bindatcmd "scstart", "cmd_npc::OnCmd", 99, 99;
                end;
            OnCmd:
                $@n = .@atcmd_numparameters;
                $@c$ = .@atcmd_command$;
                $@p$ = .@atcmd_parameters$[1];
                end;
            }
            """, ParseOptions.UseLabelDb)));
        t.Runtime.Start();
        t.Scheduler.Advance(0);
        Assert.False(t.Runtime.AtCommand(NpcTestApi.CharId, 0, "@scstart 1 2")); // group level below 99
        Assert.False(t.Runtime.AtCommand(NpcTestApi.CharId, 99, "@other 1"));
        Assert.True(t.Runtime.AtCommand(NpcTestApi.CharId, 99, "@scstart  10   2000 "));
        t.Scheduler.Advance(0);
        Assert.Equal(2L, t.Global("$@n"));
        Assert.Equal(("@scstart", "2000"), (t.GlobalStr("$@c$"), t.GlobalStr("$@p$")));
        Assert.True(t.Runtime.UnbindAtCommand("scstart"));
        Assert.False(t.Runtime.AtCommand(NpcTestApi.CharId, 99, "@scstart 1"));
    }

    [Fact]
    public void BindingsKeepTheirOrderForCommands()
    {
        // atcmd_binding[] (script.cpp:23025-23083): a new command goes last, a rebind keeps its place, unbind compacts;
        // @commands lists them in this order (atcommand.cpp:10075-10103, gm49)
        var t = new NpcTestApi();
        t.Runtime.BindAtCommand("zeta", "n::OnA", 0, 100);
        t.Runtime.BindAtCommand("alpha", "n::OnB", 10, 20);
        t.Runtime.BindAtCommand("mid", "n::OnC", 0, 0);
        t.Runtime.BindAtCommand("zeta", "n::OnD", 5, 6);
        Assert.Equal([("zeta", 5, 6), ("alpha", 10, 20), ("mid", 0, 0)], t.Runtime.AtCommandBindings());
        Assert.True(t.Runtime.UnbindAtCommand("alpha"));
        t.Runtime.BindAtCommand("alpha", "n::OnB", 1, 1);
        Assert.Equal(["zeta", "mid", "alpha"], t.Runtime.AtCommandBindings().Select(b => b.Command));
    }

    [Fact]
    public void AddridRunsTheRestOfTheScriptForOnlinePlayers()
    {
        var t = new NpcTestApi();
        t.Game.Handlers["get_Events"] = _ => new FakeEvents();
        t.Scheduler.Timed = true;
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "rid_npc", "rid_npc", ScriptTestEnv.Compile("""
            {
                end;
            OnInit:
                addrid(0);
                if (!playerattached()) end;
                $@ran = $@ran + 1;
                end;
            }
            """, ParseOptions.UseLabelDb)));
        t.Runtime.Start();
        t.Scheduler.Advance(0);
        Assert.Equal(1L, t.Global("$@ran")); // the online player ran the rest; the NPC's own run ended at addrid
    }

    [Fact]
    public void StringCommands()
    {
        var (t, _) = New();
        t.Click("""
            {
                $@a = charisalpha("a1", 0); $@b = charisalpha("a1", 1); $@c = charisalpha("a1", 5);
                $@u = charisupper("aB", 1); $@l = charislower("aB", 1);
                $@p = strpos("aefhilmnorsx", "h"); $@p2 = strpos("abcabc", "bc", 2); $@p3 = strpos("abc", "");
                $@m = preg_match("(euler|hour(?!i)|heir|honest|hono)", "hour"); $@m2 = preg_match("^[^aeiouy]", "apple");
                $@m3 = preg_match("^(a)(b)?", "ac"); $@m4 = preg_match("(", "x");
                end;
            }
            """);
        Assert.Equal((1L, 0L, 0L, 1L, 0L), (t.Global("$@a"), t.Global("$@b"), t.Global("$@c"), t.Global("$@u"), t.Global("$@l")));
        Assert.Equal((3L, 4L, -1L), (t.Global("$@p"), t.Global("$@p2"), t.Global("$@p3")));
        Assert.Equal((2L, 0L, 2L, 0L), (t.Global("$@m"), t.Global("$@m2"), t.Global("$@m3"), t.Global("$@m4")));
    }

    [Fact]
    public void StatCommandsAndShowscript()
    {
        var (t, f) = New();
        t.Click("""
            {
                statusup bStr; statusup2 bAgi, 3; traitstatusup2 bPow, 2; traitstatusup bStr;
                $@n = needed_status_point(bStr, 4); $@t = needed_trait_point(bPow, 1);
                needed_trait_point(bStr, 1);
                showscript "Hi"; showscript "There", 77, 24;
                bonus_script_clear 1; recalculatestat;
                end;
            }
            """);
        var ups = f.Calls.Where(c => c.Method == "StatusUp").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!, (bool)c.Args[3]!)).ToList();
        Assert.Equal([(13, 1, true), (14, 3, false), (219, 2, false)], ups);
        Assert.Contains(t.Errors, e => e.Contains("buildin_traitstatusup: Unknown trait type 13"));
        Assert.Contains(t.Errors, e => e.Contains("buildin_needed_trait_point: Unknown trait type 13"));
        Assert.Equal((8L, 2L), (t.Global("$@n"), t.Global("$@t")));
        var shows = f.Calls.Where(c => c.Method == "ShowScript").ToList();
        Assert.Equal((NpcTestApi.AccountId, 2), ((int)shows[0].Args[1]!, (int)shows[0].Args[3]!));
        Assert.Equal((77, 24), ((int)shows[1].Args[1]!, (int)shows[1].Args[3]!));
        Assert.True((bool)Single(f, "ClearBonusScripts")[1]!);
        Single(f, "RecalculateStatus");
    }

    [Fact]
    public void CharCommandFormOfBindatcmd()
    {
        Assert.Equal((3, "#cmd", "Some Name", "1 2"), NpcRuntime.ParseCharCommand("#cmd \"Some Name\" 1 2"));
        Assert.Equal((2, "#cmd", "Tester", ""), NpcRuntime.ParseCharCommand("#cmd Tester"));
        Assert.Equal(1, NpcRuntime.ParseCharCommand("#cmd").N);
        var t = new NpcTestApi();
        t.Game.Handlers["get_Events"] = _ => new FakeEvents();
        var (unit, uf) = FakeGroup.Create<IUnitApi>();
        uf.Handlers["DisplayMessage"] = _ => ApiResult.Success;
        t.Game.Handlers["get_Unit"] = _ => unit;
        t.Scheduler.Timed = true;
        t.Runtime.Register(new NpcScriptEntry(NpcTestApi.NpcId, "cmd_npc", "cmd_npc", ScriptTestEnv.Compile("""
            {
                end;
            OnInit:
                bindatcmd "warpto", "cmd_npc::OnCmd", 10, 50;
                end;
            OnCmd:
                $@c$ = .@atcmd_command$;
                $@p$ = .@atcmd_parameters$[0];
                end;
            }
            """, ParseOptions.UseLabelDb)));
        t.Runtime.Start();
        t.Scheduler.Advance(0);
        Assert.False(t.Runtime.AtCommand(NpcTestApi.CharId, 20, "#warpto Tester prontera")); // level2 50
        Assert.True(t.Runtime.AtCommand(NpcTestApi.CharId, 60, "#warpto Nobody prontera"));
        Assert.Contains(uf.Calls, c => c.Method == "DisplayMessage" && ((string)c.Args[2]!).Contains("Player not found"));
        Assert.True(t.Runtime.AtCommand(NpcTestApi.CharId, 60, "#warpto Tester prontera"));
        t.Scheduler.Advance(0);
        Assert.Equal(("#warpto", "prontera"), (t.GlobalStr("$@c$"), t.GlobalStr("$@p$")));
    }

    [Fact]
    public void NpcScriptsReadSkillLevelsAndWornItems()
    {
        var (t, f) = New();
        f.Handlers["CheckSkill"] = a => ApiResult<int>.Success((string)a[1]! is "NV_BASIC" or "1" ? 9 : 0);
        var (market, mf) = FakeGroup.Create<IMarketApi>();
        mf.Handlers["GetEquip"] = a => (int)a[1]! == 9
            ? ApiResult<EquipSlotInfo>.Success(new EquipSlotInfo(1201, "Knife", 4, true))
            : (ApiResult<EquipSlotInfo>)ResultCode.NotFound;
        t.Game.Handlers["get_Market"] = _ => market;
        t.Click("""{ $@b = getskilllv("NV_BASIC"); $@b2 = getskilllv(1); $@h = getskilllv("SM_BASH"); $@w = getequipid(EQI_HAND_R); $@n = getequipid(EQI_HEAD_TOP); end; }""");
        Assert.Equal((9L, 9L, 0L), (t.Global("$@b"), t.Global("$@b2"), t.Global("$@h")));
        Assert.Equal((1201L, -1L), (t.Global("$@w"), t.Global("$@n")));
    }

    [Fact]
    public void HateffectAndHasHateffect()
    {
        // BUILDIN_FUNC(hateffect) / (has_hateffect) (script.cpp:24753-24826, look59): the attached player is the subject
        // (unit 0), a GID names the unit; the Game API checks the id range
        var (t, f) = New();
        var on = new HashSet<int>();
        f.Handlers["HatEffect"] = a =>
        {
            var e = (int)a[2]!;
            if (e is <= 0 or >= 267) return (ApiResult)ResultCode.InvalidArgument;
            if ((bool)a[3]!) on.Add(e); else on.Remove(e);
            return ApiResult.Success;
        };
        f.Handlers["HasHatEffect"] = a => (int)a[2]! is > 0 and < 267 ? ApiResult<bool>.Success(on.Contains((int)a[2]!)) : (ApiResult<bool>)ResultCode.InvalidArgument;
        t.Click("""
            {
                hateffect HAT_EF_FULL_BLOOMCHERRY_TREE, true;
                $@a = has_hateffect(79); $@b = has_hateffect(80);
                hateffect 79, false; $@c = has_hateffect(79);
                hateffect 5, true, 110000001;
                hateffect 0, true;
                end;
            }
            """);
        var calls = f.Calls.Where(c => c.Method == "HatEffect").Select(c => ((int)c.Args[1]!, (int)c.Args[2]!, (bool)c.Args[3]!)).ToList();
        Assert.Equal([(0, 79, true), (0, 79, false), (110000001, 5, true), (0, 0, true)], calls);
        Assert.Equal((1L, 0L, 0L), (t.Global("$@a"), t.Global("$@b"), t.Global("$@c")));
        Assert.Contains(t.Errors, e => e.Contains("buildin_hateffect: unsupported hat effect id 0"));
    }
}
