// The party script commands (Scripting/Commands/Getpartyname.cs, Getpartyleader.cs, Getpartymember.cs,
// Is_party_leader.cs, Party_*.cs, getcharid(1)) over a fake Party group. Expected values follow
// rathena src/map/script.cpp (commit 1c33058).
using System.Text;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting.Tests;

public sealed class PartyCommandTests
{
    private const int PartyId = 9;

    private static (NpcTestApi T, FakeGroup Party) New()
    {
        var t = new NpcTestApi();
        var (party, f) = FakeGroup.Create<ISocialApi>(); // the party operations, read through IGameApi.Social since 0.45
        t.Game.Handlers["get_Social"] = _ => party;
        var info = new PartyInfo(PartyId, "Crew", 1, 0,
        [
            new PartyMemberInfo(2000005, 150005, "Alice", 4, 55, "prontera", false, true),
            new PartyMemberInfo(NpcTestApi.AccountId, NpcTestApi.CharId, "Tester", 7, 60, "payon", true, true),
        ]);
        f.Handlers["Get"] = a => (int)a[1]! == PartyId ? ApiResult<PartyInfo>.Success(info) : (ApiResult<PartyInfo>)ResultCode.NotFound;
        f.Handlers["Of"] = a => ApiResult<int>.Success((int)a[1]! == NpcTestApi.CharId ? PartyId : 0);
        f.Handlers["IsLeader"] = a => ApiResult<bool>.Success((int)a[1]! is 0 or PartyId);
        f.Handlers["Find"] = a => (string)a[1]! == "Crew" ? ApiResult<int>.Success(PartyId) : (ApiResult<int>)ResultCode.NotFound;
        return (t, f);
    }

    private static string Str(NpcTestApi t, string name, uint index) =>
        Encoding.Latin1.GetString(t.Runtime.Variables.Get(VarScope.GlobalTemp, 0, 0)!.GetStr(RegDb.Uid(ScriptTestEnv.Env.Str.Search(name), index)) ?? []);

    private static long Num(NpcTestApi t, string name, uint index) =>
        t.Runtime.Variables.Get(VarScope.GlobalTemp, 0, 0)!.GetNum(RegDb.Uid(ScriptTestEnv.Env.Str.Search(name), index));

    [Fact]
    public void NameLeaderAndCharid()
    {
        var (t, _) = New();
        t.Click("""
            {
                $@n$ = getpartyname(9);
                $@none$ = getpartyname(8);
                $@l$ = getpartyleader(9);
                $@laid = getpartyleader(9, 1);
                $@lcid = getpartyleader(9, 2);
                $@lclass = getpartyleader(9, 3);
                $@lmap$ = getpartyleader(9, 4);
                $@llv = getpartyleader(9, 5);
                $@nl$ = getpartyleader(8);
                $@nlid = getpartyleader(8, 2);
                $@pid = getcharid(1);
                $@own$ = strcharinfo(1);
                $@lead = is_party_leader();
                $@lead2 = is_party_leader(4);
                end;
            }
            """);
        Assert.Empty(t.Errors);
        Assert.Equal("Crew", t.GlobalStr("$@n$"));
        Assert.Equal("Crew", t.GlobalStr("$@own$"));
        Assert.Equal("null", t.GlobalStr("$@none$"));
        Assert.Equal("Tester", t.GlobalStr("$@l$"));
        Assert.Equal(NpcTestApi.AccountId, t.Global("$@laid"));
        Assert.Equal(NpcTestApi.CharId, t.Global("$@lcid"));
        Assert.Equal(7, t.Global("$@lclass"));
        Assert.Equal("payon", t.GlobalStr("$@lmap$"));
        Assert.Equal(60, t.Global("$@llv"));
        Assert.Equal("null", t.GlobalStr("$@nl$"));
        Assert.Equal(-1, t.Global("$@nlid"));
        Assert.Equal(PartyId, t.Global("$@pid"));
        Assert.Equal(1, t.Global("$@lead"));
        Assert.Equal(0, t.Global("$@lead2"));
    }

