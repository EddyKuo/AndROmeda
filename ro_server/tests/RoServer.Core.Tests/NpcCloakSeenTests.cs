// An NPC that is cloaked for all and shown to one player (cloakoffnpcself). clif_set_unit_idle looks into that player's
// sd->cloaked_npc whenever the NPC comes into view (src/map/clif.cpp:1112-1127), not only at the moment of the command:
// Albert Ford (npc/re/quests/quests_rockridge.txt) is called out by a knock on a rock 16 cells away from him.
using RoServer.Core.Api;
using RoServer.Core.Primitives;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class NpcCloakSeenTests
{
    private readonly MobWarpTests.Env _env = new(mobWarp: 0);
    private readonly Player _called;
    private readonly Player _other;
    private readonly Npc _albert;

    public NpcCloakSeenTests()
    {
        _called = MobWarpTests.AddPlayer(_env, _env.Src, 10, 10);
        _other = MobWarpTests.AddPlayer(_env, _env.Src, 11, 10);
        _albert = _env.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "src", X = 30, Y = 10, Name = "Albert"u8.ToArray(), ExName = "Albert", Class = 456,
        });
        _env.Pump();
        Assert.True(_env.World.TryAddOnline(_called)); // cloakoffnpcself looks for him among those online
        View(NpcView.CloakOn, 0);
    }

    private void View(NpcView view, int charId)
    {
        IGameApi api = new GameApiFacade(_env.World, new DialogPackets(_env.World));
        _env.Run(_env.Src, () => Assert.True(api.Npc.SetView(new CallContext(Caller.System), _albert.Id, view, charId).Ok));
    }

    /// <summary>The effect state in the last packet that shows the NPC to this player.</summary>
    private int SeenBy(Player p, int x, int y)
    {
        ((FakeClient)p.Client).Clear();
        _env.Run(_env.Src, () => Assert.True(_env.Src.WalkTo(p, x, y)));
        _env.Advance(4000);
        Assert.Equal((x, y), (p.X, p.Y));
        return ((FakeClient)p.Client).Of<ZcNotifyStandentry>().Last(e => e.Aid == (uint)_albert.Id).EffectState;
    }

    [Fact]
    public void WhoeverHeIsShownToSeesHimOnComingNearer()
    {
        View(NpcView.CloakOff, _called.Character.CharId);
        Assert.Equal(0, SeenBy(_called, 20, 10));
        Assert.Equal(UnitOption.OptionCloak, SeenBy(_other, 20, 11));
    }

    [Fact]
    public void AndNoLongerWhenHeIsHiddenAgain()
    {
        View(NpcView.CloakOff, _called.Character.CharId);
        View(NpcView.CloakOn, _called.Character.CharId);
        Assert.Equal(UnitOption.OptionCloak, SeenBy(_called, 20, 10));
    }
}
