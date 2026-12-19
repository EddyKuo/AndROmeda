using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Blacksmith skills (Skills/BlacksmithSkills.cs) and their status changes.</summary>
public sealed class BlacksmithSkillTests
{
    private const int Axe = 1301, Knife = 1201;

    internal static Player Smith(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 10 /* JOB_BLACKSMITH */, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("MC_", StringComparison.Ordinal) || s.Name.StartsWith("BS_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        Assert.Equal(5, SkillTree.Check(p, SkillIds.BS_ADRENALINE));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    internal static void Wear(SkillEnv env, Player p, int nameId)
    {
        var it = new InventoryItem { Index = p.Inventory.Count == 0 ? 0 : p.Inventory.Max(i => i.Index) + 1, NameId = nameId, Amount = 1, Identify = true };
        p.Inventory.Add(it);
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, it.Index, (uint)EquipPos.HandR)));
    }

    /// <summary>The normal attack damage of the player on the mob with the given seed.</summary>
    private static long Hit(SkillEnv env, Player p, Unit target, int seed = 3) =>
        env.Run(() => WeaponAttack.Calc(Combat.Side(p), Combat.Side(target), env.Data, new MapBattleRandom(new SeededRandom(seed))).Total);

    [Fact]
    public void AdrenalineRushSpeedsUpAxesAndAddsHit()
    {
        var env = new SkillEnv();
        var p = Smith(env, 10, 10, out _);
        p.Character.Agi = 99; // the fixed ASPD bonus scales with AGI
        Wear(env, p, Axe);
        p.Status = env.Data.Status.Calc(p);
        var (amotion, hit) = (p.Status.Amotion, p.Status.Hit);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.BS_ADRENALINE, 5, env.Clock.NowMs, 0));
        var adr = p.Sc.Get(Sc.Adrenaline)!;
        Assert.Equal((1, 300), (adr.Val2, adr.Val3)); // cast on oneself
        Assert.True(p.Status.Amotion < amotion);
        Assert.Equal(hit + 5 * 3 + 5, p.Status.Hit);
    }

    [Fact]
    public void AdrenalineRushNeedsAnAxeOrAMace()
    {
        var env = new SkillEnv();
        var p = Smith(env, 10, 10, out _);
        Wear(env, p, Knife);
        Assert.False(env.Run(() => StatusChange.ScStart2(env.Map, p, p, Sc.Adrenaline, 100, 5, 1, 30_000)));
    }

    [Fact]
    public void PartyMembersGetTheWeakerShare()
    {
        var env = new SkillEnv();
        var p = Smith(env, 10, 10, out _);
        var friend = env.AddPlayer(12, 10, out _, job: 10, baseLv: 50);
        p.Character.PartyId = friend.Character.PartyId = 78;
        Wear(env, p, Axe);
        Wear(env, friend, Axe);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.BS_OVERTHRUST, 5, env.Clock.NowMs, 0));
        Assert.Equal(25, p.Sc.Get(Sc.OverThrust)!.Val3); // 5 * lv on oneself
        Assert.Equal(15, friend.Sc.Get(Sc.OverThrust)!.Val3); // RENEWAL: 15 at level 5 for the others
        // Hilt Binding makes it last 10% longer
        Assert.Equal(UnitSkill.Time(env.Map, SkillIds.BS_OVERTHRUST, 5) * 11 / 10, p.Sc.Get(Sc.OverThrust)!.Total);
    }

    [Fact]
    public void MaximizePowerFixesTheDamageAndDrainsSp()
    {
        var env = new SkillEnv();
        var p = Smith(env, 10, 10, out _);
        Wear(env, p, Axe);
        var mob = env.AddMob("GOLEM", 12, 10);
        Assert.NotEqual(Hit(env, p, mob, 1), Hit(env, p, mob, 2));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.BS_MAXIMIZE, 5, env.Clock.NowMs, 0));
        var max = p.Sc.Get(Sc.MaximizePower)!;
        Assert.Equal(Hit(env, p, mob, 1), Hit(env, p, mob, 2));
        var sp = p.Character.Sp;
        env.Advance(max.Val2 + 10);
        Assert.Equal(sp - 1, p.Character.Sp);
        // toggled off by casting again
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.BS_MAXIMIZE, 5, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(Sc.MaximizePower));
    }

    [Fact]
    public void WeaponPerfectionAndPowerThrustRaiseTheDamage()
    {
        var env = new SkillEnv();
        var p = Smith(env, 10, 10, out _);
        Wear(env, p, Axe);
        var poring = env.AddMob("PORING", 12, 10); // medium: an axe does 75%
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.BS_MAXIMIZE, 5, env.Clock.NowMs, 0));
        var plain = Hit(env, p, poring);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.BS_WEAPONPERFECT, 5, env.Clock.NowMs, 0));
        var perfect = Hit(env, p, poring);
        Assert.True(perfect > plain, $"{perfect} > {plain}");
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.BS_OVERTHRUST, 5, env.Clock.NowMs, 0));
        var thrust = Hit(env, p, poring);
        Assert.True(thrust > perfect, $"{thrust} > {perfect}");
    }

    [Fact]
    public void HammerFallStunsAfterASecond()
    {
        var env = new SkillEnv();
        var p = Smith(env, 10, 10, out _);
        var mobs = Enumerable.Range(0, 5).Select(i => env.AddMob("PORING", 12 + i % 2, 9 + i % 3)).ToList();
        env.Run(() => SkillImpls.Get(SkillIds.BS_HAMMERFALL)!.CastEndPos2(env.Map, p, 12, 10, 5, env.Clock.NowMs, 0));
        Assert.DoesNotContain(mobs, m => m.Sc.Has(Sc.Stun));
        env.Advance(1100);
        Assert.Contains(mobs, m => m.Sc.Has(Sc.Stun));
    }

    [Fact]
    public void GreedPicksUpTheItemsAround()
    {
        var env = new SkillEnv();
        var p = Smith(env, 10, 10, out _);
        env.Run(() =>
        {
            // map_addflooritem moves each item one cell off (map_searchrandfreecell): drop them next to the smith so
            // every landing cell stays inside the splash, and roll with the map's seeded random, not the shared one
            var rnd = new MapBattleRandom(env.Map.Random);
            foreach (var (x, y) in new[] { (11, 10), (9, 9), (10, 11) })
                FloorItems.Add(env.Map, env.Data, new InventoryItem { NameId = 909, Amount = 1, Identify = true }, 1, x, y, 0, 0, 0, 0, null, false, null, BlType.Pc, rnd);
        });
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.BS_GREED, 1, env.Clock.NowMs, 0));
        Assert.Empty(env.Run(() => env.Map.Units.OfType<FloorItem>().ToList()));
        Assert.Contains(p.Inventory, i => i.NameId == 909 && i.Amount == 3);
    }

    [Fact]
    public void HiltBindingAndSkinTemperArePassives()
    {
        var env = new SkillEnv();
        var p = Smith(env, 10, 10, out _);
        var str = p.Status.Str;
        p.Skills.Remove(SkillIds.BS_HILTBINDING);
        p.Skills.Remove(SkillIds.BS_SKINTEMPER);
        env.Run(() => SkillTree.Calc(p, env.Data));
        var without = env.Data.Status.Calc(p);
        Assert.Equal(str - 1, without.Str);
        Assert.Equal(25, p.Status.Bonus.SubEle[3] - without.Bonus.SubEle[3]); // fire
    }
}