    [Fact]
    public void GetpartymemberFillsTheMapregArraysOrTheGivenOne()
    {
        var (t, _) = New();
        t.Click("""
            {
                $@c0 = getpartymember(9);
                $@c1 = getpartymember(9, 1);
                $@c2 = getpartymember(9, 2);
                .@n = getpartymember(9, 0, $@names$);
                $@c3 = .@n;
                $@c4 = getpartymember(8);
                end;
            }
            """);
        Assert.Empty(t.Errors);
        Assert.Equal(2, t.Global("$@c0"));
        Assert.Equal("Alice", Str(t, "$@partymembername$", 0));
        Assert.Equal("Tester", Str(t, "$@partymembername$", 1));
        Assert.Equal(150005, Num(t, "$@partymembercid", 0));
        Assert.Equal(NpcTestApi.AccountId, Num(t, "$@partymemberaid", 1));
        Assert.Equal("Tester", Str(t, "$@names$", 1));
        Assert.Equal(2, t.Global("$@c3"));
        Assert.Equal(0, t.Global("$@c4"));
        Assert.Equal(0, t.Global("$@partymembercount")); // the last call found no party
    }

    [Fact]
    public void PartyCreateChecksThenAsksTheApi()
    {
        var (t, f) = New();
        f.Handlers["Of"] = _ => ApiResult<int>.Success(0);
        f.Handlers["Create"] = a => Task.FromResult(ApiResult<int>.Success(12));
        t.Click("""{ $@r = party_create("  New  "); $@id = $@party_create_id; $@taken = party_create("Crew"); end; }""");
        Assert.Equal(1, t.Global("$@r"));
        Assert.Equal(12, t.Global("$@id"));
        Assert.Equal(-3, t.Global("$@taken"));
        var create = Assert.Single(f.Calls, c => c.Method == "Create");
        Assert.Equal("New", create.Args[1]); // trimmed
        Assert.Equal(NpcTestApi.CharId, ((CallContext)create.Args[0]!).Subject);

        f.Handlers["Of"] = _ => ApiResult<int>.Success(PartyId);
        t.Click("""{ $@in = party_create("Other"); end; }""", "test_npc2");
        Assert.Equal(-2, t.Global("$@in"));
    }

    [Fact]
    public void WriteCommandsReturnTheCoreAnswers()
    {
        var (t, f) = New();
        f.Handlers["AddMember"] = a => ApiResult<int>.Success((int)a[2]! == 150005 ? 1 : -1);
        f.Handlers["RemoveMember"] = a => ApiResult<int>.Success((int)a[1]! == NpcTestApi.CharId ? 1 : -2);
        f.Handlers["SetLeader"] = _ => ApiResult<int>.Success(-4);
        f.Handlers["ChangeOption"] = a => ApiResult<int>.Success((int)a[2]! <= 2 ? 1 : 0);
        f.Handlers["Destroy"] = _ => ApiResult<int>.Success(1);
        t.Click("""
            {
                $@add = party_addmember(9, 150005);
                $@del = party_delmember();
                $@del2 = party_delmember(42, 9);
                $@opt = party_changeoption(9, 1, 1);
                $@bad = party_changeoption(9, 5, 1);
                $@des = party_destroy(9);
                $@lead = party_changeleader(9, 150001); // -4 is a failure: the script ends here
                end;
            }
            """);
        t.Click("""{ $@none = party_destroy(8); end; }""", "test_npc2");
        Assert.Equal(1, t.Global("$@add"));
        Assert.Equal(1, t.Global("$@del"));
        Assert.Equal(-2, t.Global("$@del2"));
        Assert.Equal(1, t.Global("$@opt"));
        Assert.Equal(0, t.Global("$@bad"));
        Assert.Equal(1, t.Global("$@des"));
        Assert.Equal(0, t.Global("$@none"));
        Assert.Equal(-4, t.Global("$@lead"));
        Assert.Single(f.Calls, c => c.Method == "Destroy"); // 8 is not looked up further
    }
}
