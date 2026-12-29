// db/map_drops.yml and what else a dropped item carries: the map's own drops (mob.cpp:3372-3422), the random options of a drop
// (mob_setdropitem_option), treasure boxes and Bubble Gum. rathena commit 1c33058; the arithmetic is in the comments.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests.Rewards;

public sealed class MapDropTests
{
    private const int IllusionStone = 25271;

    private static readonly Lazy<RandomOptionDb> _options = new(() => RandomOptionDb.Load(TestData.Paths));
    private static readonly Lazy<MapDropDb> _db = new(() => MapDropDb.Load(TestData.Paths, TestData.Items, TestData.Mobs, _options.Value, _ => true));

    private static MobData Mob(string aegis) => TestData.Mobs.Get(aegis)!;

    /// <summary>The environment's data with map_drops.yml, on a map of that name.</summary>
    private static (RewardEnv Env, MapInstance Map, GameData Data, Player Killer) On(string map, BattleConfig? battle = null, short baseLevel = 100)
    {
        var env = new RewardEnv(battle ?? TestData.Battle, map);
        var d = env.Data;
        var data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, MapDrops = _db.Value,
        };
        var killer = env.AddPlayer(30, 30, out _, baseLevel: baseLevel);
        return (env, env.Map, data, killer);
    }

    [Fact]
    public void TheIllusionMapsAreRead()
    {
        var drops = _db.Value.Find("tur_d03_i")!;
        Assert.Empty(drops.Globals);
        var own = drops.Specific[Mob("ILL_ASSULTER").Id];
        Assert.Contains(own.Values, d => d.ItemId == IllusionStone && d.StealProtected);
        Assert.Contains(own.Values, d => d.Options is { Name: "ILL_PHYSIC_NORMAL" });
        Assert.Null(_db.Value.Find("prt_fild08"));
    }

    [Fact]
    public void AMapThatIsNotHereIsLeftOut() =>
        Assert.Empty(MapDropDb.Load(TestData.Paths, TestData.Items, TestData.Mobs, _options.Value, m => m == "nowhere").Maps);

    [Fact]
    public void AMonsterOfTheMapDropsItsEntries()
    {
        var mob = Mob("ILL_ASSULTER");
        var (env, map, data, p) = On("tur_d03_i", baseLevel: (short)mob.Level);
        var own = _db.Value.Find("tur_d03_i")!.Specific[mob.Id].Values.ToArray();
        // its own drops do not fall (9999 of 10000); of the map's entries only the stone: rate - 1 of 100000
        var rolls = Enumerable.Repeat(9999, mob.Drops.Count(d => d.ItemId != 0)).Concat(own.Select(d => d.ItemId == IllusionStone ? d.Rate - 1 : 99999)).ToArray();
        env.Run(() => MobRewards.Distribute(map, mob, mob.Level, 25, 25, [(p, 1)], data, p, new ScriptedRandom(rolls)));
        var item = Assert.Single(env.Run(() => map.Units.OfType<FloorItem>().ToList()));
        Assert.Equal(IllusionStone, item.Item.NameId);
    }

    [Fact]
    public void TheRateIsOf100000AndNotRaisedByTheItemRates()
    {
        var battle = BattleConfig.Load(TestData.Paths);
        battle.Set("item_rate_etc", "10000");
        var mob = Mob("ILL_ASSULTER");
        var (env, map, data, p) = On("tur_d03_i", battle, (short)mob.Level);
        var own = _db.Value.Find("tur_d03_i")!.Specific[mob.Id].Values.ToArray();
        int[] Rolls(int stone) => Enumerable.Repeat(9999, mob.Drops.Count(d => d.ItemId != 0)).Concat(own.Select(d => d.ItemId == IllusionStone ? stone : 99999)).ToArray();
        var rate = own.Single(d => d.ItemId == IllusionStone).Rate;
        // every normal drop of 100 % and more falls whatever is rolled, so only the stone is counted
        int Stones() => env.Run(() => map.Units.OfType<FloorItem>().Count(f => f.Item.NameId == IllusionStone));
        env.Run(() => MobRewards.Distribute(map, mob, mob.Level, 25, 25, [(p, 1)], data, p, new ScriptedRandom(Rolls(rate))));
        Assert.Equal(0, Stones());
        battle.Set(BattleConfig.MapDropRate, "1000"); // ro_server's own setting: ten times
        env.Run(() => MobRewards.Distribute(map, mob, mob.Level, 25, 25, [(p, 1)], data, p, new ScriptedRandom(Rolls(10 * rate - 1))));
        Assert.Equal(1, Stones());
    }

    /// <summary>The added drop is rolled first; the monster's own rolls are the highest, the cells the first.</summary>
    private sealed class FirstRoll(int first) : IBattleRandom
    {
        private bool _done;
        public int Next(int n)
        {
            if (_done) return n == 10000 ? 9999 : 0;
            _done = true;
            Assert.Equal(10000, n);
            return first;
        }
    }

    [Theory]
    [InlineData(70, null, 70)] // rathena: the script's rate as it is (mob.cpp:3273-3312), whatever item_rate_* are
    [InlineData(70, "100", 70)] // @droprate 1
    [InlineData(70, "1000", 700)] // @droprate 10
    [InlineData(70, "100000", 10000)] // @droprate 1000: 100 % at most
    [InlineData(-10, null, 1001)] // times the monster's level / 10, and 1: 10 * 1000 / 10 + 1
    [InlineData(-10, "200", 2002)]
    public void WhatAWornItemAddsFollowsTheDropCommandOnly(int scriptRate, string? own, int expected)
    {
        const int stone = 6151; // Peice_Of_Great_Bradium: falls only for who wears the ring 2796 or 2797 of the Warlock change
        var battle = BattleConfig.Load(TestData.Paths);
        battle.Set("item_rate_etc", "10000");
        if (own is not null) Assert.True(battle.Set("bonus_drop_rate", own));
        var mob = Mob("PORING");
        var (env, map, data, p) = On("prt_fild08", battle);
        p.Character.JobLevel = 10; // the last one: a level-up would work the status out again, without the bonuses put in here
        AddDrop[] forms = [new(stone, 0, -1, -mob.Id, scriptRate), new(stone, 0, -1, mob.Race, scriptRate), new(stone, 0, (int)mob.Class, -1, scriptRate)];
        foreach (var form in forms) // bAddMonsterIdDropItem, bAddMonsterDropItem, bAddClassDropItem
        {
            p.Status.Bonus.AddDrops.Clear();
            p.Status.Bonus.AddDrops.Add(form);
            int Stones() => env.Run(() => map.Units.OfType<FloorItem>().Count(f => f.Item.NameId == stone));
            int Added(int roll)
            {
                var before = Stones();
                env.Run(() => MobRewards.Distribute(map, mob, 1000, 25, 25, [(p, 1)], data, p, new FirstRoll(roll)));
                return Stones() - before;
            }
            Assert.Equal(1, Added(expected - 1));
            if (expected < 10000) Assert.Equal(0, Added(expected));
        }
    }

    [Fact]
    public void ADropWithARandomOptionGroupHasOptions()
    {
        var mob = Mob("ILL_ASSULTER");
        var (env, map, data, p) = On("tur_d03_i", baseLevel: (short)mob.Level);
        var own = _db.Value.Find("tur_d03_i")!.Specific[mob.Id].Values.ToArray();
        var rolls = Enumerable.Repeat(9999, mob.Drops.Count(d => d.ItemId != 0)).Concat(own.Select(d => d.Options is null ? 99999 : 0)).ToArray();
        env.Run(() => MobRewards.Distribute(map, mob, mob.Level, 25, 25, [(p, 1)], data, p, new ScriptedRandom(rolls)));
        var item = env.Run(() => map.Units.OfType<FloorItem>().First());
        Assert.Contains(item.Item.Options, o => o.Id != 0);
    }

    [Fact]
    public void MobDbDropsHaveTheirRandomOptionGroupToo()
    {
        var mobs = MobDb.Load(TestData.Paths, TestData.Items, TestData.Battle, _options.Value);
        Assert.Contains(mobs.All.SelectMany(m => m.Drops), d => d.Options is not null);
        Assert.DoesNotContain(TestData.Mobs.All.SelectMany(m => m.Drops), d => d.Options is not null); // loaded without the groups
    }

    [Fact]
    public void BubbleGumRaisesTheDropRate()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out _);
        var poring = TestData.Mobs.Get(1002)!;
        Assert.Equal(100, MobRewards.GetDropRate(p, poring, 100, 100, env.Data.Battle));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, 258 /* SC_ITEMBOOST */, 100, 100, 60000));
        Assert.Equal(200, MobRewards.GetDropRate(p, poring, 100, 100, env.Data.Battle)); // 100 + 100 %
    }

    [Fact]
    public void OneServerMayHaveBattleSettingsOfItsOwn() // BattleConf in conf/ro_server.json
    {
        var battle = BattleConfig.Load(TestData.Paths, new Dictionary<string, string> { ["mob_count_rate"] = "300", ["max_aspd"] = "193", ["no_such_name"] = "1" });
        Assert.Equal(300, battle.Get("mob_count_rate", 0));
        Assert.Equal((2000 - 1930) * 2, battle.Get("max_aspd", 0)); // adjusted like the values of the files (battle.cpp:8966)
        Assert.Equal(100, TestData.Battle.Get("mob_count_rate", 0));
        var maps = new Dictionary<string, MapCells> { ["prt_fild08"] = TestData.Grid(Enumerable.Repeat(new string('.', 400), 400).ToArray()) };
        List<int> Amounts(BattleConfig conf) => NpcFiles.Spawns(TestData.Paths, ["npc/re/mobs/fields/prontera.txt"], TestData.Mobs, maps, conf).Select(s => s.Amount).ToList();
        var usual = Amounts(TestData.Battle);
        Assert.Contains(usual, n => n > 1);
        Assert.Equal(usual.Select(n => n > 1 ? n * 3 : n), Amounts(battle)); // a single monster (boss, quest) stays alone (npc.cpp:5340-5343)
    }

    [Fact]
    public void ATreasureBoxHasItsOwnRate()
    {
        var battle = BattleConfig.Load(TestData.Paths);
        battle.Set("item_rate_treasure", "50");
        battle.Set("item_rate_equip", "1000");
        battle.Set("item_rate_etc", "1000");
        var box = TestData.Mobs.All.First(m => m.Race2.Contains(9) && m.Drops.Any(d => d.ItemId != 0 && d.Rate is > 100 and < 5000)); // RC2_TREASURE
        var drop = box.Drops.First(d => d.ItemId != 0 && d.Rate is > 100 and < 5000);
        Assert.Equal(drop.Rate / 2, MobRewards.AdjustedDropRate(box, drop, TestData.Items.Get(drop.ItemId)!, battle));
    }
}