/// <summary>Assassin skills (Skills/AssassinSkills.cs) and their status changes.</summary>
public sealed class AssassinSkillTests
{
    private const int Jur = 1250;

    internal static Player Assassin(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 12 /* JOB_ASSASSIN */, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("TF_", StringComparison.Ordinal) || s.Name.StartsWith("AS_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        Assert.Equal(10, SkillTree.Check(p, SkillIds.AS_SONICBLOW));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    [Fact]
    public void SonicBlowHitsHarderUnderHalfHp()
    {
        var env = new SkillEnv();
        var p = Assassin(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        var impl = SkillImpls.Get(SkillIds.AS_SONICBLOW)!;
        int Ratio() { var r = 100; env.Run(() => impl.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), 10, ref r, 0)); return r; }
        Assert.Equal(1200, Ratio());
        env.Run(() => Combat.StatusDamage(env.Map, null, mob, mob.Hp - (mob.MaxHp / 2 - 1), 0));
        Assert.Equal(1800, Ratio());
    }

    [Fact]
    public void LowCloakingNeedsAWallAndEndsAwayFromIt()
    {
        var env = new SkillEnv();
        var p = Assassin(env, 10, 10, out _);
        var cloak = SkillImpls.Get(SkillIds.AS_CLOAKING)!;
        Assert.False(env.Run(() => cloak.CheckCastBegin(env.Map, p, 1)));
        env.Map.Cells.SetCell(9, 10, MapCells.CellWalkable, false);
        Assert.True(env.Run(() => cloak.CheckCastBegin(env.Map, p, 1)));
        env.Run(() => cloak.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(Sc.Cloaking));
        Assert.True(StatusChange.IsHiding(p));
        env.Run(() => env.Map.MoveBlock(p, 12, 10));
        Assert.False(p.Sc.Has(Sc.Cloaking));
    }

    [Fact]
    public void CloakingDrainsSpAndEndsOnAttack()
    {
        var env = new SkillEnv();
        var p = Assassin(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.AS_CLOAKING, 10, env.Clock.NowMs, 0));
        var e = p.Sc.Get(Sc.Cloaking)!;
        var sp = p.Character.Sp;
        env.Advance(e.Val2 + 10);
        Assert.Equal(sp - 1, p.Character.Sp);
        env.Run(() => Combat.BattleWeaponAttack(env.Map, p, mob, env.Clock.NowMs));
        Assert.False(p.Sc.Has(Sc.Cloaking));
    }

