using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// The revive step after pc_dead (Battle/DeathRevive.cs, status.cpp:1722-1750) and magic reflection
/// (Battle/MagicReflect.cs, skill.cpp:2280-2324 and 2780-2860) at rathena commit 1c33058.
/// </summary>
public sealed class DeathReviveAndReflectTests
{
    private static Player Fighter(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 1, baseLv: 99);
        p.Character.MaxSp = p.Character.Sp = 500;
        p.Character.Sp = 100;
        return p;
    }

    [Fact]
    public void IdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        Assert.Equal(DeathRevive.SL_KAIZEL, env.Data.Skills.IdOf("SL_KAIZEL"));
        Assert.Equal(DeathRevive.SL_KAITE, env.Data.Skills.IdOf("SL_KAITE"));
        Assert.Equal(MagicReflect.NPC_EARTHQUAKE, env.Data.Skills.IdOf("NPC_EARTHQUAKE"));
        var sc = env.Data.StatusChanges;
        Assert.Equal(DeathRevive.ScKaizel, sc.IdOf("KAIZEL"));
        Assert.Equal(MagicReflect.ScKaite, sc.IdOf("KAITE"));
        Assert.Equal(MagicReflect.ScMagicMirror, sc.IdOf("MAGICMIRROR"));
        Assert.Equal(MagicReflect.ScRefTPotion, sc.IdOf("REF_T_POTION"));
    }

    [Fact]
    public void KaizelRevivesWithTenPercentALevelAndKyrie()
    {
        var env = new SkillEnv();
        var p = Fighter(env, 10, 10, out var client);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, DeathRevive.ScKaizel, 100, 5, 600000));
        Assert.Equal(50, p.Sc.Get(DeathRevive.ScKaizel)!.Val2); // val2 = 10 * val1
        client.Clear();
        env.Run(() => Combat.StatusDamage(env.Map, mob, p, p.Character.Hp + 100, 0));
        Assert.False(p.IsDead);
        Assert.Equal(p.Character.MaxHp * 50 / 100, p.Character.Hp);
        Assert.Equal(100, p.Character.Sp); // per_sp 0
        Assert.False(p.Sc.Has(DeathRevive.ScKaizel)); // status_change_clear
        Assert.True(p.Sc.Has(Sc.Kyrie)); // sc_start(SC_KYRIE, 10, skill_get_time2(SL_KAIZEL))
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.ALL_RESURRECTION && u.TargetAid == (uint)p.Id);
        Assert.DoesNotContain(client.Of<ZcNotifyVanish>(), v => v.Gid == (uint)p.Id); // no clif_clearunit_area(CLR_DEAD)
    }

    [Fact]
    public void UltimateSacrificeRevivesWithFullHpAndSp()
    {
        var env = new SkillEnv();
        var p = Fighter(env, 10, 10, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ImperialGuardSc.UltimateS, 100, 1, 600000));
        env.Run(() => Combat.StatusDamage(env.Map, null, p, p.Character.Hp, 0));
        Assert.False(p.IsDead);
        Assert.Equal(p.Character.MaxHp, p.Character.Hp);
        Assert.Equal(p.Character.MaxSp, p.Character.Sp);
        Assert.False(p.Sc.Has(ImperialGuardSc.UltimateS));
        Assert.False(p.Sc.Has(Sc.Kyrie)); // only Kaizel gives Kyrie Eleison
    }

    [Fact]
    public void WithoutThemThePlayerDies()
    {
        var env = new SkillEnv();
        var p = Fighter(env, 10, 10, out var client);
        env.Run(() => Combat.StatusDamage(env.Map, null, p, p.Character.Hp, 0));
        Assert.True(p.IsDead);
        Assert.Contains(client.Of<ZcNotifyVanish>(), v => v.Gid == (uint)p.Id);
    }

    [Fact]
    public void KaizelOnlyWorksOnSoulLinkersOneselfOrFamily()
    {
        var env = new SkillEnv();
        var a = Fighter(env, 10, 10, out var ca);
        var b = Fighter(env, 11, 10, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, a, b, DeathRevive.SL_KAIZEL, 7, env.Clock.NowMs, 0));
        Assert.False(b.Sc.Has(DeathRevive.ScKaizel));
        Assert.True(a.Sc.Has(Sc.Stun)); // the caster is stunned for 500 ms
        Assert.NotEmpty(ca.Of<ZcAckTouseskill>());
        env.Advance(1000);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, a, a, DeathRevive.SL_KAIZEL, 7, env.Clock.NowMs, 0));
        Assert.Equal(70, a.Sc.Get(DeathRevive.ScKaizel)!.Val2);
        b.Character.PartnerId = a.CharId;
        a.Character.PartnerId = b.CharId;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, a, b, DeathRevive.SL_KAITE, 5, env.Clock.NowMs, 0));
        Assert.Equal(2, b.Sc.Get(MagicReflect.ScKaite)!.Val2); // 1 + 5 / 5 bounces
    }

    [Fact]
    public void KaiteBouncesTargetedMagicBackAndRunsOut()
    {
        var env = new SkillEnv();
        var p = Fighter(env, 10, 10, out _);
        var mob = env.AddMob("PORING", 13, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, MagicReflect.ScKaite, 100, 5, 600000));
        int mobHp = Combat.Hp(mob), hp = p.Character.Hp;
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Magic, p, p, mob, SkillIds.MG_FIREBOLT, 1, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.Equal(mobHp, Combat.Hp(mob));
        Assert.True(p.Character.Hp < hp);
        Assert.Equal(1, mob.Sc.Get(MagicReflect.ScKaite)!.Val2);
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Magic, p, p, mob, SkillIds.MG_FIREBOLT, 1, env.Clock.NowMs, 0));
        Assert.False(mob.Sc.Has(MagicReflect.ScKaite)); // the last bounce ends it
        env.Advance(2000);
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Magic, p, p, mob, SkillIds.MG_FIREBOLT, 1, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < mobHp); // no Kaite left: the bolt hits
    }

    [Fact]
    public void ReflectionRules()
    {
        var env = new SkillEnv();
        var p = Fighter(env, 10, 10, out _);
        var mob = env.AddMob("PORING", 13, 10);
        var boss = env.AddMob("BAPHOMET", 15, 10);
        Assert.Equal(Data.MobClass.Boss, boss.Data.Class);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MagicReflect.ScKaite, 100, 10, 600000));
        Assert.Equal(0, env.Run(() => MagicReflect.Check(env.Map, mob, p, targeted: false))); // Renewal: no splash
        Assert.Equal(0, env.Run(() => MagicReflect.Check(env.Map, boss, p, targeted: true))); // CLASS_BOSS casters
        Assert.Equal(2, env.Run(() => MagicReflect.Check(env.Map, mob, p, targeted: true)));
        // Maya (bMagicDamageReturn) bypasses the boss check, only for targeted magic
        p.Status.Bonus.MagicDamageReturn = 100;
        Assert.Equal(1, env.Run(() => MagicReflect.Check(env.Map, boss, p, targeted: true)));
        Assert.Equal(0, env.Run(() => MagicReflect.Check(env.Map, boss, p, targeted: false)));
        // SC_DEADLY_DEFEASANCE nulls every magic reflection
        env.Run(() => StatusChange.ScStart1(env.Map, mob, p, ArchMageSc.DeadlyDefeasance, 100, 1, 600000));
        Assert.Equal(0, env.Run(() => MagicReflect.Check(env.Map, mob, p, targeted: true)));
    }

    [Fact]
    public void ReflectedDamageIsCutByTheCastersReturnReductions()
    {
        var env = new SkillEnv();
        var p = Fighter(env, 10, 10, out _);
        var mob = env.AddMob("PORING", 13, 10);
        var dmg = new SkillDamage(1000, 0, DamageType.Normal, DamageLevel.Def, 1, 0, 0, 0x02);
        // MG_FIREBOLT is fire; a level 1 player is neutral 1: 100%
        Assert.Equal(1000, env.Run(() => MagicReflect.Damage(env.Map, mob, p, dmg, SkillIds.MG_FIREBOLT, 1, 2)).Damage1);
        p.Status.Bonus.ReduceDamageReturn = 30;
        Assert.Equal(700, env.Run(() => MagicReflect.Damage(env.Map, mob, p, dmg, SkillIds.MG_FIREBOLT, 1, 2)).Damage1);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MagicReflect.ScRefTPotion, 100, 1, 600000));
        Assert.Equal(1, env.Run(() => MagicReflect.Damage(env.Map, mob, p, dmg, SkillIds.MG_FIREBOLT, 1, 2)).Damage1); // at least div
        // Magic Mirror turns the hit into a melee weapon hit
        Assert.Equal(0x0211, env.Run(() => MagicReflect.Damage(env.Map, mob, p, dmg, SkillIds.MG_FIREBOLT, 1, 3)).Flag);
    }

    [Fact]
    public void KaiteTakesFourTimesFromMelee()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 13, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, MagicReflect.ScKaite, 100, 1, 600000));
        Assert.Equal(400, MagicReflect.KaiteMelee(mob, 100, 0x0011)); // BF_WEAPON | BF_SHORT
        Assert.Equal(100, MagicReflect.KaiteMelee(mob, 100, 0x0041)); // BF_LONG
        Assert.Equal(100, MagicReflect.KaiteMelee(mob, 100, 0x0012)); // BF_MAGIC | BF_SHORT
    }
}
