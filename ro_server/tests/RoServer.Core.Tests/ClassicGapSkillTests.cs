using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>The first / second job skills of Skills/ClassicGapSkills.cs and their statuses.</summary>
public sealed class ClassicGapSkillTests
{
    private static void Self(SkillEnv env, Player p, int skillId, int lv) =>
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, skillId, lv, env.Clock.NowMs, 0));

    private static int Ratio(SkillEnv env, Unit src, Unit target, int skillId, int lv)
    {
        var r = 100;
        env.Run(() => SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(src), Combat.Side(target), lv, ref r, 0));
        return r;
    }

    [Fact]
    public void EverySkillIsRegistered()
    {
        foreach (var id in new[]
                 {
                     ClassicGapSkills.SM_AUTOBERSERK, ClassicGapSkills.AC_MAKINGARROW, ClassicGapSkills.AC_CHARGEARROW,
                     ClassicGapSkills.MC_CARTREVOLUTION, ClassicGapSkills.MC_CHANGECART, ClassicGapSkills.MC_LOUD,
                     ClassicGapSkills.MC_CARTDECORATE, ClassicGapSkills.AL_HOLYLIGHT, ClassicGapSkills.MG_ENERGYCOAT,
                     SkillIds.AM_TWILIGHT1, ClassicGapSkills.NV_HELPANGEL,
                 })
            Assert.NotNull(SkillImpls.Get(id));
    }

    [Fact]
    public void AutoBerserkProvokesBelowAQuarterHp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 1, baseLv: 50);
        Self(env, p, ClassicGapSkills.SM_AUTOBERSERK, 1);
        Assert.True(p.Sc.Has(Sc.AutoBerserk));
        env.Advance(200);
        Assert.False(p.Sc.Has(Sc.Provoke)); // full HP
        p.Character.Hp = p.Character.MaxHp / 5;
        env.Advance(200);
        var prov = p.Sc.Get(Sc.Provoke)!;
        Assert.Equal((10, 1, 32), (prov.Val1, prov.Val4, prov.Val2));
        p.Character.Hp = p.Character.MaxHp;
        env.Advance(200);
        Assert.False(p.Sc.Has(Sc.Provoke));
        // the provoke goes with the status when toggled off
        p.Character.Hp = 1;
        env.Advance(200);
        Assert.True(p.Sc.Has(Sc.Provoke));
        Self(env, p, ClassicGapSkills.SM_AUTOBERSERK, 1);
        Assert.False(p.Sc.Has(Sc.AutoBerserk));
        Assert.False(p.Sc.Has(Sc.Provoke));
        Assert.Equal(0, ClassicGapSkills.ConsumeSp(p, ClassicGapSkills.SM_AUTOBERSERK, 1));
    }

    [Fact]
    public void ArrowCraftingTurnsABottleIntoIronArrows()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 3);
        var bottle = env.Data.Items.Get("Empty_Bottle")!.Id;
        var iron = env.Data.Items.Get("Iron_Arrow")!.Id;
        Assert.Contains(env.Data.CreateArrow.Get(bottle)!.Created, c => c == (iron, 2));
        p.Inventory.Add(new InventoryItem { Index = 0, NameId = bottle, Amount = 1, Identify = true });
        Self(env, p, ClassicGapSkills.AC_MAKINGARROW, 1);
        var list = client.Of<ZcMakingarrowList>().Last();
        Assert.Equal([(uint)bottle], list.Items.Select(i => i.ItemId));
        Assert.Equal(ClassicGapSkills.AC_MAKINGARROW, p.SkillState.MenuSkillId);
        env.Run(() => SageSkills.SelectArrow(env.Map, p, bottle));
        Assert.DoesNotContain(p.Inventory, i => i.NameId == bottle && i.Amount > 0);
        Assert.Equal(2, p.Inventory.Where(i => i.NameId == iron).Sum(i => i.Amount));
        Assert.Equal(0, p.SkillState.MenuSkillId);
    }

    [Fact]
    public void DamageRatios()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 5);
        var mob = env.AddMob("PORING", 11, 10);
        Assert.Equal(150, Ratio(env, p, mob, ClassicGapSkills.AC_CHARGEARROW, 1));
        Assert.Equal(150, Ratio(env, p, mob, ClassicGapSkills.MC_CARTREVOLUTION, 1)); // empty cart
        Assert.Equal(250, Ratio(env, mob, p, ClassicGapSkills.MC_CARTREVOLUTION, 1)); // monsters: max damage
        Assert.Equal(125, Ratio(env, p, mob, ClassicGapSkills.AL_HOLYLIGHT, 1));
    }

    [Fact]
    public void CrazyUproarAddsStrAndBaseAtk()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 5, baseLv: 30);
        var (str, batk) = (p.Status.Str, p.Status.Batk);
        Self(env, p, ClassicGapSkills.MC_LOUD, 1);
        Assert.True(p.Sc.Has(ClassicGapSc.Loud));
        Assert.Equal(str + 4, p.Status.Str);
        Assert.True(p.Status.Batk >= batk + 30);
    }

    [Fact]
    public void EnergyCoatCutsDamageAndDrainsSp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 2, baseLv: 50, intStat: 50);
        Self(env, p, ClassicGapSkills.MG_ENERGYCOAT, 1);
        Assert.True(p.Sc.Has(ElementalMasterSc.EnergyCoat));
        p.Character.Sp = p.Character.MaxSp;
        var maxSp = p.Character.MaxSp;
        // full SP: the 80~99% step, 30% off, 3% of max SP taken
        Assert.Equal(700, ClassicGapSkills.EnergyCoat(p, 1000, 0x01, 0));
        Assert.Equal(maxSp - 30 * maxSp / 1000, p.Character.Sp);
        Assert.Equal(1000, ClassicGapSkills.EnergyCoat(p, 1000, 0x04 /* BF_MISC */, 0));
        Assert.Equal(1000, ClassicGapSkills.EnergyCoat(p, 1000, 0x01, 485 /* WS_CARTTERMINATION */));
        // no SP left: the status ends
        p.Character.Sp = 0;
        env.Run(() => ClassicGapSkills.EnergyCoat(p, 1000, 0x02, 0));
        Assert.False(p.Sc.Has(ElementalMasterSc.EnergyCoat));
    }

    [Fact]
    public void HelpAngelHealsEverySecond()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 23 /* JOB_SUPER_NOVICE */, baseLv: 99);
        Self(env, p, ClassicGapSkills.NV_HELPANGEL, 1);
        var e = p.Sc.Get(ClassicGapSc.HelpAngel)!;
        Assert.Equal(20, e.Val4); // 20 seconds
        p.Character.Hp = 1;
        p.Character.Sp = 0;
        env.Advance(1000);
        Assert.Equal(Math.Min(1001, p.Character.MaxHp), p.Character.Hp);
        Assert.Equal(Math.Min(350, p.Character.MaxSp), p.Character.Sp);
        env.Advance(25_000);
        Assert.False(p.Sc.Has(ClassicGapSc.HelpAngel));
    }

    [Fact]
    public void DecorateCartOffersThreeLooks()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 5);
        Self(env, p, ClassicGapSkills.MC_CARTDECORATE, 1);
        var pkt = client.Of<ZcSelectcart>().Single();
        Assert.Equal((uint)p.Id, pkt.Aid);
        Assert.Equal(new byte[] { 10, 11, 12 }, pkt.Carts.Select(c => c.Value));
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == ClassicGapSkills.MC_CARTDECORATE);
    }

    [Fact]
    public void TwilightAlchemyFailsWithoutMaterials()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 18 /* JOB_ALCHEMIST */, baseLv: 99);
        Self(env, p, SkillIds.AM_TWILIGHT1, 1);
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == SkillIds.AM_TWILIGHT1);
        Assert.DoesNotContain(p.Inventory, i => i.NameId == 504);
    }
}
