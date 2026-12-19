// Small and big monsters (md->special_state.size, Units/Mob.cs SpecialSize): spawn lines, summons, the EF_BABYBODY2 /
// EF_GIANTBODY2 effect of clif_spawn, clif_move and clif_getareachar_unit, and mob_size_influence on drops and exp.
// rathena src/map/mob.cpp:482-483, 2823-2829, 3133-3143, 3995, src/map/npc.cpp:5315-5316,
// src/map/clif.cpp:1731-1734, 2104-2107, 5112-5115, src/map/status.cpp:2796-2797, 2859-2893 (status_calc_mob_ flag&2),
// 2799-2811 (flags 4, 8, 16, 32 also make status_calc_mob_ run status_calc_misc again) (commit 1c33058).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class MobSizeTests
{
    private static List<(uint Aid, uint Effect)> Effects(Player p) =>
        [.. ((FakeClient)p.Client).Of<ZcNotifyEffect2>().Select(e => (e.Aid, e.EffectId))];

    [Fact]
    public void ASpawnLineSizeMakesASizedMonsterAndItsSummonsTooAndTheClientSeesIt()
    {
        var poring = TestData.Mobs.Get("PORING")!;
        var big = new SpawnData("src", 10, 10, 0, 0, "--ja--", poring.Id, 1, 5000, 0, "", 2, 0, -1, false, "test.txt", 1);
        var env = new MobWarpTests.Env(mobWarp: 0, spawns: [big]);
        var p = MobWarpTests.AddPlayer(env, env.Src, 12, 12);
        env.Run(env.Src, () => Spawner.SpawnAll(env.Src, env.Data, env.World.NewUnitId));
        var md = Assert.Single(env.Src.LineMobs);
        Assert.Equal(Mob.SizeBig, md.SpecialSize);
        Assert.Contains(((uint)md.Id, 423u), Effects(p)); // clif_spawn: EF_GIANTBODY2

        ((FakeClient)p.Client).Clear();
        env.Run(env.Src, () => Assert.True(env.Src.WalkTo(md, 14, 10)));
        Assert.Contains(((uint)md.Id, 423u), Effects(p)); // clif_move

        env.Run(env.Src, () => MobSkills.SummonSlave(env.Src, md, [poring.Id], 1, MobSkills.NPC_SUMMONSLAVE));
        var slave = env.Run(env.Src, () => env.Src.Units.OfType<Mob>().Single(m => m.MasterId == md.Id));
        Assert.Equal(Mob.SizeBig, slave.SpecialSize); // data.state.size = md2->special_state.size

        // a player that comes into sight later gets it once, from clif_getareachar_unit
        var normal = new SpawnData("src", 30, 30, 0, 0, "--ja--", poring.Id, 1, 5000, 0, "", -1, 0, -1, false, "test.txt", 2);
        Assert.Equal(0, new Mob(1, poring, normal, "x", -1).SpecialSize);
        var late = MobWarpTests.AddPlayer(env, env.Src, 13, 13);
        Assert.Contains(((uint)md.Id, 423u), Effects(late));
    }

    [Fact]
    public void MobSizeInfluenceHalvesOrDoublesTheDropRate()
    {
        var bc = BattleConfig.Load(TestData.Paths);
        var poring = TestData.Mobs.Get("PORING")!;
        Assert.Equal(1000, MobRewards.GetDropRate(null, poring, 1000, 100, bc, size: Mob.SizeBig)); // mob_size_influence: no
        Assert.True(bc.Set("mob_size_influence", "yes"));
        Assert.Equal(500, MobRewards.GetDropRate(null, poring, 1000, 100, bc, size: Mob.SizeSmall));
        Assert.Equal(2000, MobRewards.GetDropRate(null, poring, 1000, 100, bc, size: Mob.SizeBig));
    }

    private static Mob SpawnSized(int size, bool influence)
    {
        var poring = TestData.Mobs.Get("PORING")!;
        var line = new SpawnData("src", 10, 10, 0, 0, "--ja--", poring.Id, 1, 5000, 0, "", size, 0, -1, false, "test.txt", 1);
        var env = new MobWarpTests.Env(mobWarp: 0, spawns: [line]);
        Assert.True(env.Data.Battle.Set("mob_size_influence", influence ? "yes" : "no"));
        env.Run(env.Src, () => Spawner.SpawnAll(env.Src, env.Data, env.World.NewUnitId));
        return Assert.Single(env.Src.LineMobs);
    }

    [Fact]
    public void MobSizeInfluenceHalvesOrDoublesHpSpAndStatsAndRecalculatesTheRest()
    {
        var db = TestData.Mobs.Get("PORING")!.Status;
        var lv = TestData.Mobs.Get("PORING")!.Level;
        var big = SpawnSized(Mob.SizeBig, influence: true);
        var s = big.Status;
        Assert.Equal((db.MaxHp * 2, db.MaxSp * 2), (s.MaxHp, s.MaxSp));
        Assert.Equal(s.MaxHp, big.Hp); // status->hp = status->max_hp
        Assert.Equal((db.Str * 2, db.Agi * 2, db.Vit * 2, db.Int * 2, db.Dex * 2, db.Luk * 2), (s.Str, s.Agi, s.Vit, s.Int, s.Dex, s.Luk));
        // status_calc_misc(md, status, md->level) from the doubled stats
        Assert.Equal(lv + s.Dex + 150, s.Hit);
        Assert.Equal(lv + s.Agi + 100, s.Flee);
        Assert.Equal((int)(((float)lv + s.Vit) / 2), s.Def2);
        Assert.Equal(s.Str + lv, s.Batk);
        // status_base_atk_min / max read the database's ATK, which mob_db loading already took to 80%
        Assert.Equal((db.Rhw.Atk * 80 / 100, db.Rhw.Atk * 120 / 100), (s.Rhw.Atk, s.Rhw.Atk2));

        var small = SpawnSized(Mob.SizeSmall, influence: true).Status;
        Assert.Equal((Math.Max(db.MaxHp / 2, 1), Math.Max(db.MaxSp / 2, 1)), (small.MaxHp, small.MaxSp));
        Assert.Equal((Math.Max(db.Str / 2, 1), Math.Max(db.Luk / 2, 1)), (small.Str, small.Luk)); // at least 1
        Assert.Equal(lv + small.Dex + 150, small.Hit);
    }

    [Fact]
    public void ASizedMonsterWithoutMobSizeInfluenceKeepsItsStatsButStillGetsStatusCalcMiscAgain()
    {
        var db = TestData.Mobs.Get("PORING")!.Status;
        var s = SpawnSized(Mob.SizeBig, influence: false).Status;
        Assert.Equal((db.MaxHp, db.Str, db.Hit, db.Flee), (s.MaxHp, s.Str, s.Hit, s.Flee));
        Assert.Equal(db.Rhw.Atk * 80 / 100, s.Rhw.Atk); // flag&2 is set by the size alone (status.cpp:2796-2797)
        var normal = SpawnSized(-1, influence: true).Status; // no size: no second status_calc_misc
        Assert.Equal((db.MaxHp, db.Rhw.Atk, db.Rhw.Atk2), (normal.MaxHp, normal.Rhw.Atk, normal.Rhw.Atk2));
    }
    [Fact]
    public void SlavesAndSummonsGetStatusCalcMiscAgainAsRathenaFlags8And32Do()
    {
        // status_calc_mob_ (status.cpp:2803-2810): a monster with a master gets flag 8 (slaves_inherit_speed) and 32
        // (slaves_inherit_mode), so its status is built again from the mob_db copy and status_calc_misc runs a second
        // time: the ATK range comes from the already reduced ATK.
        var poring = TestData.Mobs.Get("PORING")!;
        var db = poring.Status;
        var env = new MobWarpTests.Env(mobWarp: 0);
        var master = env.AddMob(env.Src, "PORING", 10, 10);
        Assert.Equal((db.Rhw.Atk, db.Rhw.Atk2), (master.Status.Rhw.Atk, master.Status.Rhw.Atk2)); // flag 0: a plain copy
        env.Run(env.Src, () => MobSkills.SummonSlave(env.Src, master, [poring.Id], 1, MobSkills.NPC_SUMMONSLAVE));
        var slave = env.Run(env.Src, () => env.Src.Units.OfType<Mob>().Single(m => m.MasterId == master.Id));
        Assert.Equal((db.Rhw.Atk * 80 / 100, db.Rhw.Atk * 120 / 100), (slave.Status.Rhw.Atk, slave.Status.Rhw.Atk2));
        Assert.Equal(poring.Level + db.Dex + 150, slave.Status.Hit);
        Assert.Equal(8 | 32, env.Run(env.Src, () => slave.CustomStatusFlags(env.Data.Battle)));

        // without slaves_inherit_speed and slaves_inherit_mode a plain slave (AI_NONE) sets no flag
        Assert.True(env.Data.Battle.Set("slaves_inherit_speed", "0"));
        Assert.True(env.Data.Battle.Set("slaves_inherit_mode", "0"));
        env.Run(env.Src, () => MobSkills.SummonSlave(env.Src, master, [poring.Id], 1, MobSkills.NPC_SUMMONSLAVE));
        var plain = env.Run(env.Src, () => env.Src.Units.OfType<Mob>().Single(m => m.MasterId == master.Id && m != slave)); // Units is in block order (the newest of a block first), not the order of adding
        Assert.NotSame(slave, plain);
        Assert.Equal((db.Rhw.Atk, db.Rhw.Atk2), (plain.Status.Rhw.Atk, plain.Status.Rhw.Atk2));
        Assert.Equal(0, env.Run(env.Src, () => plain.CustomStatusFlags(env.Data.Battle)));
    }

    [Fact]
    public void ASummonPastAiAttackAndTheEmperiumSetFlags16And4()
    {
        // flag 16: master_id and special_state.ai > AI_ATTACK (status.cpp:2806-2807); flag 4: MOBID_EMPERIUM (2800-2801)
        var poring = TestData.Mobs.Get("PORING")!;
        var env = new MobWarpTests.Env(mobWarp: 0);
        Assert.True(env.Data.Battle.Set("slaves_inherit_speed", "0"));
        Assert.True(env.Data.Battle.Set("slaves_inherit_mode", "0"));
        var p = MobWarpTests.AddPlayer(env, env.Src, 12, 12);
        var sphere = env.Run(env.Src, () => MobSummons.Summon(env.Src, p, 13, 12, poring.Id, MobAiType.Sphere, 0, SkillIds.AM_SPHEREMINE, 1))!;
        Assert.Equal(16, sphere.CustomStatusFlags(env.Data.Battle));
        Assert.Equal(poring.Status.Rhw.Atk * 80 / 100, sphere.Status.Rhw.Atk);
        var friendly = env.Run(env.Src, () => MobSummons.Summon(env.Src, p, 11, 12, poring.Id, MobAiType.Attack, 0, 0, 0))!;
        Assert.Equal(0, friendly.CustomStatusFlags(env.Data.Battle)); // AI_ATTACK is not past AI_ATTACK
        Assert.Equal(poring.Status.Rhw.Atk, friendly.Status.Rhw.Atk);
        if (TestData.Mobs.Get(Social.GuardianData.EmperiumId) is { } emp)
            Assert.Equal(4, new Mob(3, emp, null, "x", -1).CustomStatusFlags(env.Data.Battle));
    }
}
