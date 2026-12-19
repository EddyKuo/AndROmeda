using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Professor, Whitesmith and Creator skills (Skills/ProfessorSkills.cs, WhitesmithSkills.cs, CreatorSkills.cs).</summary>
public sealed class ProfessorWhitesmithCreatorSkillTests
{
    private const short JobWhitesmith = 4011, JobProfessor = 4017, JobCreator = 4019;
    private const int Knife = 1201, CottonShirt = 2301, Phracon = 1010, RedSlimPotion = 545;

    private static Player Job(SkillEnv env, int x, int y, short job, out FakeClient client, params string[] prefixes)
    {
        var p = env.AddPlayer(x, y, out client, job: job, baseLv: 99);
        foreach (var s in env.Data.Skills.All.Where(s => prefixes.Any(pre => s.Name.StartsWith(pre, StringComparison.Ordinal))))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        p.Character.Hp = p.Status.MaxHp;
        return p;
    }

    private static Player Professor(SkillEnv env, int x, int y, out FakeClient client) => Job(env, x, y, JobProfessor, out client, "MG_", "SA_", "PF_");
    private static Player Whitesmith(SkillEnv env, int x, int y, out FakeClient client) => Job(env, x, y, JobWhitesmith, out client, "MC_", "BS_", "WS_");
    private static Player Creator(SkillEnv env, int x, int y, out FakeClient client) => Job(env, x, y, JobCreator, out client, "MC_", "AM_", "CR_");

