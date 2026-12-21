// Wave 0 P0-5 / P0-6 / P0-7 (918-code-review-and-refactor-plan.md §2): the skill class table is frozen; duel and
// battleground packets to players of other maps go straight to their client (Player.HeldPackets belongs to their own
// map actor); battleground warps from another map's actor are posted, not asked; Team and Duels.Get hand out copies.
using System.Collections.Frozen;
using System.Reflection;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class Wave0ActorSafetyTests
{
    [Fact]
    public void TheSkillClassTableIsFrozenAndHasNoRegister()
    {
        Assert.Null(typeof(SkillImpls).GetMethod("Register", BindingFlags.Public | BindingFlags.Static));
        var map = typeof(SkillImpls).GetField("Map", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null);
        Assert.IsType<FrozenDictionary<int, SkillImpl>>(map, exactMatch: false);
        Assert.NotNull(SkillImpls.Get(5)); // SM_BASH
        Assert.True(SkillImpls.Implemented.Count() > 1000);
    }

    private sealed record Env(GameWorld World, MapInstance Map, MapInstance Other, Player A, Player B);

    /// <summary>A on map "w0a", B on map "w0b": two map actors, pumped by hand.</summary>
    private static Env New()
    {
        var d = TestData.Data();
        static MapCells Open(string name) => new(name, 40, 40, new byte[40 * 40]); // every cell walkable
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["w0a"] = Open("w0a"), ["w0b"] = Open("w0b") },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
        };
        var world = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        Player Add(int n, string mapName)
        {
            var map = world.Map(mapName)!;
            map.Actor.Pump();
            var row = new CharacterRow
            {
                CharId = 4_300_000 + n, AccountId = 4_400_000 + n, Name = "Wave0P" + n, LastMap = mapName, LastX = 10, LastY = 10,
                SaveMap = mapName, SaveX = 20, SaveY = 20, BaseLevel = 50, Hp = 100, MaxHp = 100,
            };
            var p = new Player(new FakeClient(), row.AccountId, 0, row);
            p.Status = data.Status.Calc(p);
            Assert.True(world.TryAddOnline(p));
            map.Actor.Post(() => map.Add(p));
            map.Actor.Pump();
            ((FakeClient)p.Client).Clear();
            return p;
        }
        var a = Add(1, "w0a");
        var b = Add(2, "w0b");
        return new Env(world, world.Map("w0a")!, world.Map("w0b")!, a, b);
    }

    private static void Run(MapInstance map, Action job)
    {
        map.Actor.Post(job);
        map.Actor.Pump();
    }

    /// <summary>B's own map actor is in the middle of an economy commit: its Player.Send calls are being held.</summary>
    private static List<IPacket> Hold(Player p)
    {
        var held = new List<IPacket>();
        typeof(Player).GetProperty("HeldPackets", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(p, held);
        return held;
    }

    // Code review R6-2: Player.Send from another map's actor (the macro detector's reporter, a GM's Game API notice) or
    // from the thread pool (the login server's replies, script atcommand lines, CZ_REQUEST_TIME2) went into B's held
    // list, racing B's own actor and lost when B's commit rolled back. Only B's own actor holds now.
    [Fact]
    public async Task OnlyThePlayersOwnActorHoldsItsPackets()
    {
        var e = New();
        var client = (FakeClient)e.B.Client;
        var held = Hold(e.B);
        Run(e.Map, () => e.B.Send(new ZcNotifyTime { Time = 1 })); // another map's actor
        await Task.Run(() => e.B.Send(new ZcNotifyTime { Time = 2 })); // a thread pool thread
        Assert.Equal([1u, 2u], client.Of<ZcNotifyTime>().Select(t => t.Time));
        Assert.Empty(held);

        Run(e.Other, () => e.B.Send(new ZcNotifyTime { Time = 3 })); // B's own actor: held until the commit
        Assert.Equal(3u, Assert.IsType<ZcNotifyTime>(Assert.Single(held)).Time);
        Assert.Equal(2, client.Of<ZcNotifyTime>().Count());
    }

    [Fact]
    public void ADuelInviteToAPlayerOnAnotherMapGoesToTheirClient()
    {
        var e = New();
        var held = Hold(e.B);
        Run(e.Map, () => e.World.Duels.CommandDuel(e.A, e.B.Character.Name, "@duel"));
        Assert.Single(((FakeClient)e.B.Client).Of<ZcBroadcast>());
        Assert.Empty(held); // before Wave 0 the invite went into the other map's held list

        // Get hands out a copy: later changes do not show in it
        var did = PvpState.Of(e.A).DuelGroup;
        var before = e.World.Duels.Get(did)!;
        Run(e.Other, () => e.World.Duels.CommandAccept(e.B));
        Assert.Equal(1, before.MembersCount);
        Assert.Equal(2, e.World.Duels.Get(did)!.MembersCount);
    }

    [Fact]
    public void BattlegroundChatAndWarpReachMembersOnOtherMaps()
    {
        var e = New();
        var bgs = e.World.Battlegrounds;
        var team = bgs.Create("w0a", new BattlegroundTeamInfo(5, 5, "", "", "", ""));
        Run(e.Map, () => Assert.True(bgs.Join(team, e.A, false)));
        Run(e.Other, () => Assert.True(bgs.Join(team, e.B, false)));
        var view = bgs.Team(team)!;
        Assert.Equal([e.A.Id, e.B.Id], view.MemberIds);

        var held = Hold(e.B);
        Run(e.Map, () => bgs.SendMessage(e.A, "hello"));
        Assert.Single(((FakeClient)e.B.Client).Of<ZcBattlefieldChat>());
        Assert.Empty(held);
        typeof(Player).GetProperty("HeldPackets", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(e.B, null);

        // bg_team_warp from a script running on map w0a's actor: B stands on w0b. Before Wave 0 this was an Ask from
        // another actor (Debug builds threw it into a dropped task, so B never moved).
        Run(e.Map, () => Assert.True(bgs.Warp(team, "w0a", 30, 30)));
        e.Other.Actor.Pump();
        Assert.Single(((FakeClient)e.B.Client).Of<ZcNpcackMapmove>());
        Assert.Equal(2, view.MemberIds.Count); // the view is a copy
    }
}
