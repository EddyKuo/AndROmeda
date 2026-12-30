// An NPC that a script walks about (unitwalk, npcwalkto) is seen walking: clif_move and clif_getareachar_unit send
// clif_set_unit_walking for every unit with a walk timer (src/map/clif.cpp:2065-2110, 5062). Seen live in the garden of
// Varmundt's mansion (npc/re/instances/TwilightGarden.txt): the guide stood where he had set out, and nobody could go on with him.
using RoServer.Core.Primitives;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class NpcWalkShownTests
{
    private readonly MobWarpTests.Env _env = new(mobWarp: 0);

    private Npc Guide(int x, int y)
    {
        var npc = _env.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "src", X = x, Y = y, Name = "guide"u8.ToArray(), ExName = "guide", Class = 456,
        });
        _env.Pump();
        return npc;
    }

    [Fact]
    public void WhoWatchesSeesItSetOutAndWhoeverItWalksUpToSeesItComing()
    {
        var guide = Guide(5, 10);
        var near = (FakeClient)MobWarpTests.AddPlayer(_env, _env.Src, 10, 10).Client;
        var far = (FakeClient)MobWarpTests.AddPlayer(_env, _env.Src, 25, 10).Client;
        near.Clear();
        far.Clear();

        _env.Run(_env.Src, () => Assert.True(_env.Src.WalkTo(guide, 20, 10)));
        var seen = Assert.Single(near.Of<ZcNotifyMoveentry>(), m => m.Aid == (uint)guide.Id);
        Assert.Equal((5, 10, 20, 10), (seen.MoveData.X0, seen.MoveData.Y0, seen.MoveData.X1, seen.MoveData.Y1));
        Assert.Empty(far.Of<ZcNotifyMoveentry>());

        _env.Advance(20_000);
        Assert.Equal((20, 10), (guide.X, guide.Y));
        var coming = Assert.Single(far.Of<ZcNotifyMoveentry>(), m => m.Aid == (uint)guide.Id);
        Assert.Equal((20, 10), (coming.MoveData.X1, coming.MoveData.Y1));
        Assert.DoesNotContain(far.Of<ZcNotifyStandentry>(), s => s.Aid == (uint)guide.Id);
        Assert.IsType<ZcNotifyStandentry>(guide.AppearPacket(0, false)); // it has arrived
    }
}