    private static void Cast(SkillEnv env, Unit src, Unit target, int skillId, int lv) =>
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, src, target, skillId, lv, env.Clock.NowMs, 0));

    private static InventoryItem Give(SkillEnv env, Player p, int nameId, int amount = 1, uint equip = 0)
    {
        var it = new InventoryItem
        {
            Index = p.Inventory.Count == 0 ? 0 : p.Inventory.Max(i => i.Index) + 1, NameId = nameId, Amount = amount, Identify = true, Equip = equip,
        };
        p.Inventory.Add(it);
        p.Status.Weight += (env.Data.Items.Get(nameId)?.Weight ?? 0) * amount;
        return it;
    }

    private sealed class HealRunner(int hp) : IItemScriptRunner
    {
        public void Run(ItemScriptCall call) => ItemUse.ItemHeal(call.Player.Map!, call.Player, call.Item.Id, hp, 0);
    }

    // ---- Professor -----------------------------------------------------------------------------------------------

    [Fact]
    public void HpConversionBuysSpWithTenPercentOfMaxHp()
    {
        var env = new SkillEnv();
        var p = Professor(env, 10, 10, out _);
        var impl = SkillImpls.Get(ProfessorSkills.PF_HPCONVERSION)!;
        p.Character.Sp = p.Status.MaxSp;
        Assert.False(impl.CheckCastBegin(env.Map, p, 5)); // not at full SP
        p.Character.Sp = 0;
        Assert.True(impl.CheckCastBegin(env.Map, p, 5));
        var maxHp = Combat.MaxHp(p);
        p.Character.Hp = maxHp; // status_charge needs more HP than the 10% cost
        Cast(env, p, p, ProfessorSkills.PF_HPCONVERSION, 5);
        Assert.Equal(maxHp - maxHp / 10, p.Character.Hp);
        Assert.Equal(Math.Min(maxHp / 10 * 5, p.Character.MaxSp), p.Character.Sp); // status_heal caps at max_sp
    }

    [Fact]
    public void SoulChangeSwapsHalvesWithPlayersAndDrainsAMonsterOnce()
    {
        var env = new SkillEnv();
        var p = Professor(env, 10, 10, out var client);
        var t = env.AddPlayer(11, 10, out _, job: 2, baseLv: 50, intStat: 50);
        p.Character.Sp = 40;
        t.Character.Sp = 20;
        Cast(env, p, t, ProfessorSkills.PF_SOULCHANGE, 1);
        Assert.Equal((10, 20), (p.Character.Sp, t.Character.Sp)); // RENEWAL: each gets half of the other's SP
        var mob = env.AddMob("GOLEM", 12, 10);
        p.Character.Sp = 0;
        Cast(env, p, mob, ProfessorSkills.PF_SOULCHANGE, 1);
        Assert.Equal(p.Status.MaxSp * 3 / 100, p.Character.Sp);
        Cast(env, p, mob, ProfessorSkills.PF_SOULCHANGE, 1);
        Assert.Equal(p.Status.MaxSp * 3 / 100, p.Character.Sp); // once per monster
        Assert.NotEmpty(client.Of<ZcAckTouseskill>());
    }

    [Fact]
    public void SoulBurnDrainsTheTargetOrTheCaster()
    {
        var env = new SkillEnv();
        var p = Professor(env, 10, 10, out _);
        var impl = SkillImpls.Get(ProfessorSkills.PF_SOULBURN)!;
        Assert.Equal(SkillFail.Level, impl.CheckTarget(p, env.AddMob("GOLEM", 12, 10))); // players only
        var t = env.AddPlayer(11, 10, out _, job: 2, baseLv: 50, intStat: 50);
        t.Character.Sp = 20;
        Assert.Equal(40, ProfessorSkills.SoulBurnDamage(Combat.Side(t))); // battle.cpp:5930-5932
        p.Character.Sp = 30;
        env.Run(() => impl.CastEndDamageId(env.Map, p, t, 1, env.Clock.NowMs, 0));
        Assert.True((t.Character.Sp, p.Character.Sp) is (0, 30) or (20, 0));
    }

    [Fact]
    public void MindBreakerRaisesMatkAndLowersSoftMdef()
    {
        var env = new SkillEnv();
        var p = Professor(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        for (var i = 0; i < 30 && !mob.Sc.Has(ProfessorSc.MindBreaker); i++) Cast(env, p, mob, ProfessorSkills.PF_MINDBREAKER, 5);
        var sce = mob.Sc.Get(ProfessorSc.MindBreaker)!;
        Assert.Equal((100, 60), (sce.Val2, sce.Val3));
        Assert.Equal(100, ProfessorSkills.MatkRate(mob.Sc));
        var s = new StatusData { Mdef2 = 100, Flee = 100 };
        ProfessorSkills.Derived(mob.Sc, s);
        Assert.Equal(40, s.Mdef2);
    }

    [Fact]
    public void MemorizeHalvesFiveCasts()
    {
        var env = new SkillEnv();
        var p = Professor(env, 10, 10, out _);
        var bolt = env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!;
        var before = env.Run(() => UnitSkill.VfCastFix(env.Data, p, bolt, 1, 1000));
        Cast(env, p, p, ProfessorSkills.PF_MEMORIZE, 5);
        Assert.Equal(5, p.Sc.Get(ProfessorSc.Memorize)!.Val2);
        var after = env.Run(() => UnitSkill.VfCastFix(env.Data, p, bolt, 1, 1000));
        Assert.True(after < before);
        Assert.Equal(4, p.Sc.Get(ProfessorSc.Memorize)!.Val2);
        for (var i = 0; i < 4; i++) env.Run(() => UnitSkill.VfCastFix(env.Data, p, bolt, 1, 1000));
        Assert.False(p.Sc.Has(ProfessorSc.Memorize));
    }

    [Fact]
    public void FogWallCoversFifteenCellsAndCutsRangedDamage()
    {
        var env = new SkillEnv();
        var p = Professor(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 15, 10);
        env.Run(() => SkillImpls.Get(ProfessorSkills.PF_FOGWALL)!.CastEndPos2(env.Map, p, 15, 10, 1, env.Clock.NowMs, 0));
        var g = env.Run(() => SkillUnits.Groups(env.Map).Single(x => x.SkillId == ProfessorSkills.PF_FOGWALL));
        Assert.Equal(15, g.Units.Count);
        env.Advance(300);
        Assert.True(mob.Sc.Has(ProfessorSc.FogWall));
        Assert.Equal(750, StatusDamage.Reduce(mob, 0x0100, 1000, SkillIds.MG_FIREBOLT)); // skills: -25%
        Assert.Equal(250, StatusDamage.Reduce(mob, 0x0001 | 0x0040, 1000, 0)); // ranged weapon hits: -75%
        Assert.Equal(50, ProfessorSkills.FogHitPenalty(mob, 0x0001 | 0x0040, 0));
    }

    [Fact]
    public void SpiderWebHoldsTheTargetUntilFireBurnsIt()
    {
        var env = new SkillEnv();
        var p = Professor(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 12, 10);
        env.Run(() => SkillImpls.Get(ProfessorSkills.PF_SPIDERWEB)!.CastEndPos2(env.Map, p, mob.X, mob.Y, 1, env.Clock.NowMs, 0));
        var sce = mob.Sc.Get(ProfessorSc.SpiderWeb)!;
        var g = env.Run(() => SkillUnits.Groups(env.Map).Single(x => x.SkillId == ProfessorSkills.PF_SPIDERWEB));
        Assert.Equal((1, g.GroupId), (sce.Val1, sce.Val2));
        Assert.Equal(mob.Id, g.Val2);
        var s = new StatusData { Flee = 100 };
        ProfessorSkills.Derived(mob.Sc, s);
        Assert.Equal(50, s.Flee);
        Assert.Equal(100, env.Run(() => ProfessorSkills.SpiderWebFire(mob.Sc, mob, 3 /* ELE_FIRE */)));
        Assert.False(mob.Sc.Has(ProfessorSc.SpiderWeb));
        Assert.DoesNotContain(env.Run(() => SkillUnits.Groups(env.Map).ToList()), x => x.SkillId == ProfessorSkills.PF_SPIDERWEB);
    }

    [Fact]
    public void DoubleCastingRepeatsABolt()
    {
        var env = new SkillEnv();
        var p = Professor(env, 10, 10, out var client);
        Cast(env, p, p, ProfessorSkills.PF_DOUBLECASTING, 5);
        var sce = p.Sc.Get(ProfessorSc.DoubleCast)!;
        Assert.Equal(80, sce.Val2);
        sce.Val2 = 100;
        var mob = env.AddMob("GOLEM", 12, 10);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, SkillIds.MG_FIREBOLT, 1, env.Clock.NowMs, 0));
        env.Advance(3000);
        Assert.Equal(2, client.Of<ZcNotifySkill>().Count(n => n.SkillId == SkillIds.MG_FIREBOLT));
    }

    // ---- Whitesmith ----------------------------------------------------------------------------------------------

    [Fact]
    public void MeltdownBreaksMonsterEquipment()
    {
        var env = new SkillEnv();
        var p = Whitesmith(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        Assert.Equal(0, env.Run(() => EquipBreak.Break(env.Map, p, mob, EquipBreak.EqpWeapon, 10000, SkillFlag.BctEnemy)));
        Cast(env, p, p, WhitesmithSkills.WS_MELTDOWN, 10);
        var sce = p.Sc.Get(WhitesmithSc.Meltdown)!;
        Assert.Equal((1000, 700), (sce.Val2, sce.Val3));
        Assert.NotEqual(0, env.Run(() => EquipBreak.Break(env.Map, p, mob, EquipBreak.EqpWeapon, 10000, SkillFlag.BctEnemy)));
    }

    [Fact]
    public void CartBoostSpeedsUp()
    {
        var env = new SkillEnv();
        var p = Whitesmith(env, 10, 10, out _);
        var speed = p.Status.Speed;
        Cast(env, p, p, WhitesmithSkills.WS_CARTBOOST, 5);
        Assert.True(p.Sc.Has(WhitesmithSc.CartBoost));
        Assert.Equal(20, WhitesmithSkills.Haste(p.Sc));
        Assert.True(p.Status.Speed < speed);
    }

    [Fact]
    public void CartTerminationScalesWithTheCartAndUnfairTrickCutsItsZeny()
    {
        var env = new SkillEnv();
        var p = Whitesmith(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        var impl = SkillImpls.Get(WhitesmithSkills.WS_CARTTERMINATION)!;
        CartState.Of(p).Weight = 8000;
        var ratio = 100;
        impl.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), 10, ref ratio, 0);
        Assert.Equal(100 + 8000 / 60 * 80000 / 80000 - 100, ratio); // i = 10 * (16 - 10)
        ratio = 100;
        impl.CalculateSkillRatio(Combat.Side(mob), Combat.Side(p), 10, ref ratio, 0);
        Assert.Equal(80000 / 60, ratio);
        Assert.Equal(800, WhitesmithSkills.UnfairTrickZeny(p, WhitesmithSkills.WS_CARTTERMINATION, 1000));
        Assert.Equal(1000, WhitesmithSkills.UnfairTrickZeny(p, SkillIds.MC_PUSHCART, 1000));
    }

    [Fact]
    public void OverThrustMaxRaisesTheRatio()
    {
        var env = new SkillEnv();
        var p = Whitesmith(env, 10, 10, out _);
        Cast(env, p, p, WhitesmithSkills.WS_OVERTHRUSTMAX, 5);
        Assert.Equal(100, p.Sc.Get(Sc.MaxOverThrust)!.Val2);
    }

    [Fact]
    public void WeaponRefineListsAndRefinesAWeapon()
    {
        var env = new SkillEnv();
        var p = Whitesmith(env, 10, 10, out var client);
        p.Character.JobLevel = 70;
        var knife = Give(env, p, Knife);
        Give(env, p, Phracon);
        Give(env, p, CottonShirt); // not a weapon
        Cast(env, p, p, WhitesmithSkills.WS_WEAPONREFINE, 10);
        var list = client.Of<ZcNotifyWeaponitemlist>().Single();
        Assert.Equal([(short)(knife.Index + 2)], list.Items.Select(i => i.Index));
        Assert.Equal(WhitesmithSkills.WS_WEAPONREFINE, p.SkillState.MenuSkillId);
        env.Run(() => WhitesmithSkills.WeaponRefineRequest(env.Map, p, knife.Index + 2));
        Assert.Equal(1, knife.Refine); // +0 to +1 of a level 1 weapon always works
        Assert.Equal(0, client.Of<ZcAckWeaponrefine>().Single().Result);
        Assert.Equal(0, InventoryOps.Count(p, Phracon));
        Assert.Equal(0, p.SkillState.MenuSkillId);
        env.Run(() => WhitesmithSkills.WeaponRefineRequest(env.Map, p, knife.Index + 2)); // no menu open: ignored
        Assert.Single(client.Of<ZcAckWeaponrefine>());
    }

    // ---- Creator -------------------------------------------------------------------------------------------------

    [Fact]
    public void SlimPitcherHealsTheCasterAroundTheCell()
    {
        var env = new SkillEnv();
        env.Data.Status.Scripts = new HealRunner(50);
        var p = Creator(env, 10, 10, out _);
        p.Character.Hp = 1;
        Give(env, p, RedSlimPotion);
        env.Run(() => SkillImpls.Get(SkillIds.CR_SLIMPITCHER)!.CastEndPos2(env.Map, p, 10, 10, 1, env.Clock.NowMs, 0));
        // 50 * (100 + 10*10 + 5*10 + 10*5) / 100 = 150; * (100 + 2 * VIT) / 100
        Assert.Equal(1 + 150 * (100 + 2 * p.Status.Vit) / 100, p.Character.Hp);
        var p2 = Creator(env, 20, 20, out var c2);
        env.Run(() => SkillImpls.Get(SkillIds.CR_SLIMPITCHER)!.CastEndPos2(env.Map, p2, 20, 20, 1, env.Clock.NowMs, 0));
        Assert.True(SkillImpls.Get(SkillIds.CR_SLIMPITCHER)!.SkipConsume(p2)); // no potion
        Assert.NotEmpty(c2.Of<ZcAckTouseskill>());
    }

    [Fact]
    public void FullProtectionCoversWhatThePlayerWears()
    {
        var env = new SkillEnv();
        var p = Creator(env, 10, 10, out var client);
        var t = env.AddPlayer(11, 10, out _, job: 1, baseLv: 50);
        Give(env, t, Knife, equip: (uint)EquipPos.HandR);
        Give(env, t, CottonShirt, equip: (uint)EquipPos.Armor);
        Cast(env, p, t, SkillIds.CR_FULLPROTECTION, 5);
        Assert.True(t.Sc.Has(StripSc.CpWeapon) && t.Sc.Has(StripSc.CpArmor));
        Assert.False(t.Sc.Has(StripSc.CpShield) || t.Sc.Has(StripSc.CpHelm));
        var naked = env.AddPlayer(12, 10, out _, job: 1, baseLv: 50);
        Cast(env, p, naked, SkillIds.CR_FULLPROTECTION, 5);
        Assert.True(SkillImpls.Get(SkillIds.CR_FULLPROTECTION)!.SkipConsume(p));
        Assert.NotEmpty(client.Of<ZcAckTouseskill>());
    }

    [Fact]
    public void AcidDemonstrationUsesIntAndVitAndIsHalvedOnPlayers()
    {
        var env = new SkillEnv();
        var p = Creator(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        var t = env.AddPlayer(12, 10, out _, job: 1, baseLv: 50);
        var impl = SkillImpls.Get(SkillIds.CR_ACIDDEMONSTRATION)!;
        var ratio = 100;
        impl.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), 10, ref ratio, 0);
        Assert.Equal(2000 + p.Status.Int + mob.Status.Vit, ratio);
        ratio = 100;
        impl.CalculateSkillRatio(Combat.Side(p), Combat.Side(t), 10, ref ratio, 0);
        Assert.Equal((2000 + p.Status.Int + t.Status.Vit) / 2, ratio);
    }

    [Fact]
    public void CultivationGrowsAMushroomThatGoesAway()
    {
        var env = new SkillEnv();
        var p = Creator(env, 10, 10, out _);
        var impl = SkillImpls.Get(CreatorSkills.CR_CULTIVATION)!;
        env.Run(() => impl.CastEndPos2(env.Map, p, 10, 10, 1, env.Clock.NowMs, 0));
        Assert.True(impl.SkipConsume(p)); // someone stands there
        Mob? plant = null;
        for (var i = 0; i < 20 && plant is null; i++)
        {
            env.Run(() => impl.CastEndPos2(env.Map, p, 20 + i, 20, 1, env.Clock.NowMs, 0));
            plant = env.Run(() => env.Map.Units.OfType<Mob>().FirstOrDefault());
        }
        Assert.NotNull(plant);
        Assert.Contains(plant.Data.Id, new[] { 1084, 1085 });
        env.Advance(300_001);
        Assert.Null(env.Run(() => env.Map.Find(plant.Id)));
    }
}
