// Code review round 5 (docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §2.4), the low findings R5-3 … R5-8
// and the open question on the companions' status timers.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class CodeReview5LowTests
{
    private static NpcSpawn Spawn(string map, string exName) => new()
    {
        Subtype = NpcSubtype.Script, Map = map, X = 5, Y = 5, Name = Encoding.Latin1.GetBytes(exName), ExName = exName, Class = -1,
    };

    /// <summary>
    /// R5-8: NpcRegistry.Remove found the map's list empty in its lock and took the list away after the lock; an Add of
    /// the same map in between got that list from GetOrAdd and put its NPC into it, so the new NPC was in no list. The
    /// map is not loaded, so AddNpc / RemoveNpc only touch the registry.
    /// </summary>
    [Fact]
    public async Task AnNpcAddedWhileTheLastNpcOfItsMapGoesStaysListed()
    {
        var world = new GameWorld(TestData.Data(), new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        const string map = "r58_unloaded";
        using var go = new Barrier(2);
        for (var i = 0; i < 20_000; i++)
        {
            var old = world.AddNpc(Spawn(map, $"r58_old_{i}"));
            Npc? added = null;
            var remove = Task.Run(() => { go.SignalAndWait(); world.RemoveNpc(old); });
            var add = Task.Run(() => { go.SignalAndWait(); added = world.AddNpc(Spawn(map, $"r58_new_{i}")); });
            await Task.WhenAll(remove, add);
            var listed = world.Npcs.OnMap(map);
            Assert.Contains(added!, listed); // round i: before R5-8 the NPC added meanwhile could be in no list
            Assert.Contains(added!, world.Npcs.Layout(map));
            world.RemoveNpc(added!);
            Assert.Empty(world.Npcs.OnMap(map));
        }
    }

    /// <summary>
    /// R5-7: pc_isUseitem returns true right after the type check for PC_PERM_ITEM_UNCONDITIONAL (pc.cpp:6293-6294), so
    /// the open-box weight and slot checks (and the rest) do not stop such a GM. groups.yml is loaded (stock rAthena has
    /// item_unconditional false for every group, so the permission is added to the character as @addperm does).
    /// </summary>
    [Fact]
    public void ItemUnconditionalSkipsTheOpenBoxChecks()
    {
        var env = new SkillEnv();
        var d = env.Data;
        env.Map.Data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
            AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges,
            Groups = PlayerGroupDb.Load(TestData.Paths),
        };
        Assert.True(env.Map.Data.Groups.Loaded);
        var p = env.AddPlayer(10, 10, out var client);
        var box = d.Items.Get("Old_Blue_Box")!;
        var etc = d.Items.Get("Jellopy")!;
        p.Status.MaxWeight = 10000;
        p.Status.Weight = 9500; // over open_box_weight_rate (90)

        Assert.False(ItemUse.IsUsable(env.Map, p, box)); // group 0: no item_unconditional
        Assert.Single(client.Of<RoServer.Protocol.ZcMsgColor>());
        client.Clear();

        p.SetPermission(PcPermission.ItemUnconditional, true);
        Assert.True(ItemUse.IsUsable(env.Map, p, box)); // before R5-7 the weight check still stopped it
        Assert.Empty(client.Of<RoServer.Protocol.ZcMsgColor>());
        Assert.False(ItemUse.IsUsable(env.Map, p, etc)); // the type check comes first (pc.cpp:6290-6292)

        p.SetPermission(PcPermission.ItemUnconditional, false);
        Assert.False(ItemUse.IsUsable(env.Map, p, box));
    }

    private static readonly Lazy<HomunculusDb> Homs = new(() => HomunculusDb.Load(TestData.Paths, TestData.Items));
    private static readonly Lazy<MercenaryDb> Mercs = new(() => MercenaryDb.Load(TestData.Paths));

    /// <summary>Two maps, a master on "test" with a homunculus (Lif) and a mercenary next to it.</summary>
    private static (GameWorld World, ManualClock Clock, MapInstance A, MapInstance B, Player P) TwoMaps()
    {
        var d = TestData.Data();
        var grid = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray());
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = grid, ["other"] = new("other", grid.Width, grid.Height, grid.Gat) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, StatusChanges = SkillData_.StatusChanges,
            Homunculi = Homs.Value, Mercenaries = Mercs.Value,
        };
        var clock = new ManualClock(10_000);
        var world = new GameWorld(data, clock) { RunActors = false, SpawnMobs = false };
        var a = world.Map("test")!;
        var b = world.Map("other")!;
        a.Actor.Pump();
        b.Actor.Pump();
        var row = new CharacterRow
        {
            CharId = 5_100_101, AccountId = 5_200_101, Name = "Keeper", LastMap = "test", LastX = 10, LastY = 10,
            SaveMap = "test", SaveX = 20, SaveY = 20, BaseLevel = 80, Hp = 100, MaxHp = 100,
        };
        var p = new Player(new FakeClient(), row.AccountId, 0, row);
        p.Status = data.Status.Calc(p);
        Assert.True(world.TryAddOnline(p));
        a.Actor.Post(() =>
        {
            a.Add(p);
            Assert.NotNull(HomunculusPort.Create(a, p, 6001, data, world.NewUnitId()));
            Assert.NotNull(MercenaryPort.Create(a, p, 6017, 600_000, data, world.NewUnitId(), a.Now));
        });
        a.Actor.Pump();
        Assert.Same(a, p.Homun!.Map);
        Assert.Same(a, p.Merc!.Map);
        return (world, clock, a, b, p);
    }

    /// <summary>
    /// status_calc_regen 5276-5293 and status_natural_heal 15552-15607 for BL_HOM: VIT / 5 + max HP / 200 every 2 s and
    /// 1 + INT / 6 + max SP / 100 every 4 s; nothing while walking.
    /// </summary>
    [Fact]
    public void AHomunculusRegainsItsHpAndSp()
    {
        var (_, _, a, _, p) = TwoMaps();
        var hd = p.Homun!;
        var st = hd.Status;
        var (hp, sp) = (st.Vit / 5 + Math.Max(1, st.MaxHp / 200), 1 + st.Int / 6 + st.MaxSp / 100);
        Assert.Equal((hp, sp), HomunculusPort.RegenValues(hd));
        a.Actor.Post(() =>
        {
            hd.SetVitals(1, 1);
            var now = a.Now + 100_000;
            for (var t = 0; t <= 4000; t += NaturalHeal.Interval) HomunculusPort.NaturalHeal(a, hd, now + t);
        });
        a.Actor.Pump();
        Assert.Equal((1 + 2 * hp, 1 + sp), (hd.Hp, hd.Sp));
    }

    /// <summary>status_heal for BL_MER (status.cpp:1879-1881): the mercenary's potions and healing skills.</summary>
    [Fact]
    public void AMercenaryIsHealed()
    {
        var (_, _, a, _, p) = TwoMaps();
        var md = p.Merc!;
        a.Actor.Post(() =>
        {
            md.SetVitals(1, 1);
            Assert.Equal(100, RoServer.Core.Skills.SkillHelpers.Heal(a, md, 100, 5));
        });
        a.Actor.Pump();
        Assert.Equal((101, 6), (md.Hp, md.Sp));
    }

    /// <summary>
    /// Open question of round 5: a homunculus or mercenary leaves the map with its master (unit_remove_map_pc) and comes
    /// back on the master's next map at LoadEnd. Its status timers stayed on the old map's actor, which then ended the
    /// status of a unit on another map. They now follow it as a player's do (R5-1, StatusChange.OnOwnMap).
    /// </summary>
    [Fact]
    public async Task ACompanionStatusStartedBeforeTheMasterWarpedEndsOnTheNewMap()
    {
        var (world, clock, a, b, p) = TwoMaps();
        var hd = p.Homun!;
        var md = p.Merc!;
        a.Actor.Post(() =>
        {
            StatusChange.Start(a, hd, hd, Sc.Blessing, 10000, 1, 1_000, ScStart.NoAvoid);
            StatusChange.Start(a, md, md, Sc.Blessing, 10000, 1, 1_000, ScStart.NoAvoid);
        });
        a.Actor.Pump();
        Assert.True(hd.Sc.Has(Sc.Blessing) && md.Sc.Has(Sc.Blessing));

        var warp = world.WarpAsync(p, "other", 5, 5);
        a.Actor.Pump();
        Assert.True(await warp);
        Assert.Null(hd.Map); // left with the master
        b.Actor.Post(() =>
        {
            b.Add(p); // the LoadEnd: map_addblock, then the companions on the master's cell
            HomunculusPort.OwnerEntered(b, p, world.Data, false);
            MercenaryPort.OwnerEntered(b, p, world.Data);
        });
        b.Actor.Pump();
        Assert.Same(b, hd.Map);
        Assert.Same(b, md.Map);

        clock.Advance(2_000);
        a.Actor.Pump(); // due on the old map's actor: goes on to the companions' map
        Assert.True(hd.Sc.Has(Sc.Blessing)); // before: ended here, on the actor of a map the homunculus is not on
        Assert.True(md.Sc.Has(Sc.Blessing));
        b.Actor.Pump();
        Assert.False(hd.Sc.Has(Sc.Blessing));
        Assert.False(md.Sc.Has(Sc.Blessing));
    }

    /// <summary>
    /// R5-4: pc_setpos on a player still loading a map (sd->prev == nullptr) sends no ZC_NPCACK_MAPMOVE and only tags the
    /// rewarp (pc.cpp:7115-7120); LoadEnd then sends the map change to the last destination (clif.cpp:10761-10765,
    /// Host MapServer). Before, a second map change went out at once.
    /// </summary>
    [Fact]
    public async Task AWarpWhileLoadingAMapOnlyTagsTheRewarp()
    {
        var (world, _, a, b, p) = TwoMaps();
        var c = (FakeClient)p.Client;
        var first = world.WarpAsync(p, "other", 5, 5);
        a.Actor.Pump();
        Assert.True(await first);
        Assert.Single(c.Of<RoServer.Protocol.ZcNpcackMapmove>());
        Assert.False(p.Rewarp);
        c.Clear();

        var second = world.WarpAsync(p, "test", 12, 13); // still loading "other": the job runs on its actor
        b.Actor.Pump();
        Assert.True(await second);
        Assert.Empty(c.Of<RoServer.Protocol.ZcNpcackMapmove>());
        Assert.True(p.Rewarp);
        Assert.Same(a, p.PendingMap);
        Assert.Equal((12, 13), (p.X, p.Y));
    }
}
