// Dynamic NPCs (World/GameWorld.DynamicNpcs.cs): duplicate_dynamic's copy that only its owner sees and uses, its
// removal timer and the logout cleanup. rathena src/map/npc.cpp:1011-1014, 1905-1907, 2227-2238, 3575-3586,
// 4591-4594, 5890-5974, src/map/clif.cpp:445-448, 5047-5050, 25391-25400, src/map/unit.cpp:3994-4010 (commit 1c33058).
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class DynamicNpcTests
{
    private sealed class Scripts : INpcScripts
    {
        public int Talking;
        public List<(int Npc, int Char, string Label)> Events { get; } = [];
        public List<(int Npc, int Char)> Clicks { get; } = [];
        public List<int> Unloads { get; } = [];
        public bool IsBusy(int charId) => false;
        public void Click(int npcId, int charId) => Clicks.Add((npcId, charId));
        public void Event(int npcId, int charId, string label) => Events.Add((npcId, charId, label));
        public int TalkingTo(int charId) => Talking;
        public void Unloaded(int npcId) => Unloads.Add(npcId);
    }

    private sealed class Setup
    {
        public MobWarpTests.Env Env { get; } = new(mobWarp: 0);
        public Scripts Scripts { get; } = new();
        public Npc Source { get; }
        public Player Owner { get; }
        public Player Other { get; }

        public Setup(int xs = -1)
        {
            Env.World.NpcScripts = Scripts;
            Source = Env.World.AddNpc(new NpcSpawn
            {
                Subtype = NpcSubtype.Script, Map = "src", X = 30, Y = 30, Name = "Shorty#fgtg01"u8.ToArray(), ExName = "Shorty#fgtg01",
                Class = 111, Dir = 4, TouchXs = xs, TouchYs = xs, HasOnTouch = xs >= 0,
            });
            Env.Pump();
            Owner = MobWarpTests.AddPlayer(Env, Env.Src, 10, 10);
            Other = MobWarpTests.AddPlayer(Env, Env.Src, 12, 12);
            Assert.True(Env.World.TryAddOnline(Owner));
            Assert.True(Env.World.TryAddOnline(Other));
            Client(Owner).Clear();
            Client(Other).Clear();
        }

        public Npc? Duplicate(Npc? from = null) => Env.Run(Env.Src, () => Env.World.DuplicateNpcForPlayer(from ?? Source, Owner));
    }

    private static FakeClient Client(Player p) => (FakeClient)p.Client;

    private static bool Saw(Player p, int id) => Client(p).Of<ZcNotifyStandentry>().Any(e => e.Aid == (uint)id);

    [Fact]
    public void TheCopyStandsNextToItsOwnerAndOnlyTheOwnerSeesIt()
    {
        // npc_duplicate_npc_for_player: map_search_freecell around the player (feature.dynamicnpc_rangex / rangey 2), the
        // source's name, class and direction (feature.dynamicnpc_direction off); clif_send_sub / clif_getareachar_unit
        // send nothing about it to anyone else
        var s = new Setup();
        var copy = s.Duplicate()!;
        Assert.Equal(s.Owner.CharId, copy.OwnerCharId);
        Assert.True(Math.Abs(copy.X - 10) <= 2 && Math.Abs(copy.Y - 10) <= 2 && (copy.X, copy.Y) != (10, 10));
        Assert.Equal(("Shorty#fgtg01", 111, 4), (System.Text.Encoding.Latin1.GetString(copy.Name), copy.Class, (int)copy.Dir));
        Assert.Equal(s.Source.ExName, copy.Spawn.SourceExName);
        Assert.Equal([copy.Id], s.Env.World.DynamicNpcsOf(s.Owner.CharId)); // sd->npc_id_dynamic
        Assert.True(Saw(s.Owner, copy.Id));
        Assert.False(Saw(s.Other, copy.Id));

        var late = MobWarpTests.AddPlayer(s.Env, s.Env.Src, 11, 11); // clif_getareachar_unit for a newcomer
        Assert.False(Saw(late, copy.Id));
        Assert.True(copy.HiddenFor(late));
        Assert.False(copy.HiddenFor(s.Owner));
    }

    [Fact]
    public void ASecondCopyOfTheSameSourceIsRefusedWithTheDuplicateResult()
    {
        var s = new Setup();
        var copy = s.Duplicate()!;
        Assert.Null(s.Duplicate());
        Assert.Null(s.Duplicate(copy)); // a duplicate of a duplicate is still a duplicate of the same NPC
        Assert.Equal([3u, 3u], Client(s.Owner).Of<ZcDynamicnpcCreateResult>().Select(r => r.Result)); // DYNAMICNPC_RESULT_DUPLICATE
        Assert.Single(s.Env.World.DynamicNpcsOf(s.Owner.CharId));
    }

    [Fact]
    public void ANoDynamicNpcMapMakesNothingAndSendsNothing()
    {
        var s = new Setup();
        s.Env.World.MapFlags.Values[("src", MapFlags.NoDynamicNpc)] = 1;
        Assert.Null(s.Duplicate());
        Assert.Empty(Client(s.Owner).Of<ZcDynamicnpcCreateResult>()); // "no reply to the client"
        Assert.Empty(s.Env.World.DynamicNpcsOf(s.Owner.CharId));
    }

    [Fact]
    public void OnlyTheOwnerClicksItOrWalksIntoItsArea()
    {
        var s = new Setup(xs: 1);
        var copy = s.Duplicate()!;
        Assert.False(s.Env.Run(s.Env.Src, () => NpcClick.Click(s.Env.Src, s.Other, copy))); // npc_click: hidden, nothing happens
        s.Env.Clock.Advance(5000);
        Assert.True(s.Env.Run(s.Env.Src, () => NpcClick.Click(s.Env.Src, s.Owner, copy)));
        Assert.Equal([(copy.Id, s.Owner.CharId)], s.Scripts.Clicks);
        Assert.Equal(s.Env.Clock.NowMs, copy.LastInteraction); // npc_click sets last_interaction

        // npc_touch_areanpc: another player in the area does not trigger OnTouch, the owner does
        s.Env.Run(s.Env.Src, () => Assert.True(s.Env.Src.WalkTo(s.Other, copy.X, copy.Y)));
        s.Env.Advance(3000);
        Assert.Equal((copy.X, copy.Y), (s.Other.X, s.Other.Y));
        Assert.Empty(s.Scripts.Events);
        s.Env.Run(s.Env.Src, () => Assert.True(s.Env.Src.WalkTo(s.Owner, copy.X, copy.Y)));
        s.Env.Advance(3000);
        Assert.Contains((copy.Id, s.Owner.CharId, "OnTouch"), s.Scripts.Events);
        Assert.DoesNotContain(s.Scripts.Events, e => e.Char == s.Other.CharId);
        Assert.False(s.Env.Run(s.Env.Src, () => Skills.UnitSkill.NpcIsNear(s.Env.Src, s.Owner))); // npc_isnear skips it
    }

    [Fact]
    public void TheTimerRemovesItAfterTheTimeoutUnlessTheOwnerIsStillAtIt()
    {
        // npc_dynamicnpc_removal_timer: feature.dynamicnpc_timeout (60000) after the last interaction; while the owner
        // talks to it the timer starts over
        var s = new Setup();
        var copy = s.Duplicate()!;
        s.Scripts.Talking = copy.Id;
        s.Env.Advance(60_000);
        Assert.Same(copy, s.Env.World.Npcs.Get(copy.Id));
        var touched = copy.LastInteraction;
        Assert.Equal(s.Env.Clock.NowMs, touched); // "Still talking to the NPC": retry later
        s.Scripts.Talking = 0;

        s.Env.Advance(30_000);
        s.Env.World.NpcInteracted(copy.Id); // a dialog step, close or end
        s.Env.Advance(40_000); // the timer fires at touched + 60000, 30 s after the last interaction: set again for its end
        Assert.Same(copy, s.Env.World.Npcs.Get(copy.Id));
        s.Env.Advance(20_100);
        Assert.Null(s.Env.World.Npcs.Get(copy.Id)); // npc_unload + npc_read_event_script
        Assert.Equal([copy.Id], s.Scripts.Unloads);
        Assert.Empty(s.Env.World.DynamicNpcsOf(s.Owner.CharId));
        // npc_unload -> npc_remove_map: CLR_RESPAWN (npc.cpp:3415); live batch 23 saw type 2 on rathena
        Assert.Contains(Client(s.Owner).Of<ZcNotifyVanish>(), v => v.Gid == (uint)copy.Id && v.Type == (byte)VanishType.Retired);
        Assert.DoesNotContain(Client(s.Other).Of<ZcNotifyVanish>(), v => v.Gid == (uint)copy.Id);
        Assert.NotNull(s.Duplicate()); // the next one may be made again
    }

    [Fact]
    public void TheOwnersShopWindowKeepsItAndAMapChangeDoesNotRemoveIt()
    {
        var s = new Setup();
        var copy = s.Duplicate()!;
        NpcPlayerState.Of(s.Owner).ShopId = copy.Id; // sd->npc_shopid == nd->id
        s.Env.Advance(60_100);
        Assert.Same(copy, s.Env.World.Npcs.Get(copy.Id));
        NpcPlayerState.Of(s.Owner).ShopId = 0;
        // the owner leaves the map: nothing happens to the NPC until its timer runs out (rathena has no map change cleanup)
        s.Env.Run(s.Env.Src, () => s.Env.Src.Remove(s.Owner, VanishType.Teleport));
        s.Env.Advance(30_000);
        Assert.Same(copy, s.Env.World.Npcs.Get(copy.Id));
        Assert.Same(s.Env.Src, copy.Map);
        s.Env.Advance(30_100);
        Assert.Null(s.Env.World.Npcs.Get(copy.Id));
    }

    [Fact]
    public void LoggingOutUnloadsTheOwnersDynamicNpcs()
    {
        // unit_free: owner_char_id = 0 first, then npc_unload; the vanish then goes to everyone around (clif_send no
        // longer filters it)
        var s = new Setup();
        var copy = s.Duplicate()!;
        s.Env.Run(s.Env.Src, () => s.Env.World.DynamicNpcsLogout(s.Owner));
        Assert.Null(s.Env.World.Npcs.Get(copy.Id));
        Assert.Equal(0, copy.OwnerCharId);
        Assert.Null(copy.Map);
        Assert.Equal([copy.Id], s.Scripts.Unloads);
        Assert.Empty(s.Env.World.DynamicNpcsOf(s.Owner.CharId));
        Assert.Contains(Client(s.Other).Of<ZcNotifyVanish>(), v => v.Gid == (uint)copy.Id);
        s.Env.Advance(60_100); // the removal timer was stopped with it
        Assert.Equal([copy.Id], s.Scripts.Unloads);
    }
}
