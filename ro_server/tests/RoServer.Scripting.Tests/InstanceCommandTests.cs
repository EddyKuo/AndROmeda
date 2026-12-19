// The instance_* script commands (Scripting/Commands/Instance_*.cs) over a fake Instance group.
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

public sealed class InstanceCommandTests
{
    private const int InstanceId = 3;

    private static (NpcTestApi T, FakeGroup Instance) New()
    {
        var t = new NpcTestApi();
        var (instance, f) = FakeGroup.Create<IInstanceApi>();
        t.Game.Handlers["get_Instance"] = _ => instance;
        f.Handlers["OfNpc"] = a => ApiResult<int>.Success((int)a[1]! == NpcTestApi.NpcId ? InstanceId : 0);
        f.Handlers["OfSubject"] = a => ApiResult<int>.Success((InstanceMode)a[1]! == InstanceMode.Party ? InstanceId : 0);
        f.Handlers["MapName"] = a => (string)a[1]! == "1@tst" && (int)a[2]! == InstanceId
            ? ApiResult<string>.Success("0001#000003") : (ApiResult<string>)ResultCode.NotFound;
        f.Handlers["NpcName"] = a => (string)a[1]! == "Guide#tst" ? ApiResult<string>.Success($"dup_{a[2]}_77") : (ApiResult<string>)ResultCode.NotFound;
        f.Handlers["Info"] = a => (string)a[1]! == "Test Dungeon"
            ? ApiResult<InstanceDbInfo>.Success(new InstanceDbInfo(7, "Test Dungeon", 3600, 300, true, "1@tst", 10, 11, ["2@tst", "3@tst"]))
            : (ApiResult<InstanceDbInfo>)ResultCode.NotFound;
        f.Handlers["LiveInfo"] = a => (int)a[1]! == InstanceId
            ? ApiResult<InstanceLiveInfo>.Success(new InstanceLiveInfo(InstanceId, "Test Dungeon", 7, InstanceMode.Party, 31, true, 0, 0,
                [new InstanceMapName("0001#000003", "1@tst"), new InstanceMapName("0002#000003", "2@tst")], 1))
            : (ApiResult<InstanceLiveInfo>)ResultCode.NotFound;
        return (t, f);
    }

    [Fact]
    public void CreateWithoutOwnerUsesTheAttachedPlayer()
    {
        var (t, f) = New();
        f.Handlers["Create"] = _ => ApiResult<int>.Success(InstanceId);
        t.Click("""{ $@ic = instance_create("Test Dungeon", IM_CHAR); end; }""");
        Assert.Equal(InstanceId, t.Global("$@ic"));
        var call = Assert.Single(f.Calls, c => c.Method == "Create");
        Assert.Equal(NpcTestApi.CharId, ((CallContext)call.Args[0]!).Subject);
        Assert.Equal(("Test Dungeon", InstanceMode.Char, 0), ((string)call.Args[1]!, (InstanceMode)call.Args[2]!, (int)call.Args[3]!));
    }

    [Fact]
    public void CreatePushesTheErrorCode()
    {
        var (t, f) = New();
        f.Handlers["Create"] = _ => new ApiResult<int>(ResultCode.Unavailable, -3);
        t.Click("""{ $@ic = instance_create("Test Dungeon", IM_PARTY, 31); end; }""");
        Assert.Equal(-3, t.Global("$@ic"));
        Assert.Equal(31, (int)Assert.Single(f.Calls, c => c.Method == "Create").Args[3]!);
    }

    [Fact]
    public void IdMapnameAndNpcnameDefaultToTheNpcsInstance()
    {
        var (t, _) = New();
        t.Click("""
            {
                $@id = instance_id();
                $@idp = instance_id(IM_PARTY);
                $@idg = instance_id(IM_GUILD);
                $@map$ = instance_mapname("1@tst");
                $@none$ = instance_mapname("prt");
                $@npc$ = instance_npcname("Guide#tst");
                end;
            }
            """);
        Assert.Equal(InstanceId, t.Global("$@id"));
        Assert.Equal(InstanceId, t.Global("$@idp"));
        Assert.Equal(0, t.Global("$@idg"));
        Assert.Equal("0001#000003", t.GlobalStr("$@map$"));
        Assert.Equal("", t.GlobalStr("$@none$"));
        Assert.Equal("dup_3_77", t.GlobalStr("$@npc$"));
    }

    [Fact]
    public void NpcnameOfAnUnknownNpcEndsTheScript()
    {
        var (t, _) = New();
        t.Click("""{ $@before = 1; .@n$ = instance_npcname("Nobody"); $@after = 1; end; }""");
        Assert.Equal(1, t.Global("$@before"));
        Assert.Equal(0, t.Global("$@after"));
        Assert.Contains(t.Errors, e => e.Contains("buildin_instance_npcname"));
    }

