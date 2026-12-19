using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Sage skills (Skills/SageSkills.cs).</summary>
public sealed class SageSkillTests
{
    private static Player Sage(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 16 /* JOB_SAGE */, baseLv: 99, intStat: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("MG_", StringComparison.Ordinal) || s.Name.StartsWith("SA_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        p.Character.Sp = p.Character.MaxSp = 2000;
        return p;
    }

    [Fact]
    public void StatusIdsMatchTheStatusDatabase()
    {
        var db = new SkillEnv().Data.StatusChanges;
        Assert.Equal(SageSc.MagicRod, db.IdOf("SC_MAGICROD"));
        Assert.Equal(SageSc.AutoSpell, db.IdOf("SC_AUTOSPELL"));
        Assert.Equal(SageSc.FireWeapon, db.IdOf("SC_FIREWEAPON"));
        Assert.Equal(SageSc.EarthWeapon, db.IdOf("SC_EARTHWEAPON"));
        Assert.Equal(SageSc.Volcano, db.IdOf("SC_VOLCANO"));
        Assert.Equal(SageSc.ViolentGale, db.IdOf("SC_VIOLENTGALE"));
        Assert.Equal(MonkSc.Combo, db.IdOf("SC_COMBO"));
        Assert.Equal(MonkSc.BladeStop, db.IdOf("SC_BLADESTOP"));
        Assert.Equal(MonkSc.SteelBody, db.IdOf("SC_STEELBODY"));
    }

    [Fact]
    public void HindsightListsTheBoltsAndTheChoiceStartsAutoSpell()
    {
        var env = new SkillEnv();
        var p = Sage(env, 10, 10, out var client);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.SA_AUTOSPELL, 4, env.Clock.NowMs, 0));
        var list = client.Of<ZcAutospelllist>().Single().Skills.Select(s => s.SkillId).ToList();
        Assert.Equal([SkillIds.MG_FIREBOLT, SkillIds.MG_COLDBOLT, SkillIds.MG_LIGHTNINGBOLT, SkillIds.MG_SOULSTRIKE, SkillIds.MG_FIREBALL], list);
        // Frost Diver needs Auto Spell above 6: not offered at 4
        env.Run(() => SageSkills.SelectAutoSpell(env.Map, p, SkillIds.MG_FROSTDIVER));
        Assert.False(p.Sc.Has(SageSc.AutoSpell));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.SA_AUTOSPELL, 10, env.Clock.NowMs, 0));
        env.Run(() => SageSkills.SelectAutoSpell(env.Map, p, SkillIds.MG_FIREBOLT));
        var sce = p.Sc.Get(SageSc.AutoSpell)!;
        Assert.Equal((10, SkillIds.MG_FIREBOLT, 5, 20), (sce.Val1, sce.Val2, sce.Val3, sce.Val4));
        Assert.Equal(0, p.SkillState.MenuSkillId);
    }

    [Fact]
    public void AutoSpellCastsOnNormalHits()
    {
        var env = new SkillEnv();
        var p = Sage(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 11, 10);
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, SageSc.AutoSpell, 100, 10, SkillIds.MG_FIREBOLT, 3, 0, 60_000));
        p.Sc.Get(SageSc.AutoSpell)!.Val4 = 100; // always
        env.Run(() => Combat.BattleWeaponAttack(env.Map, p, mob, env.Clock.NowMs));
        Assert.Contains(client.Of<ZcNotifySkill>(), d => d.SkillId == SkillIds.MG_FIREBOLT);
        Assert.True(p.Character.Sp < 2000);
    }

    [Fact]
    public void EndowsNeedAWeaponAndChangeTheElement()
    {
        var env = new SkillEnv();
        var p = Sage(env, 10, 10, out var client);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.SA_FLAMELAUNCHER, 5, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(SageSc.FireWeapon));
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == SkillIds.SA_FLAMELAUNCHER);
        p.Status.Weapon = 1; // a dagger
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.SA_FLAMELAUNCHER, 5, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(SageSc.FireWeapon));
        Assert.Equal(3, p.Status.Rhw.Ele); // ELE_FIRE
    }

    [Fact]
    public void MagicRodAbsorbsABoltForSp()
    {
        var env = new SkillEnv();
        var caster = Sage(env, 10, 10, out _);
        var rod = Sage(env, 14, 10, out _);
        rod.Character.Sp = 100;
        var hp = rod.Character.Hp;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, rod, rod, SkillIds.SA_MAGICROD, 5, env.Clock.NowMs, 0));
        Assert.Equal(100, rod.Sc.Get(SageSc.MagicRod)!.Val2);
        var hit = env.Run(() => SkillAttack.Calc(env.Map, BattleFlagType.Magic, caster, rod, SkillIds.MG_COLDBOLT, 5, 0));
        Assert.True(hit.Total > 0);
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Magic, caster, caster, rod, SkillIds.MG_COLDBOLT, 5, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.Equal(hp, rod.Character.Hp);
        var boltSp = env.Data.Skills.Get(SkillIds.MG_COLDBOLT)!.Require.Sp[4];
        Assert.Equal(100 + boltSp, rod.Character.Sp); // val2 = 100% of the bolt's SP
    }

    [Fact]
    public void SpellBreakerCancelsTheCastAndDrainsItsSp()
    {
        var env = new SkillEnv();
        var breaker = Sage(env, 10, 10, out _);
        var target = Sage(env, 14, 10, out var targetClient);
        var mob = env.AddMob("GOLEM", 20, 10);
        target.Character.Sp = 500;
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, target, mob.Id, SkillIds.MG_FIREBALL, 10)));
        Assert.True(target.Cast.Casting);
        var spAfterStart = target.Character.Sp;
        breaker.Character.Sp = 100;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, breaker, target, SkillIds.SA_SPELLBREAKER, 5, env.Clock.NowMs, 0));
        Assert.False(target.Cast.Casting);
        Assert.Contains(targetClient.Of<ZcDispel>(), d => d.Gid == target.Id);
        var fireballSp = env.Data.Skills.Get(SkillIds.MG_FIREBALL)!.Require.Sp[9];
        Assert.Equal(spAfterStart - fireballSp, target.Character.Sp);
        Assert.Equal(100 + fireballSp * 100 / 100, breaker.Character.Sp); // level 5 gives back 100%
    }

    [Fact]
    public void DispellRemovesBuffsFromPartyMembers()
    {
        var env = new SkillEnv(seed: 3);
        var sage = Sage(env, 10, 10, out _);
        var ally = Sage(env, 11, 10, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, sage, ally, Sc.Blessing, 100, 10, 60_000));
        // not in a party and no PvP: nothing happens
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, sage, ally, SkillIds.SA_DISPELL, 5, env.Clock.NowMs, 0));
        Assert.True(ally.Sc.Has(Sc.Blessing));
        sage.Character.PartyId = ally.Character.PartyId = 7;
        for (var i = 0; i < 10 && ally.Sc.Has(Sc.Blessing); i++) // 100% at level 5
            env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, sage, ally, SkillIds.SA_DISPELL, 5, env.Clock.NowMs, 0));
        Assert.False(ally.Sc.Has(Sc.Blessing));
    }

    [Fact]
    public void VolcanoGivesItsStatusOnTheFieldAndOnlyOneFieldPerCaster()
    {
        var env = new SkillEnv();
        var p = Sage(env, 10, 10, out _);
        var batk = p.Status.Batk;
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 10, 10, SkillIds.SA_VOLCANO, 5, env.Clock.NowMs, 0));
        env.Advance(200);
        var vol = p.Sc.Get(SageSc.Volcano)!;
        Assert.Equal((30, 20), (vol.Val2, vol.Val3));
        Assert.Equal(batk + 30, p.Status.Batk);
        Assert.Equal(100 + 20, WeaponAttack.AttrFix(env.Data, new MapBattleRandom(env.Map.Random), 100, 3, 0, 1, 0, p.Sc));
        // Deluge replaces it
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 10, 10, SkillIds.SA_DELUGE, 5, env.Clock.NowMs, 0));
        Assert.Single(SkillUnits.Groups(env.Map), g => g.SrcId == p.Id);
        env.Advance(300);
        Assert.False(p.Sc.Has(SageSc.Volcano));
        Assert.True(p.Sc.Has(SageSc.Deluge));
        // walking off ends it
        env.Run(() => Knockback.MovePos(env.Map, p, 30, 30, true, false));
        env.Advance(300);
        Assert.False(p.Sc.Has(SageSc.Deluge));
    }

    [Fact]
    public void LandProtectorClearsAndBlocksOtherUnits()
    {
        var env = new SkillEnv();
        var p = Sage(env, 10, 10, out _);
        var other = Sage(env, 12, 12, out _);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, other, 20, 20, SkillIds.MG_SAFETYWALL, 10, env.Clock.NowMs, 0));
        Assert.NotNull(SkillUnits.FindOnCell(env.Map, 20, 20, SkillIds.MG_SAFETYWALL));
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 20, 20, SkillIds.SA_LANDPROTECTOR, 5, env.Clock.NowMs, 0));
        Assert.Null(SkillUnits.FindOnCell(env.Map, 20, 20, SkillIds.MG_SAFETYWALL));
        Assert.True(env.Map.Cells.HasCell(20, 20, Data.MapCells.CellLandProtector));
        // a new Safety Wall on it is not placed
        env.Run(() => UnitSkill.CastEndPos2(env.Map, other, 20, 20, SkillIds.MG_SAFETYWALL, 10, env.Clock.NowMs, 0));
        Assert.Null(SkillUnits.FindOnCell(env.Map, 20, 20, SkillIds.MG_SAFETYWALL));
        // the cell flag goes away with the field
        env.Advance(env.Data.Skills.Get(SkillIds.SA_LANDPROTECTOR)!.GetTime(5) + 1000);
        Assert.False(env.Map.Cells.HasCell(20, 20, Data.MapCells.CellLandProtector));
    }
}
