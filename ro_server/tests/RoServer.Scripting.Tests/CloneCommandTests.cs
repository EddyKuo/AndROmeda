// clone "<map>",<x>,<y>,"<event>",<char id>{,<master_id>{,<mode>{,<flag>,<duration>}}} goes to Game API Monster.Clone
// (rathena src/map/script.cpp:11540-11592, commit 1c33058).
using RoServer.GameApi;

namespace RoServer.Scripting.Tests;

public sealed class CloneCommandTests
{
    private readonly NpcTestApi _t = new();
    private readonly List<MonsterClone> _clones = [];

    public CloneCommandTests()
    {
        var (monster, mf) = FakeGroup.Create<IMonsterApi>();
        var (world, wf) = FakeGroup.Create<IWorldApi>();
        _t.Game.Handlers["get_Monster"] = _ => monster;
        _t.Game.Handlers["get_World"] = _ => world;
        mf.Handlers["Clone"] = a =>
        {
            var spec = (MonsterClone)a[1]!;
            _clones.Add(spec);
            return spec.CharId == NpcTestApi.CharId ? ApiResult<int>.Success(110_000_000 + _clones.Count) : (ApiResult<int>)ResultCode.NotFound;
        };
        wf.Handlers["GetMap"] = a => (string)a[1]! == "prontera"
            ? ApiResult<MapInfo>.Success(new MapInfo("prontera", 312, 392, true, 7, 30))
            : (ApiResult<MapInfo>)ResultCode.NotFound;
    }

    [Fact]
    public void CloneReturnsTheIdAndPassesEveryArgument()
    {
        _t.Click($$"""
            {
                $@a = clone("prontera", 150, 160, "test_npc::OnCloneDead", {{NpcTestApi.CharId}});
                $@b = clone("prontera", -1, -1, "", {{NpcTestApi.CharId}}, {{NpcTestApi.CharId}}, 0x81, 1, 30);
                $@c = clone("prontera", 10, 10, "", 99);
                end;
            }
            """);
        Assert.Equal(110_000_001, _t.Global("$@a"));
        Assert.Equal(110_000_002, _t.Global("$@b"));
        Assert.Equal(0, _t.Global("$@c")); // not online: 0
        Assert.Equal(new MonsterClone("prontera", 150, 160, NpcTestApi.CharId, "test_npc::OnCloneDead"), _clones[0]);
        Assert.Equal(new MonsterClone("prontera", -1, -1, NpcTestApi.CharId, "", NpcTestApi.CharId, 0x81, 1, 30_000), _clones[1]);
        Assert.Empty(_t.Errors);
    }

    /// <summary>An unknown map: mob_clone_spawn is not called and nothing is pushed.</summary>
    [Fact]
    public void UnknownMapDoesNotClone()
    {
        _t.Click($$"""
            {
                clone "nowhere", 1, 1, "", {{NpcTestApi.CharId}};
                $@after = 1;
                end;
            }
            """);
        Assert.Empty(_clones);
        Assert.Equal(1, _t.Global("$@after"));
    }
}
