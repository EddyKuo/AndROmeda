using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Rewards;

public sealed class MobRewardTests
{
    private static MobData Poring => TestData.Mobs.Get(1002)!;

    [Theory]
    // db/re/level_penalty.yml Exp: listed points, gaps take the nearer value towards 0, 100 at the centre.
    [InlineData(PenaltyType.Exp, 0, 100)]
    [InlineData(PenaltyType.Exp, 2, 100)]
    [InlineData(PenaltyType.Exp, 3, 105)]
    [InlineData(PenaltyType.Exp, 10, 140)]
    [InlineData(PenaltyType.Exp, 15, 115)]
    [InlineData(PenaltyType.Exp, 16, 40)]
    [InlineData(PenaltyType.Exp, 50, 40)]
    [InlineData(PenaltyType.Exp, -5, 100)]
    [InlineData(PenaltyType.Exp, -6, 95)]
    [InlineData(PenaltyType.Exp, -9, 95)]
    [InlineData(PenaltyType.Exp, -31, 10)]
    [InlineData(PenaltyType.Exp, -200, 10)]
    // Drop
    [InlineData(PenaltyType.Drop, 3, 100)]
    [InlineData(PenaltyType.Drop, 4, 90)]
    [InlineData(PenaltyType.Drop, -9, 80)]
    [InlineData(PenaltyType.Drop, 16, 50)]
    [InlineData(PenaltyType.Drop, -30, 50)]
    // No Mvp_Exp / Mvp_Drop entries in the Renewal file: unchanged.
    [InlineData(PenaltyType.MvpExp, 30, 100)]
    public void RenewalLevelPenalty(PenaltyType type, int monsterMinusPlayer, int rate) =>
        Assert.Equal(rate, TestData.LevelPenalty.Rate(type, monsterMinusPlayer));

    [Theory]
    [InlineData(PenaltyType.Exp, MapFlags.NoRenewalExpPenalty)]
    [InlineData(PenaltyType.Drop, MapFlags.NoRenewalDropPenalty)]
    public void TheIllusionMapsHaveNoLevelPenalty(PenaltyType type, int flag)
    {
        // pc_level_penalty_mod (pc.cpp:13331): each flag is for its own kind, on the map the player stands on
        var env = new MobWarpTests.Env(mobWarp: 0);
        var sd = MobWarpTests.AddPlayer(env, env.Src, 24, 22);
        sd.Character.BaseLevel = 200;
        Assert.NotEqual(100, TestData.LevelPenalty.Mod(sd, type, Poring, 1));
        env.World.MapFlags.Values[("src", flag)] = 1;
        Assert.Equal(100, TestData.LevelPenalty.Mod(sd, type, Poring, 1));
        Assert.NotEqual(100, TestData.LevelPenalty.Mod(sd, type == PenaltyType.Exp ? PenaltyType.Drop : PenaltyType.Exp, Poring, 1));
    }

    [Fact]
    public void PoringDropRatesWithDefaultConfig()
    {
        // conf/battle/drops.conf: item_rate_* 100, item_drop_*_min 1 / max 10000, no logarithmic drops,
        // drop_rateincrease no, drops_by_luk 0, drop_rate_cap 9000. mob_drop_adjust leaves each rate
        // as is (rate * 100 / 100), the player branch of mob_getdroprate multiplies by 100 % and
        // only caps rates it raised, so the Renewal level penalty is the only change:
        //   player level 1 vs Poring level 1: difference 0 -> 100 %
        //   player level 10: difference -9 -> 80 % (the -7 entry), apply_rate(r, 80) = r * 80 / 100
        var env = new RewardEnv(TestData.Battle);
        var low = env.AddPlayer(20, 20, out _);
        var high = env.AddPlayer(21, 20, out _, baseLevel: 10);
        int[] raw = [7000, 100, 400, 1000, 500, 150, 20, 20]; // Jellopy, Knife_, Sticky_Mucus, Apple, Wing_Of_Fly, Apple, Unripe_Apple, Poring_Card
        int[] at80 = [5600, 80, 320, 800, 400, 120, 16, 16];
        Assert.Equal(raw, Poring.Drops.Select(d => d.Rate).ToArray());
        for (var i = 0; i < raw.Length; i++)
        {
            var drop = Poring.Drops[i];
            var rate = MobRewards.AdjustedDropRate(Poring, drop, TestData.Items.Get(drop.ItemId)!, env.Data.Battle);
            Assert.Equal(raw[i], rate);
            var modLow = env.Data.LevelPenalty.Mod(low, PenaltyType.Drop, Poring, Poring.Level);
            var modHigh = env.Data.LevelPenalty.Mod(high, PenaltyType.Drop, Poring, Poring.Level);
            Assert.Equal(raw[i], MobRewards.GetDropRate(low, Poring, rate, modLow, env.Data.Battle));
            Assert.Equal(at80[i], MobRewards.GetDropRate(high, Poring, rate, modHigh, env.Data.Battle));
        }
    }

