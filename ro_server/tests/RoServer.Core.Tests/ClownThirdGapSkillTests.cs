using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Clown / Gypsy skills (Skills/ClownSkills.cs) and the third-job gaps (Skills/ThirdJobGapSkills.cs).</summary>
public sealed class ClownThirdGapSkillTests
{
    private static Player Clown(SkillEnv env, int x, int y, out FakeClient client, bool male = true, int party = 0)
    {
        var p = env.AddPlayer(x, y, out client, job: (short)(male ? 4020 : 4021) /* JOB_CLOWN / JOB_GYPSY */, baseLv: 99, dex: 99);
        p.Character.Sex = male ? "M" : "F";
        p.Character.JobLevel = 50;
        if (party != 0) p.Character.PartyId = party;
        p.Character.Sp = p.Character.MaxSp = 2000;
        return p;
    }

    private static void Self(SkillEnv env, Player p, int skillId, int lv) =>
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, skillId, lv, env.Clock.NowMs, 0));

    [Fact]
    public void StatusIdsMatchTheStatusDatabase()
    {
        var db = new SkillEnv().Data.StatusChanges;
        Assert.Equal(ClownSc.Marionette, db.IdOf("SC_MARIONETTE"));
        Assert.Equal(ClownSc.Marionette2, db.IdOf("SC_MARIONETTE2"));
        Assert.Equal(ClownSc.Hermode, db.IdOf("SC_HERMODE"));
        Assert.Equal(ClownSc.Dancing, db.IdOf("SC_DANCING"));
        Assert.Equal(ClownSc.TarotCard, db.IdOf("SC_TAROTCARD"));
        Assert.Equal(ClownSc.IncAtkRate, db.IdOf("SC_INCATKRATE"));
        Assert.Equal(ThirdJobGapSc.FullThrottle, db.IdOf("SC_FULL_THROTTLE"));
        Assert.Equal(ThirdJobGapSc.Rebound, db.IdOf("SC_REBOUND"));
        Assert.Equal(ThirdJobGapSc.Netherworld, db.IdOf("SC_NETHERWORLD"));
        Assert.Equal(ThirdJobGapSc.IllusionDoping, db.IdOf("SC_ILLUSIONDOPING"));
    }

    [Fact]
    public void EverySkillHasAClass()
    {
        foreach (var id in new[]
                 {
                     ClownSkills.CG_ARROWVULCAN, ClownSkills.CG_MOONLIT, ClownSkills.CG_MARIONETTE, ClownSkills.CG_HERMODE,
                     ClownSkills.CG_TAROTCARD, SkillIds.CG_SPECIALSINGER, ThirdJobGapSkills.ALL_FULL_THROTTLE,
                     ThirdJobGapSkills.SO_ELEMENTAL_SHIELD, ThirdJobGapSkills.WM_POEMOFNETHERWORLD, ThirdJobGapSkills.WM_RANDOMIZESPELL,
                     ThirdJobGapSkills.GN_ILLUSIONDOPING, ThirdJobGapSkills.SC_ESCAPE,
                 })
            Assert.NotNull(SkillImpls.Get(id));
    }

    [Fact]
    public void ADancingClownCastsOnlyWhatMayBeCastWhilePerforming() // status.cpp:2145-2163
    {
        var env = new SkillEnv();
        var p = Clown(env, 10, 10, out _);
        bool Blocked(int id) => env.Run(() => ClownSkills.Blocks(p, env.Data.Skills.Get(id)!));
        Assert.False(Blocked(ClownSkills.CG_ARROWVULCAN));
        env.Run(() => StatusChange.Start(env.Map, p, p, ClownSc.Dancing, 10000, ClownSkills.CG_MOONLIT, 0, 0, 0, 60_000, ScStart.NoAvoid));
        Assert.True(p.Sc.Has(ClownSc.Dancing));
        Assert.True(Blocked(ClownSkills.CG_ARROWVULCAN));
        Assert.False(Blocked(SkillIds.BD_ADAPTATION)); // AllowWhenPerforming
        Assert.True(Blocked(MinstrelSkills.WM_METALICSOUND));
        p.Skills[MinstrelSkills.WM_LESSON] = 5; // third-job skills while dancing
        Assert.False(Blocked(MinstrelSkills.WM_METALICSOUND));
        Assert.True(Blocked(ClownSkills.CG_ARROWVULCAN));
    }

    [Fact]
    public void VulcanArrowRenewalRatio()
    {
        var env = new SkillEnv();
        var p = Clown(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 12, 10);
        var r = 100;
        env.Run(() => SkillImpls.Get(ClownSkills.CG_ARROWVULCAN)!.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), 10, ref r, 0));
        Assert.Equal(100 + 400 + 1000, r); // RE_LVL_DMOD only above base level 99
    }

    [Fact]
    public void MarionetteMovesHalfTheBaseStatsAndEndsWhenApart()
    {
        var env = new SkillEnv();
        var p = Clown(env, 10, 10, out _);
        p.Character.Str = 60;
        p.Character.Luk = 40;
        p.Status = env.Data.Status.Calc(p);
        var friend = env.AddPlayer(12, 10, out _, job: 1);
        var (str, luk) = (friend.Status.Str, friend.Status.Luk);
        var myStr = p.Status.Str;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, friend, ClownSkills.CG_MARIONETTE, 1, env.Clock.NowMs, 0));
        Assert.Equal(friend.Id, p.Sc.Get(ClownSc.Marionette)!.Val1);
        Assert.Equal(str + 30, friend.Status.Str);
        Assert.Equal(luk + 20, friend.Status.Luk);
        Assert.Equal(myStr - 30, p.Status.Str);
        // only Marionette itself while controlling; the target cannot cast it
        Assert.True(ClownSkills.Blocks(p, env.Data.Skills.Get(SkillIds.AL_HEAL)!));
        Assert.False(ClownSkills.Blocks(p, env.Data.Skills.Get(ClownSkills.CG_MARIONETTE)!));
        Assert.True(ClownSkills.Blocks(friend, env.Data.Skills.Get(ClownSkills.CG_MARIONETTE)!));
        env.Advance(3000);
        Assert.True(friend.Sc.Has(ClownSc.Marionette2)); // still within 7 cells
        env.Run(() => Knockback.MovePos(env.Map, friend, 30, 10, false, false));
        env.Advance(1100);
        Assert.False(friend.Sc.Has(ClownSc.Marionette2));
        Assert.False(p.Sc.Has(ClownSc.Marionette));
        Assert.Equal(str, friend.Status.Str);
    }

    [Fact]
    public void MarionetteFailsOnAPerformerOfTheSameSex()
    {
        var env = new SkillEnv();
        var p = Clown(env, 10, 10, out var client);
        var other = Clown(env, 11, 10, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, other, ClownSkills.CG_MARIONETTE, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(ClownSc.Marionette));
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == ClownSkills.CG_MARIONETTE);
    }

    [Fact]
    public void HermodeShieldsThePartyFromMagicAndDispelsTheirBuffs()
    {
        var env = new SkillEnv();
        var p = Clown(env, 10, 10, out _, party: 7);
        var member = env.AddPlayer(12, 10, out _);
        member.Character.PartyId = 7;
        var stranger = env.AddPlayer(11, 11, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, member, member, Sc.Blessing, 100, 10, 60_000));
        Self(env, p, ClownSkills.CG_HERMODE, 5);
        Assert.True(p.Sc.Has(ClownSc.Hermode));
        Assert.True(member.Sc.Has(ClownSc.Hermode));
        Assert.False(member.Sc.Has(Sc.Blessing)); // RemoveOnHermode
        Assert.False(stranger.Sc.Has(ClownSc.Hermode));
        Assert.True(ClownSkills.BlockDamage(member, 0x0002)); // BF_MAGIC
        Assert.False(ClownSkills.BlockDamage(member, 0x0001));
        Assert.True(ClownSkills.Blocks(member, env.Data.Skills.Get(SkillIds.AL_HEAL)!)); // support skill
    }

    [Fact]
    public void TarotCardsHaveTheirEffects()
    {
        var env = new SkillEnv();
        var p = Clown(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 12, 10);
        var hp = mob.Hp;
        env.Run(() => ClownSkills.Draw(env.Map, p, mob, 5, env.Clock.NowMs, forced: 12)); // THE TOWER
        Assert.Equal(Math.Max(0, hp - 4444), mob.Hp);

        var victim = env.AddPlayer(11, 11, out _, job: 1, baseLv: 50);
        victim.Character.Hp = victim.Character.MaxHp = 5000;
        env.Run(() => ClownSkills.Draw(env.Map, p, victim, 5, env.Clock.NowMs, forced: 5)); // STRENGTH
        Assert.Equal(50, StatusChangeCalc.AtkPercent(victim.Sc));
        env.Run(() => ClownSkills.Draw(env.Map, p, victim, 5, env.Clock.NowMs, forced: 2)); // THE MAGICIAN
        Assert.Equal(-50, ClownSkills.MatkRate(victim.Sc));
        env.Run(() => ClownSkills.Draw(env.Map, p, victim, 5, env.Clock.NowMs, forced: 1)); // THE FOOL
        Assert.Equal(0, victim.Character.Sp);
        env.Run(() => ClownSkills.Draw(env.Map, p, victim, 5, env.Clock.NowMs, forced: 9)); // DEATH: coma
        Assert.Equal(1, victim.Character.Hp);
    }

    [Fact]
    public void TheSunMakesTheTargetImmuneToMoreCards()
    {
        var env = new SkillEnv();
        var p = Clown(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 12, 10);
        var hit = mob.Status.Hit;
        Assert.Equal(14, env.Run(() => ClownSkills.Draw(env.Map, p, mob, 5, env.Clock.NowMs, forced: 14)));
        Assert.True(mob.Sc.Has(ClownSc.TarotCard));
        Assert.Equal(hit - hit * 20 / 100, mob.Status.Hit);
        var sp = p.Character.Sp;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, ClownSkills.CG_TAROTCARD, 5, env.Clock.NowMs, 0));
        Assert.Equal(sp, p.Character.Sp); // nothing happens, no SP taken
    }

    [Fact]
    public void SpecialSingerEndsEnsembleFatigue()
    {
        var env = new SkillEnv();
        var p = Clown(env, 10, 10, out _);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, BardSc.EnsembleFatigue, 100, 1, 30_000));
        Self(env, p, SkillIds.CG_SPECIALSINGER, 1);
        Assert.False(p.Sc.Has(BardSc.EnsembleFatigue));
    }

    [Fact]
    public void MoonlitKeepsOthersOutAndTheDancerInPlace()
    {
        var env = new SkillEnv();
        var p = Clown(env, 20, 20, out _);
        var mob = env.AddMob("GOLEM", 21, 20);
        Self(env, p, ClownSkills.CG_MOONLIT, 5);
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == ClownSkills.CG_MOONLIT);
        var dancing = p.Sc.Get(ClownSc.Dancing)!;
        Assert.Equal(ClownSkills.CG_MOONLIT, dancing.Val1 & 0xFFFF);
        Assert.False(Combat.CanMove(p, env.Clock.NowMs));
        env.Advance(200);
        Assert.True(Math.Max(Math.Abs(mob.X - 20), Math.Abs(mob.Y - 20)) > 1); // knocked back
        Assert.Equal((20, 20), (p.X, p.Y));
        env.Run(() => StatusChange.End(env.Map, p, ClownSc.Dancing));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == ClownSkills.CG_MOONLIT);
    }

    [Fact]
    public void FullThrottleBoostsThenRebounds()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4054 /* JOB_RUNE_KNIGHT */, baseLv: 99, dex: 100);
        p.Character.Hp = 10;
        var (dex, speed) = (p.Status.Dex, p.Status.Speed);
        p.Character.Sp = p.Character.MaxSp = 1000;
        Self(env, p, ThirdJobGapSkills.ALL_FULL_THROTTLE, 1);
        var ft = p.Sc.Get(ThirdJobGapSc.FullThrottle)!;
        Assert.Equal((6, 20), (ft.Val2, ft.Val3));
        Assert.Equal(p.Character.MaxHp, p.Character.Hp);
        Assert.Equal(dex + dex * 20 / 100, p.Status.Dex);
        Assert.True(p.Status.Speed < speed);
        var sp = p.Character.Sp;
        env.Advance(1000);
        Assert.Equal((sp, sp - p.Status.MaxSp * 6 / 100), (sp, p.Character.Sp)); // 6% of the max SP a second
        env.Advance(10_000);
        Assert.False(p.Sc.Has(ThirdJobGapSc.FullThrottle));
        Assert.True(p.Sc.Has(ThirdJobGapSc.Rebound));
        Assert.True(p.Status.Speed > speed);
        // SC_REBOUND's timer: clif_emotion(ET_SWEAT) every 2 s (status.cpp:14958-14963)
        client.Clear();
        env.Advance(2000);
        Assert.Contains(client.Of<Protocol.ZcEmotion>(), e => e.Gid == p.Id && e.Type == Units.HomunculusPort.EtSweat);
    }

    [Fact]
    public void ElementalShieldAloneGuardsTheCaster()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4067 /* JOB_SORCERER */, baseLv: 99);
        Self(env, p, ThirdJobGapSkills.SO_ELEMENTAL_SHIELD, 3);
        var groups = SkillUnits.Groups(env.Map);
        Assert.Contains(groups, g => g.SkillId == SkillIds.MG_SAFETYWALL && g.SkillLv == 8);
        Assert.Contains(groups, g => g.SkillId == SkillIds.AL_PNEUMA);
    }

    [Fact]
    public void ElementalShieldCoversThePartyAround()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4067, baseLv: 99);
        p.Character.PartyId = 9;
        var member = env.AddPlayer(15, 10, out _);
        member.Character.PartyId = 9;
        Self(env, p, ThirdJobGapSkills.SO_ELEMENTAL_SHIELD, 1);
        var walls = SkillUnits.Groups(env.Map).Where(g => g.SkillId == SkillIds.MG_SAFETYWALL).ToList();
        Assert.Equal(2, walls.Count);
        Assert.Contains(walls, g => g.SrcId == member.Id);
    }

    [Fact]
    public void PoemOfTheNetherworldHoldsTheFirstEnemy()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4068 /* JOB_MINSTREL */, baseLv: 99);
        var mob = env.AddMob("PORING", 14, 10);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 14, 10, ThirdJobGapSkills.WM_POEMOFNETHERWORLD, 3, env.Clock.NowMs, 0));
        env.Advance(200);
        Assert.True(mob.Sc.Has(ThirdJobGapSc.Netherworld));
        env.Advance(300);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == ThirdJobGapSkills.WM_POEMOFNETHERWORLD);
    }

    [Fact]
    public void ImprovisedSongEndsTheSongs()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4068, baseLv: 99);
        var target = env.AddPlayer(12, 10, out _);
        for (var i = 0; i < 20 && !target.Sc.Empty || i == 0; i++)
        {
            env.Run(() => StatusChange.ScStart1(env.Map, target, target, MinstrelSc.SongOfMana, 100, 1, 60_000));
            env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, target, ThirdJobGapSkills.WM_RANDOMIZESPELL, 5, env.Clock.NowMs, 0));
            if (!target.Sc.Has(MinstrelSc.SongOfMana)) break;
        }
        Assert.False(target.Sc.Has(MinstrelSc.SongOfMana));
    }

    [Fact]
    public void IllusionDopingLowersHitAndHallucinates()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4071 /* JOB_GENETIC */, baseLv: 99);
        var target = env.AddPlayer(12, 10, out _, job: 1, dex: 50);
        var hit = target.Status.Hit;
        var impl = SkillImpls.Get(ThirdJobGapSkills.GN_ILLUSIONDOPING)!;
        for (var i = 0; i < 30 && !target.Sc.Has(ThirdJobGapSc.IllusionDoping); i++)
            env.Run(() => impl.ApplyAdditionalEffects(env.Map, p, target, 1, env.Clock.NowMs, 0, DamageLevel.Def));
        Assert.True(target.Sc.Has(ThirdJobGapSc.IllusionDoping));
        Assert.True(target.Sc.Has(BardSc.Hallucination));
        Assert.Equal(hit - 50, target.Status.Hit);
    }

    [Fact]
    public void EmergencyEscapeLeavesASnareBehind()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(20, 20, out _, job: 4072 /* JOB_SHADOW_CHASER */, baseLv: 99);
        Self(env, p, ThirdJobGapSkills.SC_ESCAPE, 5);
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == ThirdJobGapSkills.SC_ESCAPE && g.Units.Any(u => u.X == 20 && u.Y == 20));
        Assert.NotEqual((20, 20), (p.X, p.Y));
        env.Advance(300);
        Assert.False(p.Sc.Has(Sc.Ankle));
    }
}
