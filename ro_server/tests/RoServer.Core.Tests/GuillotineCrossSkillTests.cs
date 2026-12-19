using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// Guillotine Cross skills (Skills/GuillotineCrossSkills.cs). Expected values follow rathena src/map/status.cpp,
/// battle.cpp, skill.cpp and src/map/skills/thief (commit 1c33058) as cited in that file.
/// </summary>
public sealed class GuillotineCrossSkillTests
{
    private const short JobGuillotineCross = 4059;
    private const int PoisonParalysis = 12717;

    private static Player Gx(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobGuillotineCross, baseLv: 99, dex: 99);
        p.Character.JobLevel = 50;
        p.Character.Agi = 90;
        p.Character.Luk = 30;
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("TF_") || s.Name.StartsWith("AS_") || s.Name.StartsWith("GC_")))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = p.Status.MaxSp;
        return p;
    }

    private static void NoDamage(SkillEnv env, Player p, Unit target, int skillId, int lv) =>
        env.Run(() => SkillImpls.Get(skillId)!.CastEndNoDamageId(env.Map, p, target, lv, env.Clock.NowMs, 0));

    [Fact]
    public void VenomImpressRaisesPoisonDamage()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        NoDamage(env, p, mob, GuillotineCrossSkills.GC_VENOMIMPRESS, 5);
        Assert.Equal(50, mob.Sc.Get(GuillotineCrossSc.VenomImpress)!.Val2);
        Assert.Equal(50, GuillotineCrossSkills.AttrRatio(mob.Sc, 5)); // poison
        Assert.Equal(0, GuillotineCrossSkills.AttrRatio(mob.Sc, 3)); // fire
    }

    [Fact]
    public void WeaponBlockingBlocksAndOpensCounterSlash()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var mob = env.AddMob("KNIGHT_OF_ABYSS", 11, 10);
        NoDamage(env, p, p, GuillotineCrossSkills.GC_WEAPONBLOCKING, 5);
        Assert.Equal(20, p.Sc.Get(GuillotineCrossSc.WeaponBlocking)!.Val2);
        var blocked = false;
        for (var i = 0; i < 60 && !blocked; i++)
            blocked = env.Run(() => GuillotineCrossSkills.WeaponBlocking(mob, p, 0x11));
        Assert.True(blocked);
        Assert.Equal(mob.Id, p.Sc.Get(GuillotineCrossSc.WeaponBlockOn)!.Val1);
        // casting it again turns it off (StatusSkillImpl with endIfRunning)
        NoDamage(env, p, p, GuillotineCrossSkills.GC_WEAPONBLOCKING, 5);
        Assert.False(p.Sc.Has(GuillotineCrossSc.WeaponBlocking));
    }

    [Fact]
    public void HallucinationWalkCostsHpRaisesFleeAndLeavesAnAfterEffect()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var (hp, flee) = (p.Character.Hp, p.Status.Flee);
        NoDamage(env, p, p, GuillotineCrossSkills.GC_HALLUCINATIONWALK, 1);
        Assert.Equal(hp - p.Status.MaxHp / 10, p.Character.Hp);
        var sce = p.Sc.Get(GuillotineCrossSc.HallucinationWalk)!;
        Assert.Equal((50, 10), (sce.Val2, sce.Val3));
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        Assert.Equal(flee + 50, p.Status.Flee);
        Assert.False(SkillImpls.Get(GuillotineCrossSkills.GC_HALLUCINATIONWALK)!.CheckCastBegin(env.Map, p, 1));
        env.Run(() => StatusChange.End(env.Map, p, GuillotineCrossSc.HallucinationWalk));
        Assert.True(p.Sc.Has(GuillotineCrossSc.HallucinationWalkPostDelay));
    }

    [Fact]
    public void RollingCutterCountsUpAndCrossRipperSlasherNeedsIt()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(GuillotineCrossSkills.GC_CROSSRIPPERSLASHER)!.CastEndDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        env.Advance(1000);
        Assert.Equal(hp, Combat.Hp(mob)); // no Rolling Cutter counter yet
        for (var i = 0; i < 12; i++) NoDamage(env, p, p, GuillotineCrossSkills.GC_ROLLINGCUTTER, 5);
        Assert.Equal(10, p.Sc.Get(GuillotineCrossSc.RollingCutter)!.Val1); // capped at 10
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp); // Rolling Cutter hit it
    }

    [Fact]
    public void CrossImpactJumpsBehindTheTarget()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 13, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => SkillImpls.Get(GuillotineCrossSkills.GC_CROSSIMPACT)!.CastEndDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        Assert.Equal((12, 10), (p.X, p.Y)); // the cell next to the target on the caster's side
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void CreateNewPoisonBrewsPoisons()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        foreach (var (id, n) in new[] { (7134, 1), (7155, 20), (7931, 1), (7937, 1) }) // Paralysis: db/re/produce_db.txt row 158
            p.Inventory.Add(new InventoryItem { Index = p.Inventory.Count, NameId = id, Amount = n, Identify = true });
        NoDamage(env, p, p, GuillotineCrossSkills.GC_CREATENEWPOISON, 1);
        Assert.Equal((GuillotineCrossSkills.GC_RESEARCHNEWPOISON, GuillotineCrossSkills.PoisonTrigger), (p.SkillState.MenuSkillId, p.SkillState.MenuSkillVal));
        // make_per 3000 + 500 * 10 = 80% per poison, 1 + rnd % 10 of them (skill.cpp:13055-13058)
        env.Run(() => ProduceMix.Request(env.Map, p, PoisonParalysis, 0, 0, 0));
        Assert.Equal(0, InventoryOps.Count(p, 7134)); // the materials are used either way
        Assert.InRange(InventoryOps.Count(p, PoisonParalysis), 0, 10);
    }
    [Fact]
    public void PoisoningWeaponListsPoisonsAndCoatsTheWeapon()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var client = (FakeClient)p.Client;
        p.Inventory.Add(new InventoryItem { Index = p.Inventory.Count, NameId = PoisonParalysis, Amount = 2, Identify = true });
        NoDamage(env, p, p, GuillotineCrossSkills.GC_POISONINGWEAPON, 5);
        var list = client.Of<RoServer.Protocol.ZcMakingarrowList>().Last();
        Assert.Equal(PoisonParalysis, (int)list.Items.Single().ItemId);
        Assert.Equal((GuillotineCrossSkills.GC_POISONINGWEAPON, 5), (p.SkillState.MenuSkillId, p.SkillState.MenuSkillVal));
        env.Run(() => SageSkills.SelectArrow(env.Map, p, PoisonParalysis));
        var pw = p.Sc.Get(GuillotineCrossSc.PoisoningWeapon)!;
        // skill.cpp:13602-13605: val1 = GC_RESEARCHNEWPOISON, val2 the poison, val3 = 2 + 2 x level
        Assert.Equal((10, GuillotineCrossSkills.ScParalyse, 12), (pw.Val1, pw.Val2, pw.Val3));
        Assert.Equal(1, InventoryOps.Count(p, PoisonParalysis));
        Assert.Equal(0, p.Sc.Get(GuillotineCrossSkills.ScParalyse)!.Val3); // the caster's part
        // battle.cpp:1988-1993: +10% on a melee hit
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        Assert.Equal(110, env.Run(() => GuillotineCrossSkills.PoisoningWeaponHit(p, mob, 100, 0x11, new MapBattleRandom(env.Map.Random))));
        Assert.Equal(100, env.Run(() => GuillotineCrossSkills.PoisoningWeaponHit(p, mob, 100, 0x41, new MapBattleRandom(env.Map.Random))));
    }

    [Fact]
    public void NewPoisonsDoNotStackAndParalyseSlows()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var flee = mob.Status.Flee;
        // skill_get_time2(GC_POISONINGWEAPON, 2): long enough to outlast tick_def2 (VIT + LUK) * 500 (status.cpp:9821-9829)
        env.Run(() => StatusChange.ScStart4(env.Map, p, mob, GuillotineCrossSkills.ScParalyse, 100, 10, 0, 1, 0, 300_000));
        Assert.True(mob.Sc.Has(GuillotineCrossSkills.ScParalyse));
        // status.cpp:10560-10565: a second poison does not take on the target
        Assert.False(env.Run(() => StatusChange.ScStart4(env.Map, p, mob, GuillotineCrossSkills.ScToxin, 100, 10, 0, 1, 0, 300_000)));
        env.Run(() => StatusChange.Recalc(env.Map, mob));
        Assert.Equal(flee - flee * 10 / 100, mob.Status.Flee);
    }

    [Fact]
    public void LeechesEndHurtsEverySecond()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => StatusChange.ScStart4(env.Map, p, mob, GuillotineCrossSkills.ScLeechesEnd, 100, 10, 0, 1, 0, 300_000));
        env.Advance(1000);
        // {VIT x (research level - 3)} + Max HP / 100 (status.cpp:14343-14351)
        Assert.Equal(hp - (mob.Status.Vit * 7 + mob.Status.MaxHp / 100), Combat.Hp(mob));
    }

    [Fact]
    public void VenomPressurePoisonsAndPoisonSmokeNeedsACoat()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        // 15 s (skill_get_time2(GC_POISONINGWEAPON, 1)) is resisted by (VIT + LUK) * 500 >= 15000 (status.cpp:9815-9820)
        var resists = env.AddMob("ORK_WARRIOR", 9, 10); // (24 + 10) * 500 = 17000
        Assert.Equal(0, env.Run(() => StatusChange.ScDef(env.Map, p, resists, GuillotineCrossSkills.ScOblivionCurse, 10000, 15_000, ScStart.NoRateDef, env.Data.StatusChanges.Get(GuillotineCrossSkills.ScOblivionCurse))));
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, GuillotineCrossSc.PoisoningWeapon, 100, 10, GuillotineCrossSkills.ScOblivionCurse, 12, 0, 60_000));
        var hit = false;
        for (var i = 0; i < 20 && !hit; i++)
        {
            env.Run(() => GuillotineCrossSkills.AfterAttack(env.Map, p, mob, GuillotineCrossSkills.GC_VENOMPRESSURE, 5, 100));
            hit = mob.Sc.Has(GuillotineCrossSkills.ScOblivionCurse);
        }
        Assert.True(hit);
        Assert.False(p.Sc.Has(GuillotineCrossSc.PoisoningWeapon)); // used up
        // without a coat Poison Smoke fails and places nothing
        env.Run(() => SkillImpls.Get(GuillotineCrossSkills.GC_POISONSMOKE)!.CastEndPos2(env.Map, p, 15, 15, 5, env.Clock.NowMs, 0));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == GuillotineCrossSkills.GC_POISONSMOKE);
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, GuillotineCrossSc.PoisoningWeapon, 100, 10, GuillotineCrossSkills.ScToxin, 12, 0, 60_000));
        env.Run(() => SkillImpls.Get(GuillotineCrossSkills.GC_POISONSMOKE)!.CastEndPos2(env.Map, p, 15, 15, 5, env.Clock.NowMs, 0));
        var g = SkillUnits.Groups(env.Map).Single(g => g.SkillId == GuillotineCrossSkills.GC_POISONSMOKE);
        Assert.Equal((GuillotineCrossSkills.ScToxin, 10), (g.Val2, g.Val3));
    }

    // ---- 2026-12-15 third-job leftovers ----

    [Fact]
    public void OblivionCurseOnTheTargetBlocksCastingAndAsksEveryThreeSeconds()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var t = env.AddPlayer(11, 10, out var client, baseLv: 99);
        env.Run(() => StatusChange.ScStart4(env.Map, p, t, GuillotineCrossSkills.ScOblivionCurse, 10000, 10, 0, 1, 0, 9_000));
        Assert.True(t.Sc.CantCast > 0); // SCS_NOCASTCOND with val3 1 (status.cpp:5683-5687)
        env.Advance(3100);
        Assert.Contains(client.Of<RoServer.Protocol.ZcEmotion>(), e => e.Gid == t.Id && e.Type == 1); // ET_QUESTION (status.cpp:14584-14590)
        env.Run(() => StatusChange.End(env.Map, t, GuillotineCrossSkills.ScOblivionCurse));
        Assert.Equal(0, t.Sc.CantCast);
        // the caster's part (val3 0) does not block
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, GuillotineCrossSkills.ScOblivionCurse, 10000, 10, 0, 0, 0, 9_000));
        Assert.Equal(0, p.Sc.CantCast);
    }

    [Fact]
    public void MagicMushroomMakesItsTargetCastAndSmile()
    {
        var env = new SkillEnv();
        Assert.True(env.Data.MagicMushroom.Count > 0); // db/magicmushroom_db.yml
        var p = Gx(env, 10, 10);
        var t = env.AddPlayer(11, 10, out var client, baseLv: 99);
        env.Run(() => StatusChange.ScStart4(env.Map, p, t, GuillotineCrossSkills.ScMagicMushroom, 10000, 10, 0, 1, 0, 9_000));
        env.Advance(4100);
        Assert.Contains(client.Of<RoServer.Protocol.ZcEmotion>(), e => e.Gid == t.Id && e.Type == 18); // ET_SMILE (status.cpp:14338)
        Assert.True(t.Sc.Has(GuillotineCrossSkills.ScMagicMushroom));
    }

    [Fact]
    public void MagicMushroomOnTheCasterCutsTheAfterCastDelay()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var sk = env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!; // no IgnoreStatus delay flag
        var before = UnitSkill.DelayFix(env.Data, p, sk, 5);
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, GuillotineCrossSkills.ScMagicMushroom, 10000, 10, 0, 0, 0, 60_000)); // val2 = 10
        Assert.Equal((int)(before * (double)(1 - 10f / 100)), UnitSkill.DelayFix(env.Data, p, sk, 5)); // skill.cpp:10466-10467
    }

    [Fact]
    public void VenomBleedAndVitalityActivationCutReflectedDamage()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var t = env.AddPlayer(11, 10, out _, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, Sc.ReflectShield, 10000, 10, 600_000)); // val2 = 40
        long Reflected()
        {
            p.Character.Hp = p.Character.MaxHp;
            env.Run(() => StatusDamage.Reflect(env.Map, BattleFlagType.Weapon, 1000, 0x11, 100, p, t, 0, env.Clock.NowMs));
            env.Advance(500);
            return p.Character.MaxHp - p.Character.Hp;
        }
        Assert.Equal(400, Reflected());
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, GuillotineCrossSkills.ScVenomBleed, 10000, 10, 0, 0, 0, 600_000)); // val2 = 30
        Assert.Equal(400 - 400 * 30 / 100, Reflected()); // battle.cpp:6893-6895
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RuneKnightSc.VitalityActivation, 10000, 1, 600_000));
        Assert.Equal((400 - 400 * 30 / 100) / 2, Reflected()); // battle_do_reflect (battle.cpp:5364-5365)
        env.Run(() => StatusChange.ScStart1(env.Map, p, t, WarlockSc.WhiteImprison, 10000, 1, 600_000));
        if (t.Sc.Has(WarlockSc.WhiteImprison)) Assert.Equal(0, Reflected()); // battle.cpp:6809-6812
    }

    [Fact]
    public void PhantomMenaceFindsTheCloaked()
    {
        var env = new SkillEnv();
        var p = Gx(env, 10, 10);
        var t = env.AddMob("ORK_WARRIOR", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, GuillotineCrossSc.CloakingExceed, 10000, 5, 600_000));
        Assert.True(t.Sc.Has(GuillotineCrossSc.CloakingExceed));
        Assert.True(StatusChange.IsHiding(t));
        NoDamage(env, p, p, GuillotineCrossSkills.GC_PHANTOMMENACE, 1);
        Assert.False(t.Sc.Has(GuillotineCrossSc.CloakingExceed)); // phantommenace.cpp:19-23 (skill.cpp:2721-2729: no hidden check)
    }
}