    [Fact]
    public void EnchantPoisonMakesTheWeaponPoison()
    {
        var env = new SkillEnv();
        var p = Assassin(env, 10, 10, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.AS_ENCHANTPOISON, 10, env.Clock.NowMs, 0));
        Assert.Equal(750, p.Sc.Get(Sc.EncPoison)!.Val2);
        Assert.Equal(5, p.Status.Rhw.Ele); // ELE_POISON
    }

    [Fact]
    public void PoisonReactBlocksAPoisonAttackAndHitsBack()
    {
        var env = new SkillEnv();
        var p = Assassin(env, 10, 10, out var client);
        var spore = env.AddMob("POISON_SPORE", 11, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.AS_POISONREACT, 10, env.Clock.NowMs, 0));
        Assert.Equal((5, 50, 0), (p.Sc.Get(Sc.PoisonReact)!.Val2, p.Sc.Get(Sc.PoisonReact)!.Val3, p.Sc.Get(Sc.PoisonReact)!.Val4));
        Assert.Equal(DamageLevel.Block, env.Run(() => Combat.BattleWeaponAttack(env.Map, spore, p, env.Clock.NowMs)));
        // unit_attack: the assassin hits back at once with the boosted attack, which uses the status up
        Assert.Contains(client.Of<ZcNotifyAct>(), a => a.SrcId == p.Id && a.TargetId == spore.Id);
        Assert.False(p.Sc.Has(Sc.PoisonReact));
    }

    [Fact]
    public void VenomDustPoisonsWhoWalksIn()
    {
        var env = new SkillEnv();
        var p = Assassin(env, 10, 10, out _);
        env.Run(() => SkillImpls.Get(SkillIds.AS_VENOMDUST)!.CastEndPos2(env.Map, p, 13, 10, 10, env.Clock.NowMs, 0));
        var g = SkillUnits.Groups(env.Map).Single(g => g.SkillId == SkillIds.AS_VENOMDUST);
        Assert.Equal(5, g.Units.Count);
        var mob = env.AddMob("PORING", 13, 11);
        env.Advance(1100);
        Assert.True(mob.Sc.Has(Sc.Poison));
    }

    [Fact]
    public void VenomSplasherBurstsWhenTheCountdownEnds()
    {
        var env = new SkillEnv();
        var p = Assassin(env, 10, 10, out var client);
        var target = env.AddMob("GOLEM", 11, 10);
        var near = env.AddMob("GOLEM", 12, 11);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, target, SkillIds.AS_SPLASHER, 10, env.Clock.NowMs, 0));
        var e = target.Sc.Get(Sc.Splasher)!;
        Assert.Equal((SkillIds.AS_SPLASHER, p.Id), (e.Val2, e.Val3));
        var wait = e.Val4;
        env.Advance(wait - 600);
        Assert.DoesNotContain(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.AS_SPLASHER);
        env.Advance(1200);
        Assert.False(target.Sc.Has(Sc.Splasher));
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.AS_SPLASHER && n.TargetId == (uint)target.Id);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == SkillIds.AS_SPLASHER && n.TargetId == (uint)near.Id);
    }

    [Fact]
    public void GrimtoothSlowsTheMonstersItHits()
    {
        var env = new SkillEnv();
        var p = Assassin(env, 10, 10, out _);
        BlacksmithSkillTests.Wear(env, p, Jur);
        var mob = env.AddMob("GOLEM", 12, 10);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, SkillIds.AS_GRIMTOOTH, 5, env.Clock.NowMs, 0));
        env.Advance(1000);
        Assert.True(mob.Sc.Has(Sc.Quagmire));
    }

    [Fact]
    public void KatarOffhandUsesDoubleAttack()
    {
        var env = new SkillEnv();
        var p = Assassin(env, 10, 10, out _);
        BlacksmithSkillTests.Wear(env, p, Jur);
        var mob = env.AddMob("GOLEM", 11, 10);
        var d = env.Run(() => WeaponAttack.Calc(Combat.Side(p), Combat.Side(mob), env.Data, new MapBattleRandom(new SeededRandom(1))));
        Assert.True(d.Damage2 > 0);
    }
}