    [Fact]
    public void DropRateRulesForRatesAndLimits()
    {
        var bc = BattleConfig.FromValues(new Dictionary<string, int> { ["item_rate_card"] = 300, ["item_drop_card_max"] = 50, ["drop_rate0item"] = 0 });
        var card = Poring.Drops[7];
        // 20 * 300 / 100 = 60, capped by item_drop_card_max 50
        Assert.Equal(50, MobRewards.AdjustedDropRate(Poring, card, TestData.Items.Get(card.ItemId)!, bc));
        // a 1 % penalty on 20 gives 0, raised to the 0.01 % floor unless drop_rate0item
        Assert.Equal(1, MobRewards.GetDropRate(null, Poring, 20, 1, bc));
        Assert.Equal(0, MobRewards.GetDropRate(null, Poring, 20, 1, BattleConfig.FromValues(new Dictionary<string, int> { ["drop_rate0item"] = 1 })));
        // over 100 % is cut to 10000
        Assert.Equal(10000, MobRewards.GetDropRate(null, Poring, 9000, 140, bc));
        // Logarithmic drops (Ishizu-Chan): 7000 * (5 - log10 7000) ^ (ln 2 / ln 5) + 0.5 with item_rate_common 200
        var log = BattleConfig.FromValues(new Dictionary<string, int> { ["item_logarithmic_drops"] = 1, ["item_rate_common"] = 200 });
        var expected = (int)(7000 * Math.Pow(5 - Math.Log10(7000), Math.Log(2.0) / Math.Log(5.0)) + 0.5);
        Assert.Equal(expected, MobRewards.AdjustedDropRate(Poring, Poring.Drops[0], TestData.Items.Get(Poring.Drops[0].ItemId)!, log));
    }

    [Fact]
    public void SoloPoringKillGivesExpAndDropsAfterTheTimer()
    {
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(30, 30, out var client);
        // rnd() % 10000 per drop in mob_db order: Jellopy 6999 < 7000 drops, Knife_ 100 >= 100 does not,
        // Sticky_Mucus 0 drops, Apple/Wing/Apple/Unripe 9999 do not, Poring_Card 19 < 20 drops.
        // Then each floor item rolls subx and suby (0 -> rnd_value(1, 4) = 1 -> 3).
        var rnd = new ScriptedRandom(6999, 100, 0, 9999, 9999, 9999, 9999, 19);
        env.Run(() => MobRewards.Distribute(env.Map, Poring, Poring.Level, 25, 25, [(p, 55)], env.Data, p, rnd));

        // Poring 150 / 40 exp, solo kill: share 1, level difference 0.
        Assert.Equal(150, p.Character.BaseExp);
        Assert.Equal(2, p.Character.JobLevel);         // job exp 40 >= 10
        Assert.Equal(9, p.Character.JobExp);           // multi_level_up: no -> capped at 10 - 1
        Assert.Contains(client.Of<ZcNotifyExp2>(), x => x.VarId == Sp.BaseExp && x.Amount == 150);

        // delay_battle_damage: yes -> the drop timer is due now and runs in the same pump.
        var items = env.Run(() => env.Map.Units.OfType<FloorItem>().OrderBy(f => f.Id).ToList());
        Assert.Equal([909, 938, 4001], items.Select(f => f.Item.NameId).ToArray()); // Jellopy, Sticky_Mucus, Poring_Card
        Assert.Equal((25, 25), (items[0].X, items[0].Y)); // centre
        Assert.Equal((26, 24), (items[1].X, items[1].Y)); // south-east
        Assert.Equal((24, 25), (items[2].X, items[2].Y)); // west
        Assert.All(items, f => Assert.Equal(p.CharId, f.FirstGetCharId));
        Assert.All(items, f => Assert.Equal((3, 3), (f.SubX, f.SubY)));
        Assert.Equal(env.Clock.NowMs + 3000, items[0].FirstGetTick);
        Assert.Equal(3, client.Of<ZcItemFallEntry>().Count());
    }

    [Fact]
    public void ExpIsSharedByDamageWithTheAttackerBonusAndLootGoesToTheTopDamage()
    {
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out _);
        var b = env.AddPlayer(31, 30, out _);
        // total 250: B hit first (100), A did 150. Exp share = dmg / total, +25 % per extra attacker:
        //   A: 0.6 * 1.25 = 0.75 -> 150 * 0.75 = 112.5 -> 112 base, 40 * 0.75 = 30 job
        //   B: 0.4 * 1.25 = 0.5  -> 75 base, 20 job
        // Loot priority: B gets 30 % of 250 = 75 extra as first attacker -> 175 > 150, so B is first.
        var rnd = new ScriptedRandom(0, 9999, 9999, 9999, 9999, 9999, 9999, 9999); // only Jellopy drops
        env.Run(() => MobRewards.Distribute(env.Map, Poring, Poring.Level, 25, 25, [(b, 100), (a, 150)], env.Data, a, rnd));
        Assert.Equal(112, a.Character.BaseExp);
        Assert.Equal(75, b.Character.BaseExp);
        Assert.Equal(2, a.Character.JobLevel);
        var item = Assert.Single(env.Run(() => env.Map.Units.OfType<FloorItem>().ToList()));
        Assert.Equal((b.CharId, a.CharId, 0), (item.FirstGetCharId, item.SecondGetCharId, item.ThirdGetCharId));
    }

    [Fact]
    public void HigherLevelPlayersGetLessExp()
    {
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(30, 30, out _, baseLevel: 10);
        env.Run(() => MobRewards.Distribute(env.Map, Poring, Poring.Level, 25, 25, [(p, 55)], env.Data, p, new ScriptedRandom(Enumerable.Repeat(9999, 8).ToArray())));
        Assert.Equal(150 * 95 / 100, p.Character.BaseExp); // difference -9 -> 95 %
    }

    [Fact]
    public void PlayersOnAnotherMapOrDeadGetNothing()
    {
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(30, 30, out _);
        var dead = env.AddPlayer(31, 30, out _);
        dead.Character.Hp = 0;
        env.Run(() => MobRewards.Distribute(env.Map, Poring, Poring.Level, 25, 25, [(dead, 50), (p, 5)], env.Data, p, new ScriptedRandom(Enumerable.Repeat(9999, 8).ToArray())));
        Assert.Equal(0, dead.Character.BaseExp);
        // p did 5 of 55; two attackers on the map count for the bonus: 5/55 * 1.25 * 150 = 17.04
        Assert.Equal(17, p.Character.BaseExp);
    }
}
