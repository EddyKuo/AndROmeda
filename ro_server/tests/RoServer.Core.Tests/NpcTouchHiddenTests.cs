// Hidden players and the areas of NPCs. OnTouch_ does not run for them and the area stays free (npc_event,
// src/map/npc.cpp:1807-1809; npc_touch_areanpc_sub, 1841-1842), OnTouch does, and a warp (not warp2) leaves them (1928-1930).
// The back gate of the mansion in the Guillotine Cross quest is passed that way (npc/re/jobs/3-1/guillotine_cross.txt).
using RoServer.Core.Api;
using RoServer.Core.Primitives;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.Core.Tests;

public sealed class NpcTouchHiddenTests
{
    private sealed class Scripts : INpcScripts
    {
        public List<(int Npc, string Label)> Events { get; } = [];
        public List<int> Clicks { get; } = [];
        public bool IsBusy(int charId) => false;
        public void Click(int npcId, int charId) => Clicks.Add(npcId);
        public void Event(int npcId, int charId, string label) => Events.Add((npcId, label));
        public int TalkingTo(int charId) => 0;
        public void Unloaded(int npcId) { }
    }

    private readonly MobWarpTests.Env _env = new(mobWarp: 0);
    private readonly Scripts _scripts = new();
    private readonly Player _player;

    public NpcTouchHiddenTests()
    {
        _env.World.NpcScripts = _scripts;
        _player = MobWarpTests.AddPlayer(_env, _env.Src, 10, 10);
    }

    private Npc Area(string name, bool first)
    {
        var npc = _env.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "src", X = 20, Y = 10, Name = System.Text.Encoding.ASCII.GetBytes(name),
            ExName = name, Class = 456, TouchXs = 5, TouchYs = 5,
            HasOnTouchFirst = first, HasOnTouch = !first,
        });
        _env.Pump();
        return npc;
    }

    private void Walk(int x, int y)
    {
        _env.Run(_env.Src, () => Assert.True(_env.Src.WalkTo(_player, x, y)));
        _env.Advance(4000);
        Assert.Equal((x, y), (_player.X, _player.Y));
    }

    [Theory]
    [InlineData(UnitOption.OptionHide)]
    [InlineData(UnitOption.OptionCloak)]
    public void AHiddenPlayerWalksThroughOnTouch_(int option)
    {
        var guard = Area("guard", first: true);
        _player.Character.Option = option;
        Walk(22, 10);
        Assert.Empty(_scripts.Events);
        Assert.Empty(_scripts.Clicks);
        Assert.Equal(0, guard.TouchingId);

        _player.Character.Option = 0; // seen while still inside: the next step sets it off
        Walk(23, 10);
        Assert.Equal([(guard.Id, "OnTouch_")], _scripts.Events);
    }

    /// <summary>script(DISABLED) (npc.cpp:4479-4501): nobody is there, and nothing happens where he would stand, before
    /// enablenpc. script(CLOAKED) and script(HIDDEN) only hide him.</summary>
    [Fact]
    public void WhoBeginsDisabledIsNotThereYet()
    {
        Npc Add(string name, int y, NpcView state) => _env.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "src", X = 20, Y = y, Name = System.Text.Encoding.ASCII.GetBytes(name), ExName = name,
            Class = 456, TouchXs = 2, TouchYs = 2, HasOnTouch = true, State = state,
        });
        var npc = Add("later", 10, NpcView.Disable);
        Assert.Equal((true, UnitOption.OptionHide), (npc.IsInvisible, npc.Option));
        Assert.Equal((false, UnitOption.OptionCloak), (Add("cloaked", 60, NpcView.CloakOn).IsInvisible, Add("cloaked2", 60, NpcView.CloakOn).Option));
        Assert.Equal((false, UnitOption.OptionHide), (Add("hidden", 60, NpcView.HideOn).IsInvisible, Add("hidden2", 60, NpcView.HideOn).Option));
        _env.Pump();
        Walk(20, 10);
        Assert.Empty(_scripts.Events);
        IGameApi api = new GameApiFacade(_env.World, new DialogPackets(_env.World));
        _env.Run(_env.Src, () => Assert.True(api.Npc.SetView(new CallContext(Caller.System), npc.Id, NpcView.Enable, 0).Ok));
        Assert.Equal((false, 0), (npc.IsInvisible, npc.Option));
    }

    /// <summary>npc_enable_target (src/map/npc.cpp:1099-1114) looks for players in the area whether the NPC is ever drawn or
    /// not. The exam of the dancers (npc/jobs/2-2/dancer.txt) is made of such areas, all of class -1.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(456)]
    public void EnabledUnderAStandingPlayerItSetsOff(int cls)
    {
        var npc = _env.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "src", X = 10, Y = 10, Name = "way out"u8.ToArray(),
            ExName = "way out", Class = cls, TouchXs = 1, TouchYs = 4, HasOnTouchFirst = true,
        });
        _env.Pump();
        IGameApi api = new GameApiFacade(_env.World, new DialogPackets(_env.World));
        void View(NpcView view) => _env.Run(_env.Src, () => Assert.True(api.Npc.SetView(new CallContext(Caller.System), npc.Id, view, 0).Ok));
        View(NpcView.Disable);
        Assert.Empty(_scripts.Events);
        View(NpcView.Enable);
        Assert.Equal([(npc.Id, "OnTouch_")], _scripts.Events);
    }

    [Fact]
    public void OnTouchRunsForAHiddenPlayer()
    {
        var npc = Area("plain", first: false);
        _player.Character.Option = UnitOption.OptionCloak;
        Walk(22, 10);
        Assert.Equal([(npc.Id, "OnTouch")], _scripts.Events);
    }

    [Fact]
    public void AWarpDoesNotTakeAHiddenPlayer()
    {
        _env.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Warp, Map = "src", X = 14, Y = 10, Name = "door"u8.ToArray(), ExName = "door",
            Class = Npc.WarpClass, TouchXs = 0, TouchYs = 0, WarpMap = "dst", WarpX = 5, WarpY = 5,
        });
        _env.Pump();
        _player.Character.Option = UnitOption.OptionCloak;
        Walk(18, 10); // right over it
        Assert.Same(_env.Src, _player.Map);
    }
}
