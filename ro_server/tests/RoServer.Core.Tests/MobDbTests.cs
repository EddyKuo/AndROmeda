// mob_db.yml and the monster spawn lines, against values worked out by hand
// from upstream/rathena/db/re/mob_db.yml and npc/re/mobs/fields/prontera.txt.
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed class MobDbTests
{
    [Fact]
    public void PoringHasTheDatabaseValuesAfterStatusCalcMisc()
    {
        var m = TestData.Mobs.Get(1002)!;
        Assert.Same(m, TestData.Mobs.Get("PORING"));
        Assert.Equal(("Poring", 1, 55, 150L, 40L), (m.Name, m.Level, m.Status.MaxHp, m.BaseExp, m.JobExp));
        Assert.Equal(MobMode.CanMove | MobMode.Looter | MobMode.CanAttack, m.Mode); // Ai 02 = 0x83
        Assert.Equal((0, 1), (m.Status.Rhw.Atk, m.Status.Rhw.Atk2));         // 1*80/100, 1*120/100
        Assert.Equal(1 + 6 + 150, m.Status.Hit);
        Assert.Equal(1 + 1 + 100, m.Status.Flee);                             // Agi not set: 1
        Assert.Equal((1, 0), (m.Status.Def2, m.Status.Mdef2));                // (1+1)/2, (0+1)/4
        Assert.Equal(1 + 6, m.Status.Batk);                                   // str + level
        Assert.Equal((0, 0), (m.Status.Cri, m.Status.Flee2));                 // enable_critical / enable_perfect_flee are PC only
        Assert.Equal((1, 10, 12), (m.Status.Rhw.Range, m.ViewRange, m.ChaseRange));
        Assert.Equal((1, 3, 1), (m.Status.Size, m.Race, m.Element));          // Medium, Plant, Water
        Assert.Equal((400, 1872, 672, 480), (m.Status.Speed, m.Status.Adelay, m.Status.Amotion, m.Status.Dmotion));
        Assert.Equal(8, m.Drops.Count);
        Assert.Equal(new MobDrop(909, 7000, false), m.Drops[0]);              // Jellopy
        Assert.True(m.Drops[7].StealProtected);                              // Poring_Card
        Assert.False(m.IsBoss);
        Assert.True(TestData.Mobs.Get("BAPHOMET")!.IsMvp);
        Assert.True(TestData.Mobs.Count > 2000);
    }

    [Fact]
    public void SpawnLinesFollowNpcParseMob()
    {
        var files = NpcFiles.List(TestData.Paths);
        Assert.Contains("npc/re/mobs/fields/prontera.txt", files);
        Assert.Contains("npc/re/warps/cities/prontera.txt", files);
        var spawns = NpcFiles.Spawns(TestData.Paths, ["npc/re/mobs/fields/prontera.txt"], TestData.Mobs, TestData.Maps, TestData.Battle);
        var fild08 = spawns.Where(s => s.Map == "prt_fild08" && s.MobId == 1002).ToList();
        Assert.Equal((-1, -1, 0, 0, 20, 5000), (fild08[0].X, fild08[0].Y, fild08[0].Xs, fild08[0].Ys, fild08[0].Amount, fild08[0].Delay1));
        Assert.Equal((305, 233, 10, 10, 2, 15000, 0), (fild08[1].X, fild08[1].Y, fild08[1].Xs, fild08[1].Ys, fild08[1].Amount, fild08[1].Delay1, fild08[1].Delay2));
        Assert.Equal("Poring", fild08[0].Name);
        var all = NpcFiles.Spawns(TestData.Paths, files, TestData.Mobs, TestData.Maps, TestData.Battle);
        Assert.True(all.Count > 3000, $"{all.Count} spawn lines");
    }

    [Fact]
    public void TopLevelSkipsCommentsAndScriptBodies()
    {
        const string text = "/* prt_fild08,0,0\tmonster\tX\t1002,1\n*/\nprontera,1,1,0\tscript\tA\t-1,{\n\tif (1) {\nfoo\tmonster\tY\t1002,1\n\t}\n}\nprt_fild08,0,0\tmonster\tZ\t1002,1 // c\n";
        var words = NpcFiles.TopLevel(text).ToList();
        Assert.Equal(["script", "monster"], words.Select(w => w.W2));
        Assert.Equal("1002,1 ", words[1].W4);
    }
}
