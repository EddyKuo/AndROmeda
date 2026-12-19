using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Bard and Dancer skills (Skills/BardSkills.cs): Renewal songs as area buffs, ensembles, Encore.</summary>
public sealed class BardSkillTests
{
    private static Player Performer(SkillEnv env, int x, int y, bool bard, out FakeClient client, int party = 0)
    {
        var p = env.AddPlayer(x, y, out client, job: (short)(bard ? 19 : 20), baseLv: 99, dex: 99);
        p.Character.Sex = bard ? "M" : "F";
        p.Character.JobLevel = 50;
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("BA_", StringComparison.Ordinal)
                     || s.Name.StartsWith("DC_", StringComparison.Ordinal) || s.Name.StartsWith("BD_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        Recalc(env, p);
        p.Character.Sp = p.Character.MaxSp = 2000;
        if (party != 0) p.Character.PartyId = party;
        return p;
    }

    private static void Recalc(SkillEnv env, Player p)
    {
        p.Status = env.Data.Status.Calc(p);
        p.Status.Weapon = p.Character.Sex == "M" ? 13 : 14; // W_MUSICAL / W_WHIP
    }

    [Fact]
    public void StatusIdsMatchTheStatusDatabase()
    {
        var db = new SkillEnv().Data.StatusChanges;
        Assert.Equal(BardSc.Whistle, db.IdOf("SC_WHISTLE"));
        Assert.Equal(BardSc.DontForgetMe, db.IdOf("SC_DONTFORGETME"));
        Assert.Equal(BardSc.Service4U, db.IdOf("SC_SERVICE4U"));
        Assert.Equal(BardSc.Rokisweil, db.IdOf("SC_ROKISWEIL"));
        Assert.Equal(BardSc.DrumBattle, db.IdOf("SC_DRUMBATTLE"));
        Assert.Equal(BardSc.EternalChaos, db.IdOf("SC_ETERNALCHAOS"));
        Assert.Equal(BardSc.EnsembleFatigue, db.IdOf("SC_ENSEMBLEFATIGUE"));
        Assert.Equal(BardSc.Adaptation, db.IdOf("SC_ADAPTATION"));
        Assert.Equal(BardSc.Hallucination, db.IdOf("SC_HALLUCINATION"));
        Assert.Equal(BardSc.WinkCharm, db.IdOf("SC_WINKCHARM"));
    }

    [Fact]
    public void PerfectTablatureBuffsThePartyAroundTheBard()
    {
        var env = new SkillEnv();
        var bard = Performer(env, 10, 10, true, out var client, party: 3);
        var member = env.AddPlayer(12, 10, out _);
        member.Character.PartyId = 3;
        var stranger = env.AddPlayer(11, 11, out _);
        var flee = member.Status.Flee;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, bard, bard, SkillIds.BA_WHISTLE, 10, env.Clock.NowMs, 0));
        var w = member.Sc.Get(BardSc.Whistle)!;
        Assert.Equal((38, 50), (w.Val2, w.Val3));
        Assert.Equal(flee + 38, member.Status.Flee);
        Assert.True(bard.Sc.Has(BardSc.Whistle));
        Assert.False(stranger.Sc.Has(BardSc.Whistle));
        Assert.Equal(SkillIds.BA_WHISTLE, bard.SkillState.SkillIdDance);
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.BA_WHISTLE);
    }

    [Fact]
    public void SlowGraceSlowsEnemiesAndUglyDanceDrainsSp()
    {
        var env = new SkillEnv();
        var dancer = Performer(env, 10, 10, false, out _);
        var mob = env.AddMob("GOLEM", 12, 10);
        var enemy = Performer(env, 11, 11, true, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, dancer, dancer, SkillIds.DC_DONTFORGETME, 10, env.Clock.NowMs, 0));
        Assert.True(mob.Sc.Has(BardSc.DontForgetMe));
        Assert.False(dancer.Sc.Has(BardSc.DontForgetMe));
        Assert.Equal(StatusChangeCalc.Speed(new StatusChanges(), 150) * 125 / 100, StatusChangeCalc.Speed(mob.Sc, 150));
        // players are not enemies outside PvP: Ugly Dance leaves the Bard alone
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, dancer, dancer, SkillIds.DC_UGLYDANCE, 5, env.Clock.NowMs, 0));
        Assert.Equal(2000, enemy.Character.Sp);
    }

    [Fact]
    public void EnsemblesNeedAPartnerAndTireBoth()
    {
        var env = new SkillEnv();
        var bard = Performer(env, 10, 10, true, out var client, party: 5);
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, bard, bard.Id, SkillIds.BD_DRUMBATTLEFIELD, 5)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == SkillIds.BD_DRUMBATTLEFIELD && f.Cause == 0);
        var dancer = Performer(env, 11, 10, false, out _, party: 5);
        dancer.Skills[SkillIds.BD_DRUMBATTLEFIELD] = 1;
        var ok = env.Run(() => UnitSkill.UseId(env.Map, bard, bard.Id, SkillIds.BD_DRUMBATTLEFIELD, 5));
        Assert.True(ok);
        env.Advance(3000);
        Recalc(env, bard);
        var drum = bard.Sc.Get(BardSc.DrumBattle)!;
        Assert.Equal(3, drum.Val1); // (1 + 5) / 2
        Assert.True(bard.Sc.Has(BardSc.EnsembleFatigue));
        Assert.True(dancer.Sc.Has(BardSc.EnsembleFatigue));
        Assert.True(dancer.Sc.Has(BardSc.DrumBattle));
        // tired: no skills but Special Singer
        Assert.False(BardSkills.Allows(bard, SkillIds.BA_WHISTLE));
        Assert.True(BardSkills.Allows(bard, SkillIds.CG_SPECIALSINGER));
    }

    [Fact]
    public void EncoreRecastsTheLastSongForHalfTheSp()
    {
        var env = new SkillEnv();
        var bard = Performer(env, 10, 10, true, out var client);
        var full = env.Data.Skills.Get(SkillIds.BA_WHISTLE)!.Require.Sp[9];
        Assert.False(env.Run(() => UnitSkill.UseId(env.Map, bard, bard.Id, SkillIds.BD_ENCORE, 1))); // no song yet
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, bard, bard, SkillIds.BA_WHISTLE, 10, env.Clock.NowMs, 0));
        env.Run(() => StatusChange.End(env.Map, bard, BardSc.Whistle));
        Recalc(env, bard);
        env.Advance(5000);
        bard.Character.Sp = 500;
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, bard, bard.Id, SkillIds.BD_ENCORE, 1)));
        Assert.Equal(full / 2, UnitSkill.Requirement(bard, env.Data.Skills.Get(SkillIds.BA_WHISTLE)!, 10).Sp);
        env.Advance(5000);
        Assert.True(bard.Sc.Has(BardSc.Whistle));
        Assert.Equal(500 - full / 2, bard.Character.Sp); // Encore itself is free, the song half price
        Assert.Equal(0, bard.SkillState.SkillIdOld);
    }

    [Fact]
    public void AdaptationAndPoemOfBragiAndIntoTheAbyss()
    {
        var env = new SkillEnv();
        var bard = Performer(env, 10, 10, true, out _);
        var whistle = env.Data.Skills.Get(SkillIds.BA_WHISTLE)!;
        var full = UnitSkill.Requirement(bard, whistle, 10).Sp;
        env.Run(() => StatusChange.ScStart1(env.Map, bard, bard, BardSc.Adaptation, 100, 1, 60_000));
        Assert.Equal(full - full * 20 / 100, UnitSkill.Requirement(bard, whistle, 10).Sp);

        var bolt = env.Data.Skills.Get(SkillIds.MG_FIREBALL)!;
        var cast = UnitSkill.VfCastFix(env.Data, bard, bolt, 10, 2000);
        env.Run(() => StatusChange.ScStart1(env.Map, bard, bard, BardSc.PoemBragi, 100, 10, 60_000));
        Assert.Equal(20, bard.Sc.Get(BardSc.PoemBragi)!.Val2);
        Assert.True(UnitSkill.VfCastFix(env.Data, bard, bolt, 10, 2000) < cast);
        var warp = env.Data.Skills.Get(SkillIds.AL_WARP)!;
        Assert.NotEmpty(UnitSkill.Requirement(bard, warp, 4).Items);
        env.Run(() => StatusChange.ScStart1(env.Map, bard, bard, BardSc.IntoAbyss, 100, 5, 60_000));
        Assert.Empty(UnitSkill.Requirement(bard, warp, 4).Items);
    }

    [Fact]
    public void FrostJokerFreezesEveryoneAroundLater()
    {
        var env = new SkillEnv(seed: 5);
        var bard = Performer(env, 10, 10, true, out _);
        var mobs = Enumerable.Range(0, 6).Select(i => env.AddMob("PORING", 8 + i, 12)).ToList();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, bard, bard, SkillIds.BA_FROSTJOKER, 5, env.Clock.NowMs, 0));
        Assert.DoesNotContain(mobs, m => m.Sc.Has(Sc.Freeze));
        env.Advance(3100);
        Assert.Contains(mobs, m => m.Sc.Has(Sc.Freeze)); // 40% each
    }

    [Fact]
    public void UnchainedSerenadeRatioUsesTheJobLevel()
    {
        var env = new SkillEnv();
        var bard = Performer(env, 10, 10, true, out _);
        var side = Combat.Side(bard);
        var r = 100;
        SkillImpls.Get(SkillIds.BA_DISSONANCE)!.CalculateSkillRatio(side, side, 5, ref r, 0);
        Assert.Equal((100 + 10 + 250) * 50 / 10, r);
    }
}
