// Skill catalysts for players outside GM group 99 (rathena src/map/skill.cpp skill_consume_requirement 9593-9730,
// skill_castend_nodamage_id 4621-4622, skills/mage/stonecurse.cpp, commit 1c33058): a Stone Curse that lands takes a
// Red Gemstone; one that fails at level 6-10 keeps it (SKILL_NOCONSUME_REQ). Found in the ro_client acceptance run,
// where a non-GM mage's successful Stone Curse left the gem in the bag.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class SkillCatalystTests
{
    private const int RedGemstone = 716;

    private static int Gems(Player p) => p.Inventory.Where(i => i.NameId == RedGemstone).Sum(i => i.Amount);

    [Fact]
    public void StoneCurseTakesTheGemOnlyWhenItLands()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 2 /* JOB_MAGE */, baseLv: 60, intStat: 50, dex: 50);
        env.Learn(p, SkillIds.MG_STONECURSE, 10);
        p.Inventory.Add(new InventoryItem { Index = 3, NameId = RedGemstone, Amount = 20, Identify = true });
        p.Status.Weight += 20 * env.Data.Items.Get(RedGemstone)!.Weight;
        int landed = 0, failed = 0;
        for (var i = 0; i < 12 && (landed == 0 || failed == 0); i++)
        {
            var poring = env.AddMob("PORING", 12, 10);
            var before = Gems(p);
            client.Clear();
            Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, poring.Id, SkillIds.MG_STONECURSE, 10)));
            env.Advance(3000);
            if (client.Of<ZcUseSkill>().Any(u => u.SkillId == SkillIds.MG_STONECURSE))
            {
                landed++;
                Assert.Equal(before - 1, Gems(p));
            }
            else
            {
                failed++;
                Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == SkillIds.MG_STONECURSE);
                Assert.Equal(before, Gems(p)); // level 6-10 keeps the gem
            }
            env.Run(() => env.Map.Remove(poring, VanishType.OutOfSight));
            env.Advance(5000);
        }
        Assert.True(landed > 0);
    }

    [Fact]
    public void AquaBenedictaNeedsWaterAndTurnsAnEmptyBottleIntoHolyWater()
    {
        // db/re/skill_db.yml AL_HOLYWATER: State Water, no ItemCost; holywater.cpp: skill_produce_mix takes the
        // produce_db Empty Bottle. Found in the acceptance run: Holy Water came from nothing on a grass cell.
        const int EmptyBottle = 713, HolyWater = 523;
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4 /* JOB_ACOLYTE */, baseLv: 50);
        env.Learn(p, SkillIds.AL_HOLYWATER, 1);
        p.Inventory.Add(new InventoryItem { Index = 3, NameId = EmptyBottle, Amount = 2, Identify = true });

        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, SkillIds.AL_HOLYWATER, 1))); // not in water
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == SkillIds.AL_HOLYWATER);

        env.Map.Cells.SetCell(10, 10, MapCells.CellWater, true);
        env.Advance(2000);
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, SkillIds.AL_HOLYWATER, 1)));
        env.Advance(3000);
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == EmptyBottle).Amount);
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == HolyWater).Amount);
    }
}
