// The thief quest skills (rathena src/map/skills/thief/stonefling.cpp, findstone.cpp, backslide.cpp, sandattack.cpp,
// commit 1c33058). Found in the acceptance run: a thief who learned Stone Fling from Alcouskou got
// ZC_ACK_TOUSESKILL (cause 0) back after the stone and SP were spent, because no skill class handled the id.
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class ThiefQuestSkillTests
{
    private static Player Thief(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 6, baseLv: 50);
        p.Character.JobLevel = 40;
        foreach (var id in new[] { ThiefQuestSkills.TF_SPRINKLESAND, ThiefQuestSkills.TF_BACKSLIDING, ThiefQuestSkills.TF_PICKSTONE,
                     ThiefQuestSkills.TF_THROWSTONE })
            env.Learn(p, id, 1);
        p.Character.Sp = p.Character.MaxSp = 200;
        return p;
    }

    private static int Stones(Player p) => p.Inventory.Where(i => i.NameId == 7049).Sum(i => i.Amount);

    [Fact]
    public void StoneFlingHitsAndUsesOneStone()
    {
        var env = new SkillEnv();
        var p = Thief(env, 10, 10, out var client);
        env.Run(() => InventoryOps.Add(p, env.Data, new InventoryItem { NameId = 7049, Identify = true }, 3));
        var mob = env.AddMob("PORING", 13, 10);
        var hp = mob.Hp;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, ThiefQuestSkills.TF_THROWSTONE, 1, mob.Id)));
        env.Advance(1000); // the hit lands after the attack motion
        Assert.Contains(client.Of<ZcNotifySkill>(), d => d.SkillId == ThiefQuestSkills.TF_THROWSTONE && d.TargetId == mob.Id);
        Assert.DoesNotContain(client.Of<ZcAckTouseskill>(), a => a.SkillId == ThiefQuestSkills.TF_THROWSTONE);
        Assert.True(mob.Hp < hp);
        Assert.Equal(2, Stones(p)); // ItemCost Stone x1
    }

    [Fact]
    public void FindStonePutsAStoneInTheBag()
    {
        var env = new SkillEnv();
        var p = Thief(env, 10, 10, out _);
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, ThiefQuestSkills.TF_PICKSTONE, 1, p.Id)));
        env.Advance(1000); // CastTime 500
        Assert.Equal(1, Stones(p));
    }

    [Fact]
    public void BackSlideMovesFiveCellsAwayFromTheWayItFaces()
    {
        var env = new SkillEnv();
        var p = Thief(env, 20, 20, out _);
        env.Run(() => p.SetDirection(World.Dir.North, 0));
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, ThiefQuestSkills.TF_BACKSLIDING, 1, p.Id)));
        env.Advance(10);
        Assert.Equal((20, 15), (p.X, p.Y)); // facing north (+y), pushed back to the south
    }
}
