// addfame, getfame and getfamerank call the Game API with the right subject and arguments
// (rathena src/map/script.cpp:27497-27530, commit 1c33058).
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class FameCommandTests
{
    [Fact]
    public void FameCommandsGoThroughThePlayerGroup()
    {
        var t = new NpcTestApi();
        var fame = 0;
        var smith = true;
        t.Player.Handlers["AddFame"] = a =>
        {
            if (!smith) return (ApiResult)ResultCode.Unavailable;
            fame = Math.Max(0, fame + (int)a[1]!);
            return ApiResult.Success;
        };
        t.Player.Handlers["ReadParam"] = a => ApiResult<long>.Success((int)a[2]! == 59 ? fame : 0);
        t.Player.Handlers["FameRank"] = _ => ApiResult<int>.Success(fame > 0 ? 3 : 0);
        t.Click("""
            {
                $@r0 = getfamerank();
                addfame 25;
                $@f1 = getfame();
                $@r1 = getfamerank();
                addfame -30, getcharid(0);
                $@f2 = getfame(getcharid(0));
                $@rp = readparam(bFame);
                end;
            }
            """);
        Assert.Equal((0, 25, 3), (t.Global("$@r0"), t.Global("$@f1"), t.Global("$@r1")));
        Assert.Equal((0, 0), (t.Global("$@f2"), t.Global("$@rp")));
        var add = t.Player.Calls.First(c => c.Method == "AddFame").Args;
        var ctx = (CallContext)add[0]!;
        Assert.Equal((CallerKind.NpcScript, NpcTestApi.CharId, 25), (ctx.Caller.Kind, ctx.Subject, (int)add[1]!));
        Assert.Equal(-30, (int)t.Player.Calls.Last(c => c.Method == "AddFame").Args[1]!);

        // a class without a fame list: pc_addfame fails, the script command reports it and the script goes on
        smith = false;
        t.Click("""
            {
                addfame 5;
                $@after = 1;
                end;
            }
            """);
        Assert.Equal(1, t.Global("$@after"));
    }
}
