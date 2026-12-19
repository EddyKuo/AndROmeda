using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

/// <summary>Knight skills (Skills/KnightSkills.cs).</summary>
public sealed class KnightSkillTests
{
    private const int Katana = 1116; // 2hSword

    internal static Player Knight(SkillEnv env, int x, int y, out FakeClient client, params (int Id, int Lv)[] skills)
    {
        var p = env.AddPlayer(x, y, out client, job: 7 /* JOB_KNIGHT */, baseLv: 99, dex: 99); // DEX 99: no misses on a Golem
        p.Character.Agi = 99; // the Renewal fixed ASPD bonuses scale with AGI
        foreach (var id in new[] { SkillIds.SM_SWORD, SkillIds.SM_TWOHAND, SkillIds.SM_RECOVERY, SkillIds.SM_BASH, SkillIds.SM_PROVOKE,
                     SkillIds.SM_MAGNUM, SkillIds.SM_ENDURE })
            p.Skills[id] = 10;
        // the prerequisites of the Knight tree
        foreach (var (id, lv) in new[] { (SkillIds.KN_SPEARMASTERY, 1), (SkillIds.KN_PIERCE, 5), (SkillIds.KN_SPEARSTAB, 3), (SkillIds.KN_RIDING, 1),
                     (SkillIds.KN_TWOHANDQUICKEN, 10), (SkillIds.KN_AUTOCOUNTER, 5) })
            p.Skills[id] = lv;
        foreach (var (id, lv) in skills) p.Skills[id] = lv;
        env.Run(() => SkillTree.Calc(p, env.Data));
        foreach (var (id, lv) in skills) Assert.Equal(lv, SkillTree.Check(p, id));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    private static InventoryItem WearKatana(SkillEnv env, Player p)
    {
        var it = new InventoryItem { Index = 0, NameId = Katana, Amount = 1, Identify = true };
        p.Inventory.Add(it);
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, it.Index, (uint)(EquipPos.HandR | EquipPos.HandL))));
        return it;
    }

    /// <summary>The cell the knight faces (unit_getdir), at a distance.</summary>
    private static (int X, int Y) Ahead(Player p, int n) =>
        (p.X + World.PathSearchPort.DirX[(int)p.Dir] * n, p.Y + World.PathSearchPort.DirY[(int)p.Dir] * n);

    [Fact]
    public void PierceHitsOncePerSizeStep()
    {
        var env = new SkillEnv();
        var p = Knight(env, 10, 10, out _, (SkillIds.KN_SPEARMASTERY, 1), (SkillIds.KN_PIERCE, 10));
        var golem = env.AddMob("GOLEM", 11, 10);
        var poring = env.AddMob("PORING", 9, 10);
        Assert.Equal(golem.Data.Status.Size + 1, env.Run(() => SkillAttack.Calc(env.Map, BattleFlagType.Weapon, p, golem, SkillIds.KN_PIERCE, 10, 0)).Div);
        Assert.Equal(poring.Data.Status.Size + 1, env.Run(() => SkillAttack.Calc(env.Map, BattleFlagType.Weapon, p, poring, SkillIds.KN_PIERCE, 10, 0)).Div);
        Assert.NotEqual(golem.Data.Status.Size, poring.Data.Status.Size);
    }

    [Fact]
    public void TwoHandQuickenRaisesAspdCritAndHitAndEndsWithoutTheWeapon()
    {
        var env = new SkillEnv();
        var p = Knight(env, 10, 10, out _, (SkillIds.KN_TWOHANDQUICKEN, 10));
        var katana = WearKatana(env, p);
        var (amotion, cri, hit) = (p.Status.Amotion, p.Status.Cri, p.Status.Hit);
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.KN_TWOHANDQUICKEN, 10, p.Id)));
        env.Advance(1000);
        Assert.True(p.Sc.Has(Sc.TwoHandQuicken));
        Assert.Equal(300, p.Sc.Get(Sc.TwoHandQuicken)!.Val2);
        Assert.Equal(cri + (2 + 10) * 10, p.Status.Cri);
        Assert.Equal(hit + 20, p.Status.Hit);
        Assert.True(p.Status.Amotion < amotion);

        Assert.True(env.Run(() => InventoryOps.Unequip(p, env.Data, katana)));
        Assert.False(p.Sc.Has(Sc.TwoHandQuicken)); // pc_checkallowskill
    }

    [Fact]
    public void AutoCounterAnswersAnAttackFromTheFront()
    {
        var env = new SkillEnv();
        var p = Knight(env, 10, 10, out var client, (SkillIds.KN_AUTOCOUNTER, 5));
        var (fx, fy) = Ahead(p, 1);
        var front = env.AddMob("GOLEM", fx, fy);
        env.Run(() => SkillImpls.Get(SkillIds.KN_AUTOCOUNTER)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(Sc.AutoCounter));
        // other skills wait while the stance holds (status_check_skilluse)
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, p, front.Id, SkillIds.SM_BASH, 1)));

        var lv = env.Run(() => Combat.BattleWeaponAttack(env.Map, front, p, env.Clock.NowMs));
        Assert.Equal(DamageLevel.Block, lv);
        Assert.False(p.Sc.Has(Sc.AutoCounter));
        var acts = client.Of<ZcNotifyAct>().ToList();
        Assert.Contains(acts, a => a.SrcId == front.Id && a.TargetId == p.Id && a.Damage == 0); // the blocked hit
        Assert.Contains(acts, a => a.SrcId == p.Id && a.TargetId == front.Id && a.Type == (byte)DamageType.Critical); // auto_counter_type
    }

    [Fact]
    public void AutoCounterIgnoresAnAttackFromBehind()
    {
        var env = new SkillEnv();
        var p = Knight(env, 10, 10, out _, (SkillIds.KN_AUTOCOUNTER, 5));
        var (bx, by) = Ahead(p, -1);
        var behind = env.AddMob("GOLEM", bx, by);
        env.Run(() => SkillImpls.Get(SkillIds.KN_AUTOCOUNTER)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var lv = env.Run(() => Combat.BattleWeaponAttack(env.Map, behind, p, env.Clock.NowMs));
        Assert.NotEqual(DamageLevel.Block, lv);
        Assert.True(p.Sc.Has(Sc.AutoCounter));
    }

    [Fact]
    public void SpearStabHitsTheLineAndPushesEveryoneBack()
    {
        var env = new SkillEnv();
        var p = Knight(env, 10, 10, out _, (SkillIds.KN_SPEARSTAB, 10));
        var target = env.AddMob("GOLEM", 13, 10);
        var between = env.AddMob("GOLEM", 12, 10);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, target, SkillIds.KN_SPEARSTAB, 10, env.Clock.NowMs, 0));
        Assert.Equal(13 + 6, target.X); // knockback 6 away from the knight
        Assert.Equal(12 + 6, between.X);
    }

    [Fact]
    public void BrandishSpearHitsTheBandInFront()
    {
        var env = new SkillEnv();
        var p = Knight(env, 10, 10, out var client, (SkillIds.KN_BRANDISHSPEAR, 10));
        var target = env.AddMob("GOLEM", 11, 10);
        var side = env.AddMob("GOLEM", 12, 12);
        var behind = env.AddMob("GOLEM", 9, 10);
        var far = env.AddMob("GOLEM", 16, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, target, SkillIds.KN_BRANDISHSPEAR, 10, env.Clock.NowMs, 0));
        env.Advance(2000);
        var hit = client.Of<ZcNotifySkill>().Select(n => (int)n.TargetId).ToHashSet();
        Assert.Contains(target.Id, hit);
        Assert.Contains(side.Id, hit); // splash 2 to the side
        Assert.DoesNotContain(behind.Id, hit);
        Assert.DoesNotContain(far.Id, hit); // length 5 (ActiveInstance)
    }

    [Fact]
    public void ForEachInDirCoversTheDiagonal()
    {
        var env = new SkillEnv();
        var p = Knight(env, 10, 10, out _);
        var a = env.AddMob("GOLEM", 11, 11);
        var b = env.AddMob("GOLEM", 13, 13);
        var off = env.AddMob("GOLEM", 10, 14);
        var hit = new List<int>();
        env.Run(() => SkillAttack.ForEachInDir(env.Map, 10, 10, 12, 12, 0, 5, 0, p, SkillFlag.BctEnemy, u => hit.Add(u.Id)));
        Assert.Contains(a.Id, hit);
        Assert.Contains(b.Id, hit);
        Assert.DoesNotContain(off.Id, hit);
    }

    [Fact]
    public void BowlingBashSplashesAroundTheTarget()
    {
        var env = new SkillEnv();
        var p = Knight(env, 10, 10, out var client, (SkillIds.KN_BOWLINGBASH, 10));
        var target = env.AddMob("GOLEM", 11, 10);
        var near = env.AddMob("GOLEM", 13, 11);
        var far = env.AddMob("GOLEM", 16, 16);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, target, SkillIds.KN_BOWLINGBASH, 10, env.Clock.NowMs, 0));
        Assert.Equal(2, SkillAttack.AreaTemp[0]);
        var hit = client.Of<ZcNotifySkill>().Select(n => (int)n.TargetId).ToHashSet();
        Assert.Contains(target.Id, hit);
        Assert.Contains(near.Id, hit);
        Assert.DoesNotContain(far.Id, hit);
    }

    [Fact]
    public void BowlingBashWithATwoHandSwordHitsMoreOftenWithMoreTargets()
    {
        var env = new SkillEnv();
        var p = Knight(env, 10, 10, out _, (SkillIds.KN_BOWLINGBASH, 10));
        var md = env.AddMob("GOLEM", 11, 10);
        var single = env.Run(() => SkillAttack.Calc(env.Map, BattleFlagType.Weapon, p, md, SkillIds.KN_BOWLINGBASH, 10, 2)).Div;
        WearKatana(env, p);
        Assert.Equal(3, env.Run(() => SkillAttack.Calc(env.Map, BattleFlagType.Weapon, p, md, SkillIds.KN_BOWLINGBASH, 10, 2)).Div);
        Assert.Equal(4, env.Run(() => SkillAttack.Calc(env.Map, BattleFlagType.Weapon, p, md, SkillIds.KN_BOWLINGBASH, 10, 4)).Div);
        Assert.NotEqual(3, single);
    }

    [Fact]
    public void ChargeAttackMovesNextToTheTarget()
    {
        var env = new SkillEnv();
        var p = Knight(env, 4, 10, out _, (SkillIds.KN_CHARGEATK, 1));
        var target = env.AddMob("GOLEM", 12, 10);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, target, SkillIds.KN_CHARGEATK, 1, env.Clock.NowMs, 0));
        Assert.Equal((11, 10), (p.X, p.Y));
        Assert.True(target.X > 12); // pushed away
    }
}

