// The achievement_update_objective calls made from other systems (Achievements/AchievementHooks.cs) and the kill
// credit of mob_dead (AchievementSystem.MobKilled): each system raises its group with rathena's arguments.
using RoServer.Core.Achievements;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class AchievementHookTests
{
    private static int _nextAid = 2_700_000;

    private sealed class Env
    {
        public readonly List<(AchievementGroup Group, int[] Args)> Calls = [];
        public GameWorld World { get; }
        public MapInstance Map { get; }
        public AchievementDb Db { get; } = new();

        public Env(int shareKills = 0)
        {
            // one achievement per group: a condition (recorded, always met) or a monster target
            var id = 900_000;
            foreach (var g in new[] { AchievementGroup.GetZeny, AchievementGroup.GetItem, AchievementGroup.GoalStatus,
                         AchievementGroup.JobChange, AchievementGroup.EnchantSuccess, AchievementGroup.EnchantFail })
                Db.Put(new AchievementData { Id = id++, Name = g.ToString(), Group = g, Condition = g.ToString(), Score = 1 });
            var battle = new AchievementData { Id = id++, Name = "Battle", Group = AchievementGroup.Battle, Score = 1 };
            battle.Targets[0] = new AchievementTarget(M5Data.Mob("PORING"), 2);
            Db.Put(battle);
            var d = TestData.Data();
            // achievement_mob_share is off in rathena's conf/battle/monster.conf; the sharing test sets it alone
            var battleConf = shareKills == 0 ? d.Battle
                : BattleConfig.FromValues(new Dictionary<string, int> { ["achievement_mob_share"] = shareKills });
            var data = new GameData
            {
                Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) },
                Jobs = d.Jobs, Refine = d.Refine, Battle = battleConf, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
                StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, Achievements = Db,
            };
            World = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
            World.Achievements.Scripts = new FakeAchievementScripts((_, script, args) =>
            {
                Calls.Add((Enum.Parse<AchievementGroup>(script), args.ToArray()));
                return true;
            });
            Map = World.Map("test")!;
            Map.Actor.Pump();
        }

        public void Run(Action a)
        {
            Map.Actor.Post(a);
            Map.Actor.Pump();
        }

        public Player Add(int x = 10, int y = 10, int partyId = 0)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "A" + aid, Class = 0, BaseLevel = 10, JobLevel = 10,
                LastMap = "test", LastX = (short)x, LastY = (short)y, InventorySlots = 100, StatusPoint = 50, Str = 1,
                Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1, PartyId = partyId == 0 ? null : partyId,
            };
            var p = new Player(new FakeClient(), aid, 0, row);
            p.Status = World.Data.Status.Calc(p);
            AchievementLog.Of(p).Loaded = true;
            Assert.True(World.TryAddOnline(p));
            Run(() => Map.Add(p));
            return p;
        }

        public int[] ArgsOf(AchievementGroup g) => Calls.Last(c => c.Group == g).Args;
    }

    [Fact]
    public void GetZenyPassesTheNewZeny()
    {
        var env = new Env();
        var p = env.Add();
        p.Character.Zeny = 400;
        env.Run(() => Experience.GetZeny(p, 100)); // pc.cpp:5853: the zeny after the gain
        Assert.Equal([500], env.ArgsOf(AchievementGroup.GetZeny));
        Assert.True(AchievementLog.Of(p).Find(900_000)!.Completed > 0);
    }

    [Fact]
    public void AddItemPassesTheSellPrice()
    {
        var env = new Env();
        var p = env.Add();
        var potion = env.World.Data.Items.Get("Red_Potion")!;
        env.Run(() => InventoryOps.Add(p, env.World.Data, new InventoryItem { NameId = potion.Id }, 2)); // pc.cpp:6087: value_sell
        Assert.Equal([potion.Sell], env.ArgsOf(AchievementGroup.GetItem));
    }

    [Fact]
    public void StatusUpPassesTheNewValue()
    {
        var env = new Env();
        var p = env.Add();
        env.Run(() => Assert.True(StatPoints.Raise(p, env.World.Data, Sp.Str, 1))); // pc.cpp:8917
        Assert.Equal([2], env.ArgsOf(AchievementGroup.GoalStatus));
    }

    [Fact]
    public void JobChangePassesBaseLevelAndJob()
    {
        var env = new Env();
        var p = env.Add();
        env.Run(() => Assert.True(SkillTree.JobChange(env.Map, p, env.World.Data, 1, 0))); // pc.cpp:11062
        Assert.Equal([10, 1], env.ArgsOf(AchievementGroup.JobChange));
    }

    [Fact]
    public void PlayersOffTheMapChangeNothing()
    {
        var env = new Env();
        var p = new Player(new FakeClient(), 1, 0, new CharacterRow { CharId = 1, AccountId = 1, Name = "Off" });
        Experience.GetZeny(p, 10);
        Assert.Empty(env.Calls);
    }

    [Fact]
    public void KillsCountForTheKillerOnly()
    {
        var env = new Env();
        var killer = env.Add(10, 10, partyId: 7);
        var mate = env.Add(11, 10, partyId: 7);
        var poring = M5Data.Mob("PORING");
        env.Run(() => env.World.Achievements.MobKilled(env.Map, killer, poring, 10, 10));
        Assert.Equal(1, AchievementLog.Of(killer).Find(900_006)!.Count[0]);
        Assert.Null(AchievementLog.Of(mate).Find(900_006)); // achievement_mob_share is off by default
        env.Run(() => env.World.Achievements.MobKilled(env.Map, killer, M5Data.Mob("LUNATIC"), 10, 10));
        Assert.Equal(1, AchievementLog.Of(killer).Find(900_006)!.Count[0]); // not a target
    }

    [Fact]
    public void SharedKillsCountForPartyMembersInTheArea()
    {
        var env = new Env(shareKills: 1);
        var killer = env.Add(10, 10, partyId: 7);
        var mate = env.Add(12, 10, partyId: 7);
        var far = env.Add(35, 35, partyId: 7);
        var stranger = env.Add(11, 11);
        env.Run(() => env.World.Achievements.MobKilled(env.Map, killer, M5Data.Mob("PORING"), 10, 10));
        Assert.Equal(1, AchievementLog.Of(killer).Find(900_006)!.Count[0]);
        Assert.Equal(1, AchievementLog.Of(mate).Find(900_006)!.Count[0]);
        Assert.Null(AchievementLog.Of(far).Find(900_006));      // outside AREA_SIZE of the monster
        Assert.Null(AchievementLog.Of(stranger).Find(900_006)); // another party (none)
    }
}
