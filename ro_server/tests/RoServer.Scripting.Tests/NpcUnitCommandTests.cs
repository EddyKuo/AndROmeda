// The NPC and unit commands of Scripting/Commands/Setnpcdisplay.cs, Npcshopupdate.cs and Jobname.cs over fake Game API
// groups (CommandEnv): which operation each calls with which arguments, what it pushes and what it logs. Expected values
// follow rathena src/map/script.cpp (commit 1c33058); BUILDIN_FUNC lines next to each test.
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class NpcUnitCommandTests
{
    private const int Shop = 9001;

    private static CommandEnv New() => new CommandEnv().On("Npc", "Find", a => (string)a[1]! is "shop" or "walker"
        ? ApiResult<int>.Success(Shop) : (ApiResult<int>)ResultCode.NotFound);

    [Fact]
    public void SetnpcdisplayTakesANameOrASprite()
    {
        var e = New().Ok("Unit", "NpcDisplay");
        e.Click("""
            {
                $@a = setnpcdisplay("shop", "Seller");
                $@b = setnpcdisplay("shop", 700);
                $@c = setnpcdisplay("shop", "Seller", 701);
                $@d = setnpcdisplay("shop", "Seller", 701, 2);
                $@e = setnpcdisplay("nobody", "x");
                end;
            }
            """);
        // script.cpp:17869-17907: 0 done, 1 the NPC does not exist; JT_FAKENPC and size -1 keep what the NPC has
        Assert.Equal((0L, 0L, 0L, 0L, 1L), (e.Num("$@a"), e.Num("$@b"), e.Num("$@c"), e.Num("$@d"), e.Num("$@e")));
        var calls = e.Calls("Unit", "NpcDisplay");
        Assert.Equal((Shop, "Seller", -1, -1), ((int)calls[0][1]!, (string?)calls[0][2], (int)calls[0][3]!, (int)calls[0][4]!));
        Assert.Null(calls[1][2]);
        Assert.Equal(2, (int)calls[3][4]!);
    }

    [Fact]
    public void NpcspeedWalktoAndStop()
    {
        var e = New()
            .On("Unit", "NpcSpeed", a => (int)a[2]! is >= 20 and <= 1000 ? ApiResult.Success : (ApiResult)ResultCode.InvalidArgument)
            .On("Unit", "NpcWalkTo", a => (int)a[2]! switch { < 0 => (ApiResult)ResultCode.InvalidArgument, 0 => ResultCode.NotFound, _ => ApiResult.Success })
            .Ok("Unit", "NpcStop");
        e.Click("""
            {
                npcspeed 200;
                npcspeed 300, "shop";
                npcspeed 5;
                npcwalkto 10, 20, "walker";
                npcwalkto -1, 20;
                npcwalkto 0, 20;
                npcstop;
                npcstop "shop", 0x1F;
                npcstop "shop", 99;
                npcspeed 200, "nobody";
                end;
            }
            """);
        var speeds = e.Calls("Unit", "NpcSpeed");
        Assert.Equal([(NpcTestApi.NpcId, 200), (Shop, 300), (NpcTestApi.NpcId, 5)], speeds.Select(a => ((int)a[1]!, (int)a[2]!)));
        Assert.Contains(e.Errors, m => m.Contains("buildin_npcspeed: invalid speed 5 (min: 20, max: 1000).")); // script.cpp:16260-16287
        Assert.Contains(e.Errors, m => m.Contains("buildin_npcwalkto: coordinates -1/20 are out of bounds.")); // 16293-16331
        Assert.Contains(e.Errors, m => m.Contains("buildin_npcwalkto: NPC is not on a map."));
        Assert.Equal([-1, 0x1F], e.Calls("Unit", "NpcStop").Select(a => (int)a[2]!)); // 16337-16370: no flag keeps force_walk
        Assert.Contains(e.Errors, m => m.Contains("buildin_npcstop: invalid flag 99."));
        Assert.Contains(e.Errors, m => m.Contains("buildin_npcspeed: nobody is a non-existing NPC."));
    }

    [Fact]
    public void UnitwalkAndUnitwalkto()
    {
        var e = New().On("Unit", "Walk", a => (int)a[1]! switch
        {
            1 => ApiResult<bool>.Success(true),
            2 => (ApiResult<bool>)ResultCode.Unavailable,
            _ => (ApiResult<bool>)ResultCode.NotFound,
        });
        e.Click("""
            {
                $@a = unitwalk(1, 50, 60, "test_npc::OnDone");
                $@b = unitwalk(2, 50, 60);
                $@c = unitwalk(3, 50, 60);
                $@d = unitwalkto(1, 5000);
                $@e = unitwalkto(3, 5000);
                end;
            OnDone:
                end;
            }
            """);
        // script.cpp:19996-20063: 1 walking; 0 when already forced to walk or the target is bad
        Assert.Equal((1L, 0L, 0L, 1L, 0L), (e.Num("$@a"), e.Num("$@b"), e.Num("$@c"), e.Num("$@d"), e.Num("$@e")));
        var calls = e.Calls("Unit", "Walk");
        Assert.Equal((50, 60, 0, "test_npc::OnDone"), ((int)calls[0][2]!, (int)calls[0][3]!, (int)calls[0][4]!, (string?)calls[0][5]));
        Assert.Equal(5000, (int)calls[3][4]!);
        Assert.Contains(e.Errors, m => m.Contains("Unit has already been forced to walk"));
        Assert.Contains(e.Errors, m => m.Contains("buildin_unitwalk: Bad target destination."));
    }

    [Fact]
    public void UnitexistsAndGetmercinfo()
    {
        var merc = new MercenaryInfo(7000, 6017, 6017, "Archer", 5, 100, 100, 10, 10, 3, 60_000, 12, 4, null);
        var e = New()
            .On("Unit", "GetData", a => (int)a[1]! == 7000 ? ApiResult<UnitData>.Success(new UnitData(UnitKind.Mercenary, [])) : (ApiResult<UnitData>)ResultCode.NotFound)
            .On("Mercenary", "Get", ApiResult<MercenaryInfo>.Success(merc));
        e.Click("""
            {
                $@x = unitexists(7000); $@y = unitexists(1);
                for (.@i = 0; .@i <= 8; .@i++) if (.@i != 2) $@m[.@i] = getmercinfo(.@i);
                $@name$ = getmercinfo(2);
                $@bad = getmercinfo(9);
                end;
            }
            """);
        Assert.Equal((1L, 0L), (e.Num("$@x"), e.Num("$@y"))); // script.cpp:19015-19027 map_id2bl
        // script.cpp:16053-16093: id, class, name, faith, calls, kills, life time, level, unit id
        Assert.Equal([6017L, 6017, 0, 12, 4, 3, 60_000, 5, 7000], Enumerable.Range(0, 9).Select(i => e.Num("$@m", (uint)i)));
        Assert.Equal("Archer", e.Str("$@name$"));
        Assert.Contains(e.Errors, m => m.Contains("buildin_getmercinfo: Invalid type 9"));
    }

    [Fact]
    public void GetmercinfoWithoutAMercenary()
    {
        var e = New().On("Mercenary", "Get", (ApiResult<MercenaryInfo>)ResultCode.NotFound);
        e.Click("""{ $@a = getmercinfo(0); $@b$ = getmercinfo(2); $@c = getmercinfo(0, 999); end; }""");
        Assert.Equal((0L, ""), (e.Num("$@a"), e.Str("$@b$")));
        Assert.Contains(e.Errors, m => m.Contains("Player with char id '999' is not found."));
    }

    [Fact]
    public void NpcshopupdateResults()
    {
        var e = New().On("Unit", "ShopUpdate", a => (int)a[2]! switch
        {
            501 => ApiResult.Success,
            502 => (ApiResult)ResultCode.Unavailable,
            _ => (ApiResult)ResultCode.InvalidArgument,
        });
        e.Click("""
            {
                $@a = npcshopupdate("shop", 501, 100);
                $@b = npcshopupdate("shop", 501, 100, 5);
                $@c = npcshopupdate("shop", 502, 100);
                $@d = npcshopupdate("shop", 9, 100);
                $@e = npcshopupdate("shop", 501, 100, -2);
                end;
            }
            """);
        // script.cpp:24210-24266
        Assert.Equal((1L, 1L, 0L, 0L, 0L), (e.Num("$@a"), e.Num("$@b"), e.Num("$@c"), e.Num("$@d"), e.Num("$@e")));
        Assert.Equal([-1, 5, -1, -1], e.Calls("Unit", "ShopUpdate").Select(a => (int)a[4]!));
        Assert.Contains(e.Errors, m => m.Contains("Attempt to update empty shop from 'shop'."));
        Assert.Contains(e.Errors, m => m.Contains("buildin_npcshopupdate: Item ID 9 does not exist."));
        Assert.Contains(e.Errors, m => m.Contains("Invalid stock amount in marketshop 'shop'."));
    }

    [Fact]
    public void CallshopResults()
    {
        var e = New().On("Unit", "CallShop", a => (string)a[1]! switch
        {
            "shop" => ApiResult<bool>.Success(true),
            "market" => ApiResult<bool>.Success(false),
            "empty" => (ApiResult<bool>)ResultCode.Unavailable,
            _ => (ApiResult<bool>)ResultCode.NotFound,
        });
        e.Click("""
            {
                $@b = callshop("market", 1);
                callshop "empty";
                $@d = callshop("none");
                $@a = callshop("shop");
                end;
            }
            """);
        // script.cpp:18172-18230
        Assert.Equal((1L, 0L, 1L), (e.Num("$@b"), e.Num("$@d"), e.Num("$@a")));
        Assert.Equal(4, e.Calls("Unit", "CallShop").Count);
        Assert.Equal(1, (int)e.Calls("Unit", "CallShop")[0][2]!);
        Assert.Contains(e.Errors, m => m.Contains("buildin_callshop: Shop [none] not found (or NPC is not shop type)"));
    }

    [Fact]
    public void CallshopWithoutAPlayerIsZero()
    {
        var e = New();
        e.Click("""{ detachrid; $@a = 9; $@a = callshop("shop"); end; }""");
        Assert.Equal(0L, e.Num("$@a"));
        Assert.Empty(e.Calls("Unit", "CallShop"));
    }

    [Fact]
    public void UnloadnpcSavepointAndMovenpc()
    {
        var e = New()
            .On("Unit", "UnloadNpc", a => (string)a[1]! switch
            {
                "shop" => ApiResult<IReadOnlyList<int>>.Success([Shop]),
                "test_npc" => (ApiResult<IReadOnlyList<int>>)ResultCode.InvalidArgument,
                _ => (ApiResult<IReadOnlyList<int>>)ResultCode.NotFound,
            })
            .On("Unit", "SavePoint", a => (int)a[2]! > 0 ? ApiResult.Success : (ApiResult)ResultCode.InvalidArgument)
            .On("Unit", "MoveNpc", a => (string)a[1]! == "shop" ? ApiResult.Success : (ApiResult)ResultCode.NotFound);
        e.Click("""
            {
                unloadnpc "shop";
                unloadnpc "test_npc";
                unloadnpc "none";
                savepoint "prontera", 150, 160;
                savepoint "prontera", 150, 160, 3, 4;
                savepoint "prontera", 0, 0;
                movenpc "shop", 10, 11;
                movenpc "shop", 10, 11, 4;
                movenpc "none", 1, 1;
                end;
            }
            """);
        Assert.Contains(e.Errors, m => m.Contains("buildin_unloadnpc: You cannot self-unload NPC 'test_npc'.")); // script.cpp:25658-25690
        Assert.Contains(e.Errors, m => m.Contains("buildin_unloadnpc: npc 'none' was not found."));
        var saves = e.Calls("Unit", "SavePoint"); // script.cpp:10814-10856: range -1 when not given
        Assert.Equal([(150, 160, -1, -1), (150, 160, 3, 4), (0, 0, -1, -1)], saves.Select(a => ((int)a[2]!, (int)a[3]!, (int)a[4]!, (int)a[5]!)));
        Assert.Contains(e.Errors, m => m.Contains("buildin_savepoint: Invalid coordinates 0,0 at map prontera."));
        Assert.Equal([-1, 4, -1], e.Calls("Unit", "MoveNpc").Select(a => (int)a[4]!)); // script.cpp:16146-16164
        Assert.Contains(e.Errors, m => m.Contains("script: movenpc: NPC with ID 'none' was not found!"));
    }

    [Fact]
    public void UnitskilluseidAndPos()
    {
        var e = New()
            .On("Unit", "SkillUseId", a => (string)a[2]! == "9999" ? (ApiResult)ResultCode.InvalidArgument : ApiResult.Success)
            .Ok("Unit", "SkillUsePos")
            .On("Unit", "GetData", a => (int)a[1]! == 5000 ? ApiResult<UnitData>.Success(new UnitData(UnitKind.Monster, []))
                : ApiResult<UnitData>.Success(new UnitData(UnitKind.Player, [])));
        e.Click("""
            {
                unitskilluseid 1, "AL_HEAL", 10;
                unitskilluseid 1, 28, 10, 2, 500, 1;
                unitskilluseid 1, 9999, 1;
                unitskilluseid 1, -5, 1;
                unitskillusepos 1, "MG_FIREWALL", 5, 100, 110;
                unitskillusepos 1, "MG_FIREWALL", 5, 100, 110, 200, 0;
                unitskilluseid 5000, "NPC_EMOTION", 1, 5000, 0, 0, 3;
                unitskilluseid 1, "NPC_EMOTION", 1, 1, 0, 0, 3;
                end;
            }
            """);
        // script.cpp:20250-20330: the target defaults to the unit itself, cancel -1 means skill_get_castcancel
        var ids = e.Calls("Unit", "SkillUseId");
        Assert.Equal(("AL_HEAL", 10, 1, 0, -1), ((string)ids[0][2]!, (int)ids[0][3]!, (int)ids[0][4]!, (int)ids[0][5]!, (int)ids[0][6]!));
        Assert.Equal(("28", 2, 500, 1), ((string)ids[1][2]!, (int)ids[1][4]!, (int)ids[1][5]!, (int)ids[1][6]!));
        Assert.Contains(e.Errors, m => m.Contains("buildin_unitskilluseid: Invalid skill ID 9999."));
        Assert.Contains(e.Errors, m => m.Contains("buildin_unitskilluseid: Invalid skill ID -5."));
        var pos = e.Calls("Unit", "SkillUsePos");
        Assert.Equal([(100, 110, 0, -1), (100, 110, 200, 0)], pos.Select(a => ((int)a[4]!, (int)a[5]!, (int)a[6]!, (int)a[7]!)));
        Assert.Equal(4, ids.Count); // the monster's emotion ran, the player's was refused
        Assert.Contains(e.Errors, m => m.Contains("Msg can only be used for monster."));
    }

    [Fact]
    public void NpcshopdelitemPassesEveryId()
    {
        var e = New().On("Unit", "ShopDelete", a => (string)a[1]! == "shop" ? ApiResult.Success : (ApiResult)ResultCode.NotFound);
        e.Click("""{ $@a = npcshopdelitem("shop", 501, 502, 503); $@b = npcshopdelitem("none", 501); end; }""");
        Assert.Equal((1L, 0L), (e.Num("$@a"), e.Num("$@b"))); // script.cpp:18392-18440
        Assert.Equal([501, 502, 503], (IReadOnlyList<int>)e.Calls("Unit", "ShopDelete")[0][2]!);
    }

    [Fact]
    public void JobnameRoclassAndReadbook()
    {
        var e = New()
            .On("Unit", "JobName", a => (int)a[1]! == 7 ? ApiResult<TextBytes>.Success(TextBytes.From("Knight")) : (ApiResult<TextBytes>)ResultCode.NotFound)
            .On("Unit", "JobOfMapId", a => (long)a[1]! == 0x105 ? ApiResult<int>.Success((int)a[2]! == 0 ? 4008 : 7) : (ApiResult<int>)ResultCode.NotFound)
            .Ok("Unit", "ReadBook");
        e.Click("""
            {
                $@k$ = jobname(7); $@u$ = jobname(12345);
                $@m = roclass(0x105, 1); $@f = roclass(0x105, 0); $@p = roclass(0x105); $@x = roclass(1);
                readbook 1, 2;
                detachrid;
                $@n = roclass(0x105);
                end;
            }
            """);
        Assert.Equal(("Knight", ""), (e.Str("$@k$"), e.Str("$@u$"))); // script.cpp:6123-6128
        // script.cpp:12853-12870: the attached player's sex, else male
        Assert.Equal((7L, 4008L, 7L, -1L, 7L), (e.Num("$@m"), e.Num("$@f"), e.Num("$@p"), e.Num("$@x"), e.Num("$@n")));
        Assert.Equal([1, 0, -1, -1, 1], e.Calls("Unit", "JobOfMapId").Select(a => (int)a[2]!));
        Assert.Equal((1, 2), ((int)e.Single("Unit", "ReadBook")[1]!, (int)e.Single("Unit", "ReadBook")[2]!));
    }

    [Fact]
    public void OpenQuestUiUnitstopwalkAndGetexp2()
    {
        var e = New()
            .On("Unit", "OpenQuestUi", a => ApiResult<bool>.Success((int)a[1]! != 7))
            .On("Unit", "StopWalk", a => (int)a[1]! switch { 1 => ApiResult<bool>.Success(true), 2 => ApiResult<bool>.Success(false), _ => (ApiResult<bool>)ResultCode.NotFound })
            .Ok("Unit", "ChangeExp");
        e.Click("""
            {
                open_quest_ui;
                open_quest_ui 7;
                unitstopwalk 1;
                unitstopwalk 2;
                unitstopwalk 2, 8;
                unitstopwalk 3;
                getexp2 100, -50;
                getexp2 0, 0;
                end;
            }
            """);
        Assert.Contains(e.Errors, m => m.Contains($"Character {NpcTestApi.CharId} doesn't have quest 7.")); // script.cpp:27055-27078
        Assert.Equal([0, 0, 8, 0], e.Calls("Unit", "StopWalk").Select(a => (int)a[2]!));
        Assert.Single(e.Errors, m => m.Contains("Unable to find unit or unit is not walking.")); // USW_FORCE_STOP is quiet (20183-20206)
        var exp = e.Single("Unit", "ChangeExp"); // script.cpp:24713-24736
        Assert.Equal((100L, -50L), ((long)exp[1]!, (long)exp[2]!));
        Assert.Contains(e.Errors, m => m.Contains("buildin_getexp2: Called with base and job exp 0."));
    }

    [Fact]
    public void ConvertpcinfoByNameAccountOrChar()
    {
        var e = New();
        e.Click("""
            {
                $@a = convertpcinfo("Tester", CPC_ACCOUNT);
                $@b = convertpcinfo(getcharid(3), CPC_CHAR);
                $@c$ = convertpcinfo(getcharid(0), CPC_NAME);
                $@d = convertpcinfo("Nobody", CPC_CHAR);
                $@e$ = convertpcinfo(1, CPC_NAME);
                end;
            }
            """);
        // script.cpp:26690-26735: map_nick2sd, else map_id2sd (account) then map_charid2sd
        Assert.Equal((NpcTestApi.AccountId, NpcTestApi.CharId, "Tester", 0L, ""),
            (e.Num("$@a"), e.Num("$@b"), e.Str("$@c$"), e.Num("$@d"), e.Str("$@e$")));
        var e2 = New();
        e2.Click("""{ $@x = convertpcinfo("Tester", 5); end; }""");
        Assert.Contains(e2.Errors, m => m.Contains("buildin_convertpcinfo: Unknown type 5."));
    }
}
