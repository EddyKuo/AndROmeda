// The unit and item lookups of Scripting/Commands/Gethominfo.cs, Rid2name.cs, Isequipped.cs, Getinventorylist.cs and
// Bindatcmd.cs over fake Game API groups (CommandEnv). Expected values follow rathena src/map/script.cpp (commit
// 1c33058); the BUILDIN_FUNC line ranges are in each file's header and next to the tests.
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class UnitInfoCommandTests
{
    private static HomunculusInfo Hom(bool renamed) => new(4321, 77, 6001, "Lif", 12, 100, 200, 25000, 60, 50, 80, 10, 20,
        HomunculusState.Rest, true, renamed, null);

    [Fact]
    public void GethominfoReadsEveryField()
    {
        // script.cpp:15998-16026: 0 id, 1 class, 2 name, 3 intimacy, 4 hunger, 5 rename flag, 6 level, 7 unit id
        var e = new CommandEnv().On("Homunculus", "Get", ApiResult<HomunculusInfo>.Success(Hom(true)));
        e.Click("""
            {
                for (.@i = 0; .@i <= 8; .@i++) $@h[.@i] = (.@i == 2) ? 0 : gethominfo(.@i);
                $@name$ = gethominfo(2);
                $@cid = gethominfo(0, getcharid(0));
                end;
            }
            """);
        Assert.Equal([77L, 6001, 0, 25000, 60, 1, 12, 4321, 0], Enumerable.Range(0, 9).Select(i => e.Num("$@h", (uint)i)));
        Assert.Equal(("Lif", 77L), (e.Str("$@name$"), e.Num("$@cid")));
    }

    [Fact]
    public void GethominfoWithoutAHomunculusIsZeroOrNull()
    {
        var e = new CommandEnv().On("Homunculus", "Get", (ApiResult<HomunculusInfo>)ResultCode.NotFound);
        e.Click("""{ $@a = gethominfo(0); $@b$ = gethominfo(2); $@c = gethominfo(5); end; }""");
        Assert.Equal((0L, "null", 0L), (e.Num("$@a"), e.Str("$@b$"), e.Num("$@c"))); // script.cpp:16006-16012
    }

    [Fact]
    public void GethominfoForAnUnknownCharacterIsAnError()
    {
        var e = new CommandEnv();
        e.Click("""{ $@a = 5; $@a = gethominfo(0, 999); end; }""");
        Assert.Contains(e.Errors, m => m.Contains("Player with char id '999' is not found."));
    }

    [Fact]
    public void HomunculusCallMorphAndMutate()
    {
        var e = new CommandEnv().On("Homunculus", "Get", ApiResult<HomunculusInfo>.Success(Hom(false)))
            .On("Unit", "MorphEmbryo", ApiResult<bool>.Success(true)).On("Unit", "MutateHomunculus", ApiResult<bool>.Success(false));
        e.Click("""{ $@call = checkhomcall(); $@morph = morphembryo(); $@mut = hommutate(); $@mut2 = hommutate(6050); end; }""");
        // script.cpp:12816-12832 (hd->homunculus.vaporize), 12760-12793, 12721-12754
        Assert.Equal((1L, 1L, 0L, 0L), (e.Num("$@call"), e.Num("$@morph"), e.Num("$@mut"), e.Num("$@mut2")));
        Assert.Equal([0, 6050], e.Calls("Unit", "MutateHomunculus").Select(a => (int)a[1]!));
    }

    [Fact]
    public void WithoutAHomunculusCheckhomcallIsMinusOneAndMorphPushesNothing()
    {
        var e = new CommandEnv().On("Homunculus", "Get", (ApiResult<HomunculusInfo>)ResultCode.NotFound);
        e.Click("""{ $@call = checkhomcall(); morphembryo; hommutate; end; }""");
        Assert.Equal(-1L, e.Num("$@call"));
        Assert.Empty(e.Calls("Unit", "MorphEmbryo"));
        Assert.Empty(e.Calls("Unit", "MutateHomunculus"));
    }

    [Fact]
    public void GetfreecellSetsBothVariables()
    {
        var e = new CommandEnv().On("Unit", "FreeCell", a => (string)a[1]! == "prontera"
            ? ApiResult<MapPosition>.Success(new MapPosition("prontera", 150, 160)) : (ApiResult<MapPosition>)ResultCode.NotFound);
        e.Click("""
            {
                getfreecell "prontera", $@x, $@y, 100, 100, 5, 5, 0;
                getfreecell "nowhere", .@x, .@y;
                $@x2 = .@x; $@y2 = .@y;
                getfreecell "prontera", @px, @py;
                $@px = @px; $@py = @py;
                end;
            }
            """);
        Assert.Equal((150L, 160L, 0L, 0L, 150L, 160L), (e.Num("$@x"), e.Num("$@y"), e.Num("$@x2"), e.Num("$@y2"), e.Num("$@px"), e.Num("$@py")));
        var first = e.Calls("Unit", "FreeCell")[0]; // script.cpp:20657-20724: x, y, rangeX, rangeY, flag
        Assert.Equal((100, 100, 5, 5, 0), ((int)first[2]!, (int)first[3]!, (int)first[4]!, (int)first[5]!, (int)first[6]!));
        var defaults = e.Calls("Unit", "FreeCell")[1]; // rangeX/Y -1 and flag 1 when not given
        Assert.Equal((0, 0, -1, -1, 1), ((int)defaults[2]!, (int)defaults[3]!, (int)defaults[4]!, (int)defaults[5]!, (int)defaults[6]!));
    }

    [Theory]
    [InlineData("""getfreecell "prontera", 1, $@y;""", "rX is not a variable.")]
    [InlineData("""getfreecell "prontera", $@x, 1;""", "rY is not a variable.")]
    [InlineData("""getfreecell "prontera", $@x$, $@y;""", "rX is a string, must be an INT.")]
    [InlineData("""getfreecell "prontera", $@x, $@y$;""", "rY is a string, must be an INT.")]
    public void GetfreecellWantsIntegerVariables(string line, string message)
    {
        var e = new CommandEnv();
        e.Click("{ " + line + " end; }");
        Assert.Contains(e.Errors, m => m.Contains(message)); // script.cpp:20665-20690
    }

    [Fact]
    public void GetfreecellWithPlayerVariablesNeedsAPlayer()
    {
        var e = new CommandEnv().On("Unit", "FreeCell", (ApiResult<MapPosition>)ResultCode.NotFound);
        e.Click("""{ detachrid; getfreecell "prontera", @x, $@y; end; }""");
        Assert.Contains(e.Errors, m => m.Contains("variable '@x' for mapX is not a server variable, but no player is attached!"));
    }

    [Fact]
    public void Rid2nameAndGetunittype()
    {
        var e = new CommandEnv().On("Unit", "Identify", a => (int)a[1]! == 5000
            ? ApiResult<UnitIdentity>.Success(new UnitIdentity(0x10, "Poring")) : (ApiResult<UnitIdentity>)ResultCode.NotFound);
        e.Click("""{ $@n$ = rid2name(5000); $@t = getunittype(5000); $@bad$ = rid2name(1); $@badt = getunittype(1); end; }""");
        // script.cpp:18893-18916: "(null)" and an error for an unknown id; 19032-19060: -1
        Assert.Equal(("Poring", 0x10L, "(null)", -1L), (e.Str("$@n$"), e.Num("$@t"), e.Str("$@bad$"), e.Num("$@badt")));
        Assert.Contains(e.Errors, m => m.Contains("buildin_rid2name: invalid RID"));
    }

    [Fact]
    public void GetsavepointAndMessage()
    {
        var e = new CommandEnv().Ok("Unit", "DisplayMessage");
        e.Click("""
            {
                $@m$ = getsavepoint(0); $@x = getsavepoint(1); $@y = getsavepoint(2); $@z = getsavepoint(3);
                $@cid$ = getsavepoint(0, getcharid(0));
                message "Tester", "hello";
                end;
            }
            """);
        // script.cpp:16412-16433 from sd->status.save_point
        Assert.Equal(("izlude", 128L, 114L, 0L, "izlude"), (e.Str("$@m$"), e.Num("$@x"), e.Num("$@y"), e.Num("$@z"), e.Str("$@cid$")));
        Assert.Equal(("Tester", "hello"), ((string)e.Single("Unit", "DisplayMessage")[1]!, (string)e.Single("Unit", "DisplayMessage")[2]!));
    }

    [Fact]
    public void GetitemslotsAndMesitemicon()
    {
        var e = new CommandEnv()
            .On("Unit", "ItemDetail", a => (int)a[1]! == 501 ? ApiResult<ItemDetail>.Success(CommandEnv.Detail(501, "Red_Potion", "Red Potion", slots: 2))
                : (ApiResult<ItemDetail>)ResultCode.NotFound)
            .On("World", "BattleFlag", (ApiResult<int>)ResultCode.NotFound);
        e.Click("""
            {
                $@s = getitemslots(501); $@none = getitemslots(1);
                $@i$ = mesitemicon(501); $@j$ = mesitemicon("Red_Potion", "Potion");
                end;
            }
            """);
        Assert.Equal((2L, -1L), (e.Num("$@s"), e.Num("$@none"))); // script.cpp:14743-14753
        Assert.Equal(("^i[501]", "^i[501]"), (e.Str("$@i$"), e.Str("$@j$"))); // itemdb.cpp:1450-1476
    }

    [Fact]
    public void MesitemiconOffPrintsTheName()
    {
        var e = new CommandEnv()
            .On("Unit", "ItemDetail", a => (int)a[1]! == 501 ? ApiResult<ItemDetail>.Success(CommandEnv.Detail(501, "Red_Potion", "Red Potion"))
                : (ApiResult<ItemDetail>)ResultCode.NotFound)
            .On("World", "BattleFlag", a => (string)a[1]! == "feature.mesitemicon" ? ApiResult<int>.Success(0) : (ApiResult<int>)ResultCode.NotFound);
        e.Click("""{ $@a$ = mesitemicon(501); $@b$ = mesitemicon(501, "Potion"); $@c$ = mesitemicon(9); end; }""");
        Assert.Equal(("Red Potion", "Potion", ""), (e.Str("$@a$"), e.Str("$@b$"), e.Str("$@c$")));
        Assert.Contains(e.Errors, m => m.Contains("buildin_mesitemicon: Item ID 9 does not exist."));
    }

    [Fact]
    public void BrokenItemsAndRepair()
    {
        var e = new CommandEnv().On("Unit", "BrokenItem", a => (int)a[1]! == 1 ? ApiResult<int>.Success(1201) : (ApiResult<int>)ResultCode.NotFound)
            .Ok("Unit", "Repair").On("Unit", "RepairAll", ApiResult<int>.Success(2));
        e.Click("""{ $@b = getbrokenid(1); $@n = getbrokenid(2); repair 1; repairall; end; }""");
        Assert.Equal((1201L, 0L), (e.Num("$@b"), e.Num("$@n"))); // script.cpp:9422-9446
        Assert.Equal(1, (int)e.Single("Unit", "Repair")[1]!);
        Assert.Single(e.Calls("Unit", "RepairAll"));
    }

    [Fact]
    public void SetbattleflagReportsUnknownFlags()
    {
        var e = new CommandEnv().On("Unit", "SetBattleFlag", a => (string)a[1]! == "base_exp_rate" ? ApiResult.Success : (ApiResult)ResultCode.NotFound);
        e.Click("""{ setbattleflag "base_exp_rate", 200, 1; setbattleflag "nonsense", 1; end; }""");
        var calls = e.Calls("Unit", "SetBattleFlag");
        Assert.Equal(("200", true), ((string)calls[0][2]!, (bool)calls[0][3]!)); // the value as a string (battle_set_value)
        Assert.False((bool)calls[1][3]!);
        Assert.Contains(e.Errors, m => m.Contains("battle_config flag 'base_exp_rate' is now set to '200'."));
        Assert.Contains(e.Errors, m => m.Contains("unknown battle_config flag 'nonsense'")); // script.cpp:17011-17047
    }

    [Fact]
    public void IsequippedPassesTheIdsUpToTheFirstZero()
    {
        var e = new CommandEnv().On("Unit", "IsEquipped", a => ApiResult<int>.Success(((IReadOnlyList<int>)a[1]!).Count));
        e.Click("""{ $@a = isequipped(4001, 4002, 4003); $@b = isequipped(4001, 0, 4003); end; }""");
        // script.cpp:16777-16852: FETCH (i+2, id) else id = 0, stopping at the first 0
        Assert.Equal((3L, 2L), (e.Num("$@a"), e.Num("$@b")));
        Assert.Equal([4001, 0], (IReadOnlyList<int>)e.Calls("Unit", "IsEquipped")[1][1]!);
    }

    [Fact]
    public void IsequippedWithoutAPlayerIsZero()
    {
        var e = new CommandEnv();
        e.Click("""{ detachrid; $@a = 9; $@a = isequipped(4001); end; }""");
        Assert.Equal(0L, e.Num("$@a"));
    }

    [Fact]
    public void GetequipcardidAsksTheUnitGroup()
    {
        var e = new CommandEnv().On("Unit", "EquipCard", a => (int)a[2]! == 0 ? ApiResult<int>.Success(4001) : (ApiResult<int>)ResultCode.NotFound);
        e.Click("""{ $@a = getequipcardid(EQI_HAND_R, 0); $@b = getequipcardid(EQI_HAND_R, 1); end; }""");
        Assert.Equal((4001L, 0L), (e.Num("$@a"), e.Num("$@b")));
    }

    [Fact]
    public void GetiteminfoReadsEveryType()
    {
        var weapon = new ItemDetail(1201, "Knife", "Knife", 50, 25, 5, 0, 2, 2, 400, 17, 0, 1, 3, 1, 1, 1, 99, 1, 0, 1, 0);
        var armor = new ItemDetail(2301, "Cotton_Shirt", "Cotton Shirt", 10, 5, 4, 0, 2, 16, 100, 0, 10, 0, 1, 7, 0, 1, 0, 0, 1, 0, 3);
        var e = new CommandEnv().On("Unit", "ItemDetail", a => (int)a[1]! switch
        {
            1201 => ApiResult<ItemDetail>.Success(weapon),
            2301 => ApiResult<ItemDetail>.Success(armor),
            _ => (ApiResult<ItemDetail>)ResultCode.NotFound,
        });
        e.T.Inventory.Handlers["FindItem"] = a => (string)a[1]! switch
        {
            "1201" or "Knife" => ApiResult<int>.Success(1201),
            "2301" => ApiResult<int>.Success(2301),
            _ => (ApiResult<int>)ResultCode.NotFound,
        };
        e.Click("""
            {
                for (.@i = 0; .@i <= 21; .@i++) if (.@i != 18) $@w[.@i] = getiteminfo(1201, .@i);
                for (.@i = 0; .@i <= 21; .@i++) if (.@i != 18) $@a[.@i] = getiteminfo(2301, .@i);
                $@aegis$ = getiteminfo("Knife", ITEMINFO_AEGISNAME);
                $@none = getiteminfo(1, 0);
                $@none$ = getiteminfo(1, ITEMINFO_AEGISNAME);
                end;
            }
            """);
        // ITEMINFO_* (script.hpp:2238-2258): 11 is the weapon type for weapons and ammo, else the view; 13 the weapon level
        // of weapons only; 19 the armor level of armors only
        Assert.Equal([50L, 25, 5, 0, 2, 2, 400, 17, 0, 1, 3, 1, 1, 1, 1, 99, 0, 1201, 0, 0, 1, -1],
            Enumerable.Range(0, 22).Select(i => e.Num("$@w", (uint)i)));
        Assert.Equal([10L, 5, 4, 0, 2, 16, 100, 0, 10, 0, 1, 7, 1, 0, 0, 0, 3, 2301, 0, 1, 0, -1],
            Enumerable.Range(0, 22).Select(i => e.Num("$@a", (uint)i)));
        Assert.Equal(("Knife", -1L, ""), (e.Str("$@aegis$"), e.Num("$@none"), e.Str("$@none$")));
    }

    [Fact]
    public void MesitemlinkFollowsTheFeatureFlags()
    {
        var flags = new Dictionary<string, int>();
        var e = new CommandEnv()
            .On("Unit", "ItemDetail", a => (int)a[1]! == 501 ? ApiResult<ItemDetail>.Success(CommandEnv.Detail(501, "Red_Potion", "Red Potion"))
                : (ApiResult<ItemDetail>)ResultCode.NotFound)
            .On("World", "BattleFlag", a => flags.TryGetValue((string)a[1]!, out var v) ? ApiResult<int>.Success(v) : (ApiResult<int>)ResultCode.NotFound);
        e.Click("""{ $@a$ = mesitemlink(501); $@b$ = mesitemlink(501, false); $@c$ = mesitemlink(501, true, "Potion"); end; }""");
        // itemdb.cpp create_item_link_for_mes, PACKETVER >= 20151104: <ITEM>[name]<INFO>id</INFO></ITEM>
        Assert.Equal("<ITEM>[Red Potion]<INFO>501</INFO></ITEM>", e.Str("$@a$"));
        Assert.Equal("<ITEM>Red Potion<INFO>501</INFO></ITEM>", e.Str("$@b$"));
        Assert.Equal("<ITEM>[Potion]<INFO>501</INFO></ITEM>", e.Str("$@c$"));

        flags["feature.mesitemlink_brackets"] = 1;
        flags["feature.mesitemlink_dbname"] = 1;
        var e2 = new CommandEnv()
            .On("Unit", "ItemDetail", a => (int)a[1]! == 501 ? ApiResult<ItemDetail>.Success(CommandEnv.Detail(501, "Red_Potion", "Red Potion"))
                : (ApiResult<ItemDetail>)ResultCode.NotFound)
            .On("World", "BattleFlag", a => flags.TryGetValue((string)a[1]!, out var v) ? ApiResult<int>.Success(v) : (ApiResult<int>)ResultCode.NotFound);
        e2.Click("""{ $@a$ = mesitemlink(501, false, "Potion"); end; }""");
        Assert.Equal("<ITEM>[Red Potion]<INFO>501</INFO></ITEM>", e2.Str("$@a$")); // brackets forced, the db name kept

        flags["feature.mesitemlink"] = 0;
        var e3 = new CommandEnv()
            .On("Unit", "ItemDetail", a => (int)a[1]! == 501 ? ApiResult<ItemDetail>.Success(CommandEnv.Detail(501, "Red_Potion", "Red Potion"))
                : (ApiResult<ItemDetail>)ResultCode.NotFound)
            .On("World", "BattleFlag", a => flags.TryGetValue((string)a[1]!, out var v) ? ApiResult<int>.Success(v) : (ApiResult<int>)ResultCode.NotFound);
        e3.Click("""{ $@a$ = mesitemlink(501); $@b$ = mesitemlink("Nope"); end; }""");
        Assert.Equal(("Red Potion", ""), (e3.Str("$@a$"), e3.Str("$@b$")));
        Assert.Contains(e3.Errors, m => m.Contains("buildin_mesitemlink: Item \"Nope\" does not exist."));
    }

    [Fact]
    public void GetinventorylistFillsTheArrays()
    {
        var rows = new List<InventoryRow>
        {
            new(0, 1201, 1, 2, 7, true, 1, [4001, 4002], 0, 0, 3, [new RandomOptionValue(10, 20, 1)], true, false),
            new(3, 501, 5, 0, 0, false, 0, [], 1700000000, 2, 0, [], false, true),
        };
        var e = new CommandEnv().On("Unit", "InventoryList", ApiResult<IReadOnlyList<InventoryRow>>.Success(rows));
        e.Click("""{ getinventorylist; end; }""");
        // script.cpp:15029-15070: pc_setreg of every @inventorylist_* element, then @inventorylist_count
        Assert.Equal(2L, e.PlayerNum("@inventorylist_count"));
        Assert.Equal((1201L, 501L), (e.PlayerNum("@inventorylist_id", 0), e.PlayerNum("@inventorylist_id", 1)));
        Assert.Equal((3L, 5L), (e.PlayerNum("@inventorylist_idx", 1), e.PlayerNum("@inventorylist_amount", 1)));
        Assert.Equal((2L, 7L, 1L, 1L), (e.PlayerNum("@inventorylist_equip", 0), e.PlayerNum("@inventorylist_refine", 0),
            e.PlayerNum("@inventorylist_identify", 0), e.PlayerNum("@inventorylist_attribute", 0)));
        Assert.Equal((4001L, 4002L, 0L), (e.PlayerNum("@inventorylist_card1", 0), e.PlayerNum("@inventorylist_card2", 0), e.PlayerNum("@inventorylist_card3", 0)));
        Assert.Equal((1700000000L, 2L, 3L), (e.PlayerNum("@inventorylist_expire", 1), e.PlayerNum("@inventorylist_bound", 1),
            e.PlayerNum("@inventorylist_enchantgrade", 0)));
        Assert.Equal((10L, 20L, 1L, 0L), (e.PlayerNum("@inventorylist_option_id1", 0), e.PlayerNum("@inventorylist_option_value1", 0),
            e.PlayerNum("@inventorylist_option_parameter1", 0), e.PlayerNum("@inventorylist_option_id2", 0)));
        Assert.Equal((1L, 0L, 0L, 1L), (e.PlayerNum("@inventorylist_tradable", 0), e.PlayerNum("@inventorylist_favorite", 0),
            e.PlayerNum("@inventorylist_tradable", 1), e.PlayerNum("@inventorylist_favorite", 1)));
    }

    [Fact]
    public void Countitem2AndDelitem2MatchTheDetails()
    {
        var e = new CommandEnv()
            .On("Unit", "CountItemExact", a => ApiResult<int>.Success((int)a[1]! == 1201 ? 2 : 0))
            .On("Unit", "ItemDetail", a => (int)a[1]! == 1201 ? ApiResult<ItemDetail>.Success(CommandEnv.Detail(1201)) : (ApiResult<ItemDetail>)ResultCode.NotFound)
            .On("Unit", "DeleteItemExact", a => (int)a[2]! <= 2 ? ApiResult.Success : (ApiResult)ResultCode.NotEnoughItems);
        e.T.Inventory.Handlers["FindItem"] = a => (string)a[1]! is "1201" or "Knife" ? ApiResult<int>.Success(1201) : (ApiResult<int>)ResultCode.NotFound;
        e.Click("""
            {
                $@n = countitem2(1201, 1, 7, 0, 4001, 0, 0, 0);
                $@acc = countitem2("Knife", 1, 7, 0, 4001, 0, 0, 0, getcharid(3));
                delitem2 1201, 0, 1, 7, 0, 4001, 0, 0, 0;
                delitem2 1201, 2, 1, 7, 0, 4001, 0, 0, 0;
                $@bad = countitem2(9, 1, 0, 0, 0, 0, 0, 0);
                end;
            }
            """);
        Assert.Equal((2L, 2L, 0L), (e.Num("$@n"), e.Num("$@acc"), e.Num("$@bad")));
        var d = (ItemDetails)e.Single("Unit", "DeleteItemExact")[3]!; // amount 0: nothing to do (script.cpp:8669-8778)
        Assert.Equal(new ItemDetails(1, 7, 0, 4001, 0, 0, 0), d);
        Assert.Contains(e.Errors, m => m.Contains("buildin_countitem2: Invalid item '9'."));
    }

    [Fact]
    public void Delitem2FailsLoudly()
    {
        var e = new CommandEnv()
            .On("Unit", "ItemDetail", ApiResult<ItemDetail>.Success(CommandEnv.Detail(909)))
            .On("Unit", "DeleteItemExact", (ApiResult)ResultCode.NotEnoughItems);
        e.Click("""{ delitem2 909, 9, 1, 0, 0, 0, 0, 0, 0; $@after = 1; end; }""");
        Assert.Contains(e.Errors, m => m.Contains("buildin_delitem2: failed to delete 9 items"));
        Assert.Equal(0L, e.Num("$@after")); // st->state = END
        var e2 = new CommandEnv();
        e2.Click("""{ delitem2 "Nothing", 1, 1, 0, 0, 0, 0, 0, 0; end; }""");
        Assert.Contains(e2.Errors, m => m.Contains("buildin_delitem2: unknown item \"Nothing\"."));
        var e3 = new CommandEnv();
        e3.Click("""{ delitem2 909, 1, 1, 0, 0, 0, 0, 0, 0, 12345; $@after = 1; end; }""");
        Assert.Contains(e3.Errors, m => m.Contains("Player with account id '12345' is not found."));
        Assert.Equal(0L, e3.Num("$@after"));
    }

    [Fact]
    public void CountinarrayCountsMatchesFromTheStartIndexes()
    {
        var e = new CommandEnv();
        e.Click("""
            {
                setarray .@a, 1, 2, 3, 2;
                setarray .@b, 2, 3;
                setarray .@s$, "x", "y", "x";
                setarray .@t$, "x";
                $@n = countinarray(.@a[0], .@b[0]);
                $@m = countinarray(.@a[2], .@b[1]);
                $@s = countinarray(.@s$[0], .@t$[0]);
                $@e = countinarray(.@a[0], .@none[0]);
                end;
            }
            """);
        // script.cpp:6751-6851: every pair of equal elements
        Assert.Equal((3L, 1L, 2L, 0L), (e.Num("$@n"), e.Num("$@m"), e.Num("$@s"), e.Num("$@e")));
    }

    [Theory]
    [InlineData("setarray .@a, 1; setarray .@s$, \"x\"; $@r = countinarray(.@a[0], .@s$[0]);", "You can't compare an int32 array to a string array.")]
    [InlineData("setarray .@a, 1; setarray .@b, 1; $@r = countinarray(.@a[5], .@b[0]);", "The given index of the array is higher than the array size.")]
    [InlineData("$@r = countinarray(1, 2);", "buildin_countinarray: not a variable")]
    public void CountinarrayErrors(string body, string message)
    {
        var e = new CommandEnv();
        e.Click("{ " + body + " end; }");
        Assert.Contains(e.Errors, m => m.Contains(message));
    }

    [Fact]
    public void BindatcmdStripsThePrefixAndCutsTheNames()
    {
        var e = new CommandEnv();
        e.Click("""
            {
                bindatcmd "@hello", "test_npc::OnHello";
                bindatcmd "#bye", "test_npc::OnBye", 10, 20;
                $@u1 = unbindatcmd("@hello");
                $@u2 = unbindatcmd("#hello");
                $@u3 = unbindatcmd("bye");
                end;
            OnHello:
            OnBye:
                end;
            }
            """);
        // script.cpp:23010-23053 (the leading @ or # dropped), 23055-23090 (1 when a binding was removed)
        Assert.Equal((1L, 0L, 1L), (e.Num("$@u1"), e.Num("$@u2"), e.Num("$@u3")));
    }

    [Fact]
    public void AtcommandRunsAsThePlayer()
    {
        var e = new CommandEnv().On("Unit", "RunAtCommand", a => ((string)a[1]!).StartsWith("@go") ? ApiResult.Success : (ApiResult)ResultCode.NotFound);
        e.Click("""{ atcommand "@go 0"; charcommand "#nonsense"; end; }""");
        var calls = e.Calls("Unit", "RunAtCommand");
        Assert.Equal((NpcTestApi.CharId, "@go 0"), (((CallContext)calls[0][0]!).Subject, (string)calls[0][1]!));
        Assert.Contains(e.Errors, m => m.Contains("buildin_atcommand: failed to execute command '#nonsense'")); // script.cpp:15787-15789
    }
}