/// <summary>The Sc constants match sc_type in status.hpp (names compared without underscores).</summary>
public sealed class ScIdTests
{
    [Fact]
    public void ScConstantsMatchStatusHpp()
    {
        var hpp = Path.Combine(TestData.Paths.Root, "src", "map", "status.hpp");
        var ids = RathenaConstants.ReadEnum(hpp, "enum sc_type : int16 {")
            .Where(kv => kv.Key.StartsWith("SC_", StringComparison.Ordinal))
            .GroupBy(kv => kv.Key[3..].Replace("_", "", StringComparison.Ordinal), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
        foreach (var f in typeof(Sc).GetFields().Where(f => f.IsLiteral && f.Name != "None"))
        {
            Assert.True(ids.TryGetValue(f.Name, out var id), f.Name);
            Assert.True(id == (int)f.GetValue(null)!, $"{f.Name}: Sc has {f.GetValue(null)}, status.hpp has {id}");
        }
    }
}

/// <summary>Priest skills (Skills/PriestSkills.cs).</summary>
public sealed class PriestSkillTests
{
    internal static Player Priest(SkillEnv env, int x, int y, out FakeClient client, params (int Id, int Lv)[] skills)
    {
        var p = env.AddPlayer(x, y, out client, job: 8 /* JOB_PRIEST */, baseLv: 99, intStat: 99, dex: 99);
        foreach (var id in new[] { SkillIds.AL_DP, SkillIds.AL_DEMONBANE, SkillIds.AL_RUWACH, SkillIds.AL_PNEUMA, SkillIds.AL_TELEPORT,
                     SkillIds.AL_WARP, SkillIds.AL_HEAL, SkillIds.AL_INCAGI, SkillIds.AL_DECAGI, SkillIds.AL_HOLYWATER, SkillIds.AL_CRUCIS,
                     SkillIds.AL_ANGELUS, SkillIds.AL_BLESSING, SkillIds.AL_CURE })
            p.Skills[id] = env.Data.Skills.Get(id)!.MaxLevel;
        // the whole Priest tree at its maximum, so every prerequisite is met
        foreach (var id in new[] { SkillIds.MG_SRECOVERY, SkillIds.MG_SAFETYWALL, SkillIds.ALL_RESURRECTION, SkillIds.PR_MACEMASTERY,
                     SkillIds.PR_IMPOSITIO, SkillIds.PR_SUFFRAGIUM, SkillIds.PR_ASPERSIO, SkillIds.PR_BENEDICTIO, SkillIds.PR_SANCTUARY,
                     SkillIds.PR_SLOWPOISON, SkillIds.PR_STRECOVERY, SkillIds.PR_KYRIE, SkillIds.PR_MAGNIFICAT, SkillIds.PR_GLORIA,
                     SkillIds.PR_LEXDIVINA, SkillIds.PR_TURNUNDEAD, SkillIds.PR_LEXAETERNA, SkillIds.PR_MAGNUS })
            p.Skills[id] = env.Data.Skills.Get(id)!.MaxLevel;
        foreach (var (id, lv) in skills) p.Skills[id] = lv;
        env.Run(() => SkillTree.Calc(p, env.Data));
        foreach (var (id, lv) in skills) Assert.Equal(lv, SkillTree.Check(p, id));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    [Fact]
    public void GloriaAndImpositioRaiseLukAndAtk()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out _, (SkillIds.PR_GLORIA, 5), (SkillIds.PR_IMPOSITIO, 5));
        var luk = p.Status.Luk;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.PR_GLORIA, 5, env.Clock.NowMs, 0));
        var (watk, matk) = (p.Status.Watk + p.Status.Watk2, p.Status.MatkMin); // after Gloria: its LUK moves the base ATK too
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.PR_IMPOSITIO, 5, env.Clock.NowMs, 0));
        Assert.Equal(luk + 30, p.Status.Luk);
        Assert.Equal(watk + 25, p.Status.Watk + p.Status.Watk2);
        Assert.Equal(matk + 25, p.Status.MatkMin); // RENEWAL: MATK too
    }

    [Fact]
    public void SuffragiumShortensTheVariableCastTime()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out _, (SkillIds.PR_SUFFRAGIUM, 3));
        var bolt = env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!;
        var before = UnitSkill.VfCastFix(env.Data, p, bolt, 10, 10_000);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.PR_SUFFRAGIUM, 3, env.Clock.NowMs, 0));
        Assert.Equal(20, p.Sc.Get(Sc.Suffragium)!.Val2);
        Assert.True(UnitSkill.VfCastFix(env.Data, p, bolt, 10, 10_000) < before);
    }

    [Fact]
    public void AspersioMakesTheWeaponHolyAndBenedictioTheArmor()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out _, (SkillIds.PR_ASPERSIO, 5));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.PR_ASPERSIO, 5, env.Clock.NowMs, 0));
        Assert.Equal(6, p.Status.Rhw.Ele); // ELE_HOLY
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.Benedictio, 100, 1, 60_000));
        Assert.Equal((6, 1), (p.Status.DefEle, p.Status.EleLv));
    }

    [Fact]
    public void KyrieAbsorbsWeaponHitsUntilItBreaks()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out _, (SkillIds.PR_KYRIE, 10));
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.PR_KYRIE, 10, env.Clock.NowMs, 0));
        var kyrie = p.Sc.Get(Sc.Kyrie)!;
        Assert.Equal(p.Status.MaxHp * 30 / 100, kyrie.Val2);
        Assert.Equal(10, kyrie.Val3);
        long Block(long damage)
        {
            env.Run(() => { StatusDamage.Block(p, 0x01 /* BF_WEAPON */, ref damage, 0); });
            return damage;
        }
        Assert.Equal(0, Block(10));
        Assert.Equal(9, kyrie.Val3);
        Assert.Equal(5, Block(kyrie.Val2 + 5)); // breaks it: the rest goes through
        Assert.False(p.Sc.Has(Sc.Kyrie));
        Assert.False(env.Run(() => StatusChange.ScStart1(env.Map, p, mob, Sc.Kyrie, 100, 10, 60_000))); // not on monsters
    }

    [Fact]
    public void LexAeternaDoublesOneHit()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, Sc.Aeterna, 100, 1, 60_000));
        var side = Combat.Side(mob);
        Assert.Equal(200, env.Run(() => StatusDamage.Increase(Combat.Side(p), side, 100, 0)));
        Assert.False(mob.Sc.Has(Sc.Aeterna));
        Assert.Equal(100, env.Run(() => StatusDamage.Increase(Combat.Side(p), side, 100, 0)));
    }

    [Fact]
    public void LexDivinaSilencesAfterASecondAndCuresSilence()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out _, (SkillIds.PR_LEXDIVINA, 10));
        var mob = env.AddMob("GOLEM", 12, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, SkillIds.PR_LEXDIVINA, 10, env.Clock.NowMs, 0));
        Assert.False(mob.Sc.Has(Sc.Silence));
        env.Advance(1100);
        Assert.True(mob.Sc.Has(Sc.Silence));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, SkillIds.PR_LEXDIVINA, 10, env.Clock.NowMs, 0));
        Assert.False(mob.Sc.Has(Sc.Silence));
    }

    [Fact]
    public void SlowPoisonHoldsThePoisonDamage()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out _);
        env.Run(() => StatusChange.Start(env.Map, null, p, Sc.Poison, 10000, 1, 0, 0, 0, 30_000, ScStart.NoAvoid));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.SlowPoison, 100, 4, 40_000));
        var hp = p.Character.Hp;
        env.Advance(5000);
        Assert.True(p.Sc.Has(Sc.Poison));
        Assert.Equal(hp, p.Character.Hp);
    }

    [Fact]
    public void StatusRecoveryEndsTheBodyStates()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out _);
        var friend = env.AddPlayer(11, 10, out _, job: 1);
        env.Run(() => StatusChange.Start(env.Map, null, friend, Sc.Stun, 10000, 1, 0, 0, 0, 30_000, ScStart.NoAvoid));
        Assert.True(friend.Sc.Has(Sc.Stun));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, friend, SkillIds.PR_STRECOVERY, 1, env.Clock.NowMs, 0));
        Assert.False(friend.Sc.Has(Sc.Stun));
    }

    [Fact]
    public void TurnUndeadOnlyWorksOnUndead()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out var client, (SkillIds.PR_TURNUNDEAD, 10));
        var golem = env.AddMob("GOLEM", 12, 10);
        var zombie = env.AddMob("ZOMBIE", 10, 12);
        Assert.NotNull(SkillImpls.Get(SkillIds.PR_TURNUNDEAD)!.CheckTarget(p, golem));
        Assert.Null(SkillImpls.Get(SkillIds.PR_TURNUNDEAD)!.CheckTarget(p, zombie));
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, zombie, SkillIds.PR_TURNUNDEAD, 10, env.Clock.NowMs, 0));
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.TargetId == (uint)zombie.Id);
    }

    [Fact]
    public void SanctuaryHealsAllies()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out _, (SkillIds.PR_SANCTUARY, 3));
        var friend = env.AddPlayer(12, 11, out _, job: 1);
        env.Run(() => Combat.StatusDamage(env.Map, null, friend, friend.Character.Hp / 2, 0));
        var hp = friend.Character.Hp;
        env.Run(() => SkillImpls.Get(SkillIds.PR_SANCTUARY)!.CastEndPos2(env.Map, p, 12, 12, 3, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.PR_SANCTUARY && g.Units.Count == 21 && g.UnitId == SkillUnits.UntSanctuary);
        env.Advance(1500);
        Assert.True(friend.Character.Hp > hp, $"{hp} -> {friend.Character.Hp} of {friend.Character.MaxHp}, dead {friend.IsDead}");
        Assert.True(friend.Character.Hp - hp >= Math.Min(300, friend.Character.MaxHp - hp)); // 100 * lv a heal, up to the maximum
    }

    [Fact]
    public void MagnusHitsEnemiesOnItsCells()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out var client, (SkillIds.PR_MAGNUS, 10));
        var golem = env.AddMob("GOLEM", 15, 15);
        env.Run(() => SkillImpls.Get(SkillIds.PR_MAGNUS)!.CastEndPos2(env.Map, p, 15, 14, 10, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.PR_MAGNUS && g.Units.Count == 33);
        env.Advance(500);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.TargetId == (uint)golem.Id);
    }

    [Fact]
    public void RedemptioRevivesDeadPartyMembers()
    {
        var env = new SkillEnv();
        var p = Priest(env, 10, 10, out _, (SkillIds.PR_REDEMPTIO, 1));
        var friend = env.AddPlayer(12, 10, out _, job: 1);
        p.Character.PartyId = friend.Character.PartyId = 77;
        env.Run(() => Combat.StatusDamage(env.Map, null, friend, friend.Character.Hp, 0));
        Assert.True(friend.IsDead);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.PR_REDEMPTIO, 1, env.Clock.NowMs, 0));
        Assert.False(friend.IsDead);
        Assert.Equal(friend.Character.MaxHp / 2, friend.Character.Hp);
        Assert.Equal(1, p.Character.Hp);
    }
}

