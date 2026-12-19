// dynamic_mobs (World/MapInstance.DynamicMobs.cs). rathena 1c33058: npc_parse_mob keeps a map's lines in its moblist
// (npc.cpp:5390-5406); the first player's clif_parse_LoadEndAck runs map_spawnmobs (clif.cpp:10804-10805), the last
// player's unit_remove_map runs map_removemobs (unit.cpp:3716-3717), which removes the monsters mob_remove_delay later
// (map.cpp:3004-3096). conf/battle/monster.conf:252-260: dynamic_mobs yes, mob_remove_damaged yes, mob_remove_delay 300000.
using RoServer.Core.Battle;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Tests.Mobs;

public sealed class DynamicMobsTests
{
    private static MobEnv Start(IReadOnlyDictionary<string, string>? battle = null, params Data.SpawnData[] lines)
    {
        var env = new MobEnv(lines, battle: battle, startAi: false);
        env.Run(() => Spawner.StartMap(env.Map, env.Data, env.NewId));
        return env;
    }

    private static List<Mob> MobsOnMap(MobEnv env) => env.Run(() => env.Map.Units.OfType<Mob>().ToList());

    [Fact]
    public void TheMonstersComeWithTheFirstPlayer()
    {
        var env = Start(null, MobEnv.Line(1002, 30, 30, 5, 5, 3));
        Assert.Empty(MobsOnMap(env));
        Assert.Empty(env.Map.LineMobs);
        Assert.Equal(0, env.Map.Users);

        env.AddPlayer(20, 20, out _);
        Assert.Equal(1, env.Map.Users);
        Assert.Equal(3, MobsOnMap(env).Count);
        env.AddPlayer(21, 20, out _); // only the first player spawns them
        Assert.Equal(3, MobsOnMap(env).Count);
        Assert.Equal(2, env.Map.Users);
    }

    [Fact]
    public void TheFirstPlayerSeesTheNewMonstersInItsAreaPacketsOnly()
    {
        // map_spawnmobs runs before map_addblock(sd): the monsters' clif_spawn reaches nobody, clif_getareachar shows them
        var env = Start(null, MobEnv.Line(1002, 22, 20, 1, 1, 1));
        env.AddPlayer(20, 20, out var client);
        var mob = Assert.Single(MobsOnMap(env));
        Assert.Single(client.Sent.OfType<Protocol.ZcNotifyStandentry>(), e => e.Aid == (uint)mob.Id);
        Assert.DoesNotContain(client.Sent.OfType<Protocol.ZcNotifyNewentry>(), e => e.Aid == (uint)mob.Id);
    }

    [Fact]
    public void TheLastPlayerLeavingRemovesThemAfterMobRemoveDelay()
    {
        var env = Start(null, MobEnv.Line(1002, 30, 30, 5, 5, 3));
        var p = env.AddPlayer(20, 20, out _);
        var first = MobsOnMap(env).Select(m => m.Id).ToHashSet();
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        Assert.Equal(0, env.Map.Users);
        env.Advance(299_999);
        Assert.Equal(3, MobsOnMap(env).Count);
        env.Advance(1);
        Assert.Empty(MobsOnMap(env));
        Assert.Empty(env.Map.LineMobs);

        env.AddPlayer(20, 20, out _); // map_spawnmobs again: new monsters
        var again = MobsOnMap(env);
        Assert.Equal(3, again.Count);
        Assert.DoesNotContain(again, m => first.Contains(m.Id));
    }

    [Fact]
    public void APlayerComingBackInTimeKeepsTheSameMonsters()
    {
        var env = Start(null, MobEnv.Line(1002, 30, 30, 5, 5, 2));
        var p = env.AddPlayer(20, 20, out _);
        var ids = MobsOnMap(env).Select(m => m.Id).Order().ToList();
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        env.Advance(100_000);
        env.AddPlayer(20, 20, out _); // map_spawnmobs: "Mobs have not been removed yet", the timer goes
        Assert.Equal(ids, MobsOnMap(env).Select(m => m.Id).Order());
        env.Advance(400_000);
        Assert.Equal(ids, MobsOnMap(env).Select(m => m.Id).Order());
        Assert.Equal(2, env.Map.LineMobs.Count);
    }

    [Fact]
    public void ADeadMonsterWaitingToRespawnAndAnMvpStay()
    {
        var env = Start(null,
            MobEnv.Line(1002, 30, 30, 5, 5, 2, delay1: 1_000_000),
            MobEnv.Line(1039, 40, 40, 1, 1, 1, boss: true));
        var p = env.AddPlayer(20, 20, out _);
        var porings = MobsOnMap(env).Where(m => m.Data.Id == 1002).ToList();
        var bapho = Assert.Single(MobsOnMap(env), m => m.Data.Id == 1039);
        env.Run(() => Combat.StatusDamage(env.Map, p, porings[0], 1_000_000, 0));
        Assert.True(porings[0].IsDead);
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        env.Advance(300_000);

        Assert.Equal([bapho], MobsOnMap(env)); // the MvP is not removed
        Assert.Contains(porings[0], env.Map.LineMobs); // its spawn timer is still running
        Assert.DoesNotContain(porings[1], env.Map.LineMobs);
        Assert.True(porings[0].SpawnPending);

        env.AddPlayer(20, 20, out _); // npc_parse_mob2 from spawn->active: only the removed Poring is made again
        Assert.Equal(2, env.Map.LineMobs.Count(m => m.Data.Id == 1002));
        Assert.Single(MobsOnMap(env), m => m.Data.Id == 1002);
        Assert.Single(env.Map.LineMobs, m => m.Data.Id == 1039);
    }

    [Fact]
    public void WithoutMobRemoveDamagedAHurtMonsterStays()
    {
        var env = Start(new Dictionary<string, string> { ["mob_remove_damaged"] = "no" }, MobEnv.Line(1002, 30, 30, 5, 5, 2));
        var p = env.AddPlayer(20, 20, out _);
        var mobs = MobsOnMap(env);
        env.Run(() => Combat.StatusDamage(env.Map, p, mobs[1], 1, 0));
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        env.Advance(300_000);
        Assert.Equal([mobs[1]], MobsOnMap(env));
    }

    [Fact]
    public void AOneTimeMonsterStays()
    {
        var env = Start(null, MobEnv.Line(1002, 30, 30, 5, 5, 1));
        var p = env.AddPlayer(20, 20, out _);
        var zombie = env.AddMob("ZOMBIE", 25, 25);
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        env.Advance(300_000);
        Assert.Equal([zombie], MobsOnMap(env));
    }

    [Fact]
    public void WithoutDynamicMobsTheLinesSpawnAtOnceAndStay()
    {
        var env = Start(new Dictionary<string, string> { ["dynamic_mobs"] = "no" }, MobEnv.Line(1002, 30, 30, 5, 5, 3));
        Assert.Equal(3, MobsOnMap(env).Count);
        var p = env.AddPlayer(20, 20, out _);
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        env.Advance(600_000);
        Assert.Equal(3, MobsOnMap(env).Count);
    }
}
