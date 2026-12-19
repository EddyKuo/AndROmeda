// makerune (Commands/Makerune.cs) over a fake Unit group. Expected values follow rathena src/map/script.cpp:22789-22799
// (commit 1c33058): the rune list opens for the attached player with the success bonus of the rune item.
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class MakeruneCommandTests
{
    [Fact]
    public void MakeruneOpensTheRuneListWithTheBonus()
    {
        var t = new NpcTestApi();
        var (unit, f) = FakeGroup.Create<IUnitApi>();
        t.Game.Handlers["get_Unit"] = _ => unit;
        f.Handlers["OpenRuneList"] = _ => ApiResult.Success;
        t.Click("""
            {
                makerune 30;
                end;
            }
            """);
        var call = Assert.Single(f.Calls, c => c.Method == "OpenRuneList");
        Assert.Equal(30, (int)call.Args[1]!);
    }
}