/// <summary>skill_cleartimerskill on death and map removal, and the monster's element in combat.</summary>
public sealed class SkillTimerAndElementTests
{
    [Fact]
    public void LexDivinaDoesNotLandAfterTheCasterDies()
    {
        var env = new SkillEnv();
        var p = PriestSkillTests.Priest(env, 10, 10, out _, (SkillIds.PR_LEXDIVINA, 10));
        var mob = env.AddMob("GOLEM", 12, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, SkillIds.PR_LEXDIVINA, 10, env.Clock.NowMs, 0));
        Assert.Single(SkillTimers.Of(p));
        env.Run(() => Combat.StatusDamage(env.Map, null, p, p.Character.Hp, 0));
        Assert.True(p.IsDead);
        Assert.Empty(SkillTimers.Of(p));
        env.Advance(1500);
        Assert.False(mob.Sc.Has(Sc.Silence));
    }

    [Fact]
    public void AutoCounterTimerIsDroppedWhenTheKnightLeavesTheMap()
    {
        var env = new SkillEnv();
        var p = KnightSkillTests.Knight(env, 10, 10, out _, (SkillIds.KN_AUTOCOUNTER, 5));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.KN_AUTOCOUNTER, 5, env.Clock.NowMs, 0));
        Assert.Single(SkillTimers.Of(p));
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        Assert.Empty(SkillTimers.Of(p));
        env.Advance(500); // nothing runs for the removed knight
    }

    private static double AverageDamage(SkillEnv env, Unit src, Unit target, int skillId)
    {
        long total = 0;
        for (var i = 0; i < 40; i++)
            total += env.Run(() => SkillAttack.Calc(env.Map, BattleFlagType.Magic, src, target, skillId, 10, 0)).Damage1;
        return total / 40.0;
    }

    [Fact]
    public void TheMonsterElementChangesMagicDamage()
    {
        var env = new SkillEnv();
        var p = PriestSkillTests.Priest(env, 10, 10, out _);
        var lunatic = env.AddMob("LUNATIC", 12, 10); // neutral 3
        var poring = env.AddMob("PORING", 10, 12);   // water 1
        Assert.Equal((0, 3), (Combat.Side(lunatic).DefElement, Combat.Side(lunatic).ElementLevel));
        Assert.Equal((1, 1), (Combat.Side(poring).DefElement, Combat.Side(poring).ElementLevel));
        // db/re/attr_fix.yml level 1: wind against water 150%, water against water 25%; neutral 3 takes both at 100%
        Assert.True(AverageDamage(env, p, poring, SkillIds.MG_LIGHTNINGBOLT) > AverageDamage(env, p, lunatic, SkillIds.MG_LIGHTNINGBOLT) * 1.25);
        Assert.True(AverageDamage(env, p, poring, SkillIds.MG_COLDBOLT) < AverageDamage(env, p, lunatic, SkillIds.MG_COLDBOLT) * 0.5);
    }

    [Fact]
    public void AFrozenMonsterTakesDamageAsWater()
    {
        var env = new SkillEnv();
        var p = PriestSkillTests.Priest(env, 10, 10, out _);
        var lunatic = env.AddMob("LUNATIC", 12, 10);
        var before = AverageDamage(env, p, lunatic, SkillIds.MG_LIGHTNINGBOLT);
        env.Run(() => StatusChange.Start(env.Map, null, lunatic, Sc.Freeze, 10000, 1, 0, 0, 0, 30_000, ScStart.NoAvoid));
        Assert.Equal((1, 1), (Combat.Side(lunatic).DefElement, Combat.Side(lunatic).ElementLevel)); // status_get_element
        Assert.True(AverageDamage(env, p, lunatic, SkillIds.MG_LIGHTNINGBOLT) > before * 1.2);
    }
}