    [Fact]
    public void EnterAndWarpallAndDestroy()
    {
        var (t, f) = New();
        f.Handlers["Enter"] = _ => ApiResult<InstanceEnterResult>.Success(InstanceEnterResult.NoMember);
        f.Handlers["WarpAll"] = _ => ApiResult<int>.Success(2);
        f.Handlers["Destroy"] = _ => ApiResult.Success;
        t.Click("""{ $@ie = instance_enter("Test Dungeon"); instance_warpall "1@tst", 20, 21, instance_id(), IWA_NOTDEAD; instance_destroy; end; }""");
        Assert.Equal((int)InstanceEnterResult.NoMember, t.Global("$@ie"));
        var enter = Assert.Single(f.Calls, c => c.Method == "Enter");
        Assert.Equal(("Test Dungeon", -1, -1, InstanceId), ((string)enter.Args[1]!, (int)enter.Args[2]!, (int)enter.Args[3]!, (int)enter.Args[4]!));
        var warp = Assert.Single(f.Calls, c => c.Method == "WarpAll");
        Assert.Equal(("1@tst", 20, 21, InstanceId, true), ((string)warp.Args[1]!, (int)warp.Args[2]!, (int)warp.Args[3]!, (int)warp.Args[4]!, (bool)warp.Args[5]!));
        Assert.Equal(InstanceId, (int)Assert.Single(f.Calls, c => c.Method == "Destroy").Args[1]!);
    }

    [Fact]
    public void InfoAndLiveInfo()
    {
        var (t, _) = New();
        t.Click("""
            {
                $@i_id = instance_info("Test Dungeon", IIT_ID);
                $@i_limit = instance_info("Test Dungeon", IIT_TIME_LIMIT);
                $@i_map$ = instance_info("Test Dungeon", IIT_ENTER_MAP);
                $@i_y = instance_info("Test Dungeon", IIT_ENTER_Y);
                $@i_count = instance_info("Test Dungeon", IIT_MAPCOUNT);
                $@i_m1$ = instance_info("Test Dungeon", IIT_MAP, 1);
                $@i_bad = instance_info("No Such", IIT_ID);
                $@l_name$ = instance_live_info(ILI_NAME);
                $@l_mode = instance_live_info(ILI_MODE);
                $@l_owner = instance_live_info(ILI_OWNER, 3);
                $@l_none = instance_live_info(ILI_OWNER, 99);
                end;
            }
            """);
        Assert.Equal(7, t.Global("$@i_id"));
        Assert.Equal(3600, t.Global("$@i_limit"));
        Assert.Equal("1@tst", t.GlobalStr("$@i_map$"));
        Assert.Equal(11, t.Global("$@i_y"));
        Assert.Equal(2, t.Global("$@i_count"));
        Assert.Equal("3@tst", t.GlobalStr("$@i_m1$"));
        Assert.Equal(-1, t.Global("$@i_bad"));
        Assert.Equal("Test Dungeon", t.GlobalStr("$@l_name$"));
        Assert.Equal((int)InstanceMode.Party, t.Global("$@l_mode"));
        Assert.Equal(31, t.Global("$@l_owner"));
        Assert.Equal(-1, t.Global("$@l_none"));
    }

    [Fact]
    public void ListFillsTheArray()
    {
        var (t, f) = New();
        f.Handlers["List"] = _ => ApiResult<IReadOnlyList<int>>.Success([3, 5]);
        t.Click("""{ $@n = instance_list("1@tst"); $@a = .@instance_list[0]; $@b = .@instance_list[1]; end; }""");
        Assert.Equal((2, 3, 5), (t.Global("$@n"), t.Global("$@a"), t.Global("$@b")));
    }

    [Fact]
    public void CheckPartyRejectsTooManyMembers()
    {
        var (t, f) = New();
        f.Handlers["CheckParty"] = a => ApiResult<bool>.Success((int)a[2]! <= 2);
        t.Click("""{ $@ok = instance_check_party(31, 2, 10, 99); $@no = instance_check_party(31, 3); $@after = 1; .@x = instance_check_party(31, 13); $@end = 1; end; }""");
        Assert.Equal((1, 0, 1, 0), (t.Global("$@ok"), t.Global("$@no"), t.Global("$@after"), t.Global("$@end")));
        var calls = f.Calls.Where(c => c.Method == "CheckParty").ToList();
        Assert.Equal(2, calls.Count); // amount 13 > MAX_PARTY ends the script before the check
        Assert.Equal((31, 2, 10, 99), ((int)calls[0].Args[1]!, (int)calls[0].Args[2]!, (int)calls[0].Args[3]!, (int)calls[0].Args[4]!));
        Assert.Equal((1, 275), ((int)calls[1].Args[3]!, (int)calls[1].Args[4]!)); // defaults: level 1 to MAX_LEVEL
    }

    [Fact]
    public void AnnounceGoesToEveryMapOfTheInstance()
    {
        var (t, _) = New();
        var (broadcast, bf) = FakeGroup.Create<IBroadcastApi>();
        t.Game.Handlers["get_Broadcast"] = _ => broadcast;
        bf.Handlers["MapAnnounce"] = _ => ApiResult.Success;
        t.Click("""{ instance_announce 0, "Hello", bc_blue, "0xFF0000"; end; }""");
        var calls = bf.Calls.Where(c => c.Method == "MapAnnounce").ToList();
        Assert.Equal(["0001#000003", "0002#000003"], calls.Select(c => (string)c.Args[1]!));
        var msg = (BroadcastMessage)calls[0].Args[2]!;
        Assert.Equal("Hello", msg.Text.ToString());
        Assert.Equal(0x10, msg.Type);
        Assert.Equal((long?)0xFF0000, msg.FontColor);
    }

    [Fact]
    public void InstanceVariablesBelongToTheNpcsInstanceAndGoWithIt()
    {
        var (t, _) = New();
        t.Click("""{ 'iv = 42; $@iv = 'iv; end; }""");
        Assert.Equal(42, t.Global("$@iv"));
        t.Runtime.DropInstance(InstanceId);
        t.Click("""{ $@iv2 = 'iv; end; }""", "test_npc2");
        Assert.Equal(0, t.Global("$@iv2"));
    }
}
