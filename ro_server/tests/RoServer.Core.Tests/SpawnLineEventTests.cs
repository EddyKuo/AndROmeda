// The event label of a spawn line in the NPC files: read by npc_parse_mob (src/map/npc.cpp:5240-5246), its quotes taken off
// by mob_parse_dataset (src/map/mob.cpp:446-452), given to every monster of the line by mob_spawn_dataset (mob.cpp:484-485)
// (commit 1c33058). Found live: ten Deranged Adventurers on pay_d03_i fell and no Wizard of the Truth came
// (npc/re/mobs/dungeons/pay_dun.txt:172, 197-214); the bosses of the other illusion maps and of lhz_dun_n are called alike.
using System.Text;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Tests;

public sealed class SpawnLineEventTests
{
    private static (MobWarpTests.Env Env, Mob Md, List<GameEvent> Events) Line(string rest)
    {
        var file = Path.GetTempFileName();
        SpawnData line;
        try
        {
            File.WriteAllText(file, $"src,20,20\tmonster\tPoring\t1002,1,60000{rest}\n", Encoding.Latin1);
            line = Assert.Single(NpcFiles.SpawnsInFile(file, "test.txt", TestData.Mobs, new MobWarpTests.Env(mobWarp: 0).Data.Maps, TestData.Battle));
        }
        finally { File.Delete(file); }
        var env = new MobWarpTests.Env(mobWarp: 0, spawns: [line]);
        env.Run(env.Src, () => Spawner.SpawnAll(env.Src, env.Data, env.World.NewUnitId));
        var events = new List<GameEvent>();
        env.Src.RaiseEvent = events.Add;
        return (env, Assert.Single(env.Src.LineMobs), events);
    }

    [Theory]
    [InlineData(",0,\"boss_caller::OnMobDead\"", "boss_caller::OnMobDead")]
    [InlineData(",0,boss_caller::OnMobDead", "boss_caller::OnMobDead")]
    [InlineData(",0", "")]
    [InlineData(",0,0", "")] // shorter than four characters: no label
    public void AMonsterOfALineTellsTheLinesLabelAtEveryDeath(string rest, string label)
    {
        var (env, md, events) = Line(rest);
        Assert.Equal(label, md.NpcEvent);
        var killer = MobWarpTests.AddPlayer(env, env.Src, 24, 22);
        for (var death = 1; death <= 2; death++)
        {
            env.Run(env.Src, () => Combat.MobDead(env.Src, md, killer));
            var told = events.OfType<MonsterEventDied>().Select(e => (e.Event, e.CharId, e.MobId)).ToList();
            Assert.Equal(label.Length > 0 ? Enumerable.Repeat((label, killer.CharId, 1002), death) : [], told);
            env.Advance(61_000); // it comes back, with its label
            Assert.False(md.IsDead);
        }
    }
}
