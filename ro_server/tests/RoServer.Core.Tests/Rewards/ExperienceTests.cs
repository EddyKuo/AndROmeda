using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Rewards;

public sealed class ExperienceTests
{
    private static BattleConfig Config(params (string Key, int Value)[] values) =>
        BattleConfig.FromValues(values.ToDictionary(v => v.Key, v => v.Value));

    [Fact]
    public void NoviceExpTableMatchesJobExpYml()
    {
        // db/re/job_exp.yml: the first BaseExp block (Novice ...) and the Novice JobExp block.
        var novice = TestData.Jobs.Get(0)!;
        Assert.Equal(99, novice.MaxBaseLevel);
        Assert.Equal(10, novice.MaxJobLevel);
        Assert.Equal(new long[] { 548, 894, 1486 }, novice.BaseExp[..3]);
        Assert.Equal(new long[] { 10, 18, 28 }, novice.JobExp[..3]);
    }

    [Fact]
    public void StatPointTableGivesTheDifferenceBetweenLevels()
    {
        // db/re/statpoint.yml: 1 -> 48, 2 -> 51, 5 -> 60, 6 -> 64.
        var sp = TestData.StatPoints;
        Assert.Equal(48u, sp.TablePoint(1));
        Assert.Equal(3u, sp.StatusPointGain(1));
        Assert.Equal(4u, sp.StatusPointGain(5));
        Assert.Equal(0u, sp.StatusPointGain(JobInfo.MaxLevel)); // nothing past MAX_LEVEL
        // The formula rathena uses without a table: + (level - 1 + 15) / 5 per level up to 200.
        var formula = StatPointDb.Formula();
        Assert.Equal(48u + 3, formula.TablePoint(2));
        Assert.Equal(0u, formula.TraitTablePoint(200));
        Assert.Equal(3u, formula.TraitTablePoint(201)); // (1 * 3) + (1 / 5 * 4)
    }

    [Fact]
    public void BaseLevelUpGivesStatusPointsHealsAndNotifies()
    {
        var env = new RewardEnv(Config());
        var p = env.AddPlayer(20, 20, out var client, baseLevel: 5);
        p.Character.Hp = 1;
        env.Run(() => Experience.Gain(p, env.Data, 3152, 0)); // exactly the Novice 5 -> 6 requirement
        var c = p.Character;
        Assert.Equal(6, c.BaseLevel);
        Assert.Equal(0, c.BaseExp);
        Assert.Equal(48 + 4, c.StatusPoint); // statpoint.yml 5: 60, 6: 64
        Assert.Equal(c.MaxHp, c.Hp);          // status_percent_heal(sd, 100, 100)
        Assert.Contains(client.Of<ZcParChange>(), x => x.VarId == Sp.StatusPoint && x.Count == 52);
        Assert.Contains(client.Of<ZcParChange>(), x => x.VarId == Sp.BaseLevel && x.Count == 6);
        Assert.Contains(client.Of<ZcLonglongparChange>(), x => x.VarId == Sp.BaseExp && x.Amount == 0);
        Assert.Contains(client.Of<ZcLonglongparChange>(), x => x.VarId == Sp.NextBaseExp && x.Amount == TestData.Jobs.Get(0)!.BaseExp[5]);
        Assert.Contains(client.Of<ZcNotifyEffect>(), x => x.Aid == p.Id && x.EffectId == 0);
        var shown = Assert.Single(client.Of<ZcNotifyExp2>());
        Assert.Equal((3152L, Sp.BaseExp, (ushort)0), (shown.Amount, shown.VarId, shown.ExpType));
    }

    [Fact]
    public void JobLevelUpGivesASkillPoint()
    {
        var env = new RewardEnv(Config());
        var p = env.AddPlayer(20, 20, out var client);
        env.Run(() => Experience.Gain(p, env.Data, 0, 12));
        Assert.Equal(2, p.Character.JobLevel);
        Assert.Equal(2, p.Character.JobExp);
        Assert.Equal(1, p.Character.SkillPoint);
        Assert.Contains(client.Of<ZcParChange>(), x => x.VarId == Sp.SkillPoint && x.Count == 1);
        Assert.Contains(client.Of<ZcParChange>(), x => x.VarId == Sp.JobLevel && x.Count == 2);
        Assert.Contains(client.Of<ZcNotifyEffect>(), x => x.EffectId == 1);
        Assert.DoesNotContain(client.Of<ZcNotifyEffect>(), x => x.EffectId == 0);
    }

    [Fact]
    public void WithoutMultiLevelUpTheOverflowStopsBelowTheNextLevel()
    {
        var env = new RewardEnv(Config(("multi_level_up", 0)));
        var p = env.AddPlayer(20, 20, out _);
        env.Run(() => Experience.Gain(p, env.Data, 548 + 894 + 10, 0));
        Assert.Equal(2, p.Character.BaseLevel);
        Assert.Equal(547, p.Character.BaseExp); // next - 1 of the level just left
        Assert.Equal(51, p.Character.StatusPoint);
    }

    [Fact]
    public void MultiLevelUpTakesSeveralLevelsFromOneGain()
    {
        var env = new RewardEnv(Config(("multi_level_up", 1)));
        var p = env.AddPlayer(20, 20, out var client);
        env.Run(() => Experience.Gain(p, env.Data, 548 + 894 + 10, 10 + 18 + 1));
        Assert.Equal(3, p.Character.BaseLevel);
        Assert.Equal(10, p.Character.BaseExp);
        Assert.Equal(48 + 3 + 3, p.Character.StatusPoint); // 1->2 and 2->3 each give 3
        Assert.Equal(3, p.Character.JobLevel);
        Assert.Equal(1, p.Character.JobExp);
        Assert.Equal(2, p.Character.SkillPoint);
        Assert.Single(client.Of<ZcNotifyEffect>(), x => x.EffectId == 0); // one effect per check, not per level
    }

    [Fact]
    public void MaxLevelCapsExpAtTheMaxLevelLimit()
    {
        var env = new RewardEnv(Config(("multi_level_up", 1)));
        var p = env.AddPlayer(20, 20, out var client, baseLevel: 98, jobLevel: 10);
        env.Run(() => Experience.Gain(p, env.Data, 1_000_000_000_000, 5));
        Assert.Equal(99, p.Character.BaseLevel);
        Assert.Equal(Experience.MaxLevelBaseExp, p.Character.BaseExp);
        Assert.Equal(5, p.Character.JobExp); // job 10 is the Novice maximum: exp kept, no level
        Assert.Equal(10, p.Character.JobLevel);
        Assert.True(Experience.IsMaxBaseLevel(p, env.Data));
        Assert.Equal(Experience.MaxLevelBaseExp, Experience.NextBaseExp(p, env.Data));

        client.Clear();
        env.Run(() => Experience.Gain(p, env.Data, 500, 0));
        Assert.Equal(Experience.MaxLevelBaseExp, p.Character.BaseExp);
        Assert.Equal(0, Assert.Single(client.Of<ZcNotifyExp2>()).Amount); // flag&4 shows 0 at max level
    }

    [Fact]
    public void NoExpWhenNotOnTheMapOrDead()
    {
        var env = new RewardEnv(Config());
        var p = env.AddPlayer(20, 20, out var client);
        p.Character.Hp = 0;
        env.Run(() => Experience.Gain(p, env.Data, 100, 100));
        Assert.Equal(0, p.Character.BaseExp);
        Assert.Empty(client.Of<ZcNotifyExp2>());
    }

    [Fact]
    public void DeathPenaltyTakesAShareOfTheNextLevel()
    {
        // death_penalty_type 1, base/job 100 = 1 % of the exp needed for the next level (conf/battle/exp.conf).
        var env = new RewardEnv(Config(("death_penalty_type", 1), ("death_penalty_base", 100), ("death_penalty_job", 100)));
        var sword = env.AddPlayer(20, 20, out var client, job: 1, baseLevel: 10, jobLevel: 5); // JOB_SWORDMAN
        sword.Character.BaseExp = 1000;
        sword.Character.JobExp = 50;
        var nextBase = Experience.NextBaseExp(sword, env.Data);
        var nextJob = Experience.NextJobExp(sword, env.Data);
        var (b, j) = env.Run(() => Experience.DeathPenalty(sword, env.Data));
        Assert.Equal(Math.Min(1000, (long)(nextBase * 0.01)), b);
        Assert.Equal(Math.Min(50, (long)(nextJob * 0.01)), j);
        Assert.Equal(1000 - b, sword.Character.BaseExp);
        Assert.Contains(client.Of<ZcNotifyExp2>(), x => x.VarId == Sp.BaseExp && x.Amount == -b);

        var novice = env.AddPlayer(22, 20, out _, baseLevel: 10);
        novice.Character.BaseExp = 1000;
        Assert.Equal((0L, 0L), env.Run(() => Experience.DeathPenalty(novice, env.Data))); // novices lose nothing
    }

    [Fact]
    public void InsuranceIsUsedInsteadOfTheExpPenalty()
    {
        var env = new RewardEnv(Config(("death_penalty_type", 1), ("death_penalty_base", 100), ("death_penalty_job", 100)));
        var p = env.AddPlayer(20, 20, out _, job: 1, baseLevel: 10, jobLevel: 5);
        p.Character.BaseExp = 1000;
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = Experience.ItemIdNewInsurance }, 1)));
        Assert.Equal((0L, 0L), env.Run(() => Experience.DeathPenalty(p, env.Data)));
        Assert.Equal(1000, p.Character.BaseExp);
        Assert.Equal(0, InventoryOps.Count(p, Experience.ItemIdNewInsurance));
    }
}
