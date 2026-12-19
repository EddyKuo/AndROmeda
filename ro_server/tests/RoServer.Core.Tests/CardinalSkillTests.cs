using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// Cardinal skills (Skills/CardinalSkills.cs). Expected values follow rathena src/map/skills/acolyte/*.cpp,
/// skill.cpp, status.cpp and battle.cpp (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class CardinalSkillTests
{
    private const short JobCardinal = 4256;
    private const int RcFormless = 0, RcUndead = 1, RcDemon = 6;

    private static Player Cardinal(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: JobCardinal, baseLv: 200, intStat: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['C', 'D', '_', ..] or ['A', 'B', '_', ..] or ['P', 'R', '_', ..] or ['A', 'L', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel; // with the earlier jobs' skills: player_skillup_limit (pc.cpp:2955-2970)
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static BattleUnit Side(Unit u, int level, int pow = 0, int spl = 0, int race = RcFormless) =>
        new(u, BlType.Pc, new StatusData { Pow = pow, Spl = spl }, level, race, 0, 1, 1);

    private static int Ratio(int skillId, BattleUnit src, BattleUnit target, int lv)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(src, target, lv, ref ratio, 0);
        return ratio;
    }

    [Fact]
    public void IdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        foreach (var (id, name) in new[]
                 {
                     (CardinalSkills.CD_REPARATIO, "CD_REPARATIO"), (CardinalSkills.CD_MEDIALE_VOTUM, "CD_MEDIALE_VOTUM"),
                     (CardinalSkills.CD_MACE_BOOK_M, "CD_MACE_BOOK_M"), (CardinalSkills.CD_ARGUTUS_VITA, "CD_ARGUTUS_VITA"),
                     (CardinalSkills.CD_ARGUTUS_TELUM, "CD_ARGUTUS_TELUM"), (CardinalSkills.CD_ARBITRIUM, "CD_ARBITRIUM"),
                     (CardinalSkills.CD_ARBITRIUM_ATK, "CD_ARBITRIUM_ATK"), (CardinalSkills.CD_PRESENS_ACIES, "CD_PRESENS_ACIES"),
                     (CardinalSkills.CD_FIDUS_ANIMUS, "CD_FIDUS_ANIMUS"), (CardinalSkills.CD_EFFLIGO, "CD_EFFLIGO"),
                     (CardinalSkills.CD_COMPETENTIA, "CD_COMPETENTIA"), (CardinalSkills.CD_PNEUMATICUS_PROCELLA, "CD_PNEUMATICUS_PROCELLA"),
                     (CardinalSkills.CD_DILECTIO_HEAL, "CD_DILECTIO_HEAL"), (CardinalSkills.CD_RELIGIO, "CD_RELIGIO"),
                     (CardinalSkills.CD_BENEDICTUM, "CD_BENEDICTUM"), (CardinalSkills.CD_PETITIO, "CD_PETITIO"),
                     (CardinalSkills.CD_FRAMEN, "CD_FRAMEN"), (CardinalSkills.CD_DIVINUS_FLOS, "CD_DIVINUS_FLOS"),
                     (CardinalSkills.HP_MEDITATIO, "HP_MEDITATIO"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(CardinalSc.Mediale, sc.IdOf("MEDIALE"));
        Assert.Equal(CardinalSc.AVita, sc.IdOf("A_VITA"));
        Assert.Equal(CardinalSc.ATelum, sc.IdOf("A_TELUM"));
        Assert.Equal(CardinalSc.PreAcies, sc.IdOf("PRE_ACIES"));
        Assert.Equal(CardinalSc.Competentia, sc.IdOf("COMPETENTIA"));
        Assert.Equal(CardinalSc.Religio, sc.IdOf("RELIGIO"));
        Assert.Equal(CardinalSc.Benedictum, sc.IdOf("BENEDICTUM"));
    }

    // Level 200: RE_LVL_DMOD(100) doubles the ratio. No player behind the side, so the masteries count 0.
    [Theory]
    [InlineData(CardinalSkills.CD_ARBITRIUM, 10, 0, 0, RcFormless, 24000)] // 1200 * 10
    [InlineData(CardinalSkills.CD_ARBITRIUM_ATK, 10, 0, 10, RcFormless, 35200)] // 17500 + 100
    [InlineData(CardinalSkills.CD_EFFLIGO, 10, 10, 0, RcFormless, 36140)] // 18000 + 70
    [InlineData(CardinalSkills.CD_EFFLIGO, 10, 0, 0, RcUndead, 40000)] // + 200 * 10
    [InlineData(CardinalSkills.CD_PETITIO, 10, 10, 0, RcFormless, 27600)] // 13750 + 50
    [InlineData(CardinalSkills.CD_FRAMEN, 5, 0, 0, RcDemon, 16000)] // 7750 + 250
    [InlineData(CardinalSkills.CD_DIVINUS_FLOS, 5, 0, 10, RcFormless, 40200)] // 20000 + 100
    [InlineData(CardinalSkills.CD_PNEUMATICUS_PROCELLA, 10, 0, 0, RcFormless, 42300)] // 150 + 21000
    [InlineData(CardinalSkills.CD_PNEUMATICUS_PROCELLA, 10, 0, 0, RcUndead, 45400)] // + 50 + 1500
    public void Ratios(int skillId, int lv, int pow, int spl, int race, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        Assert.Equal(expected, Ratio(skillId, Side(mob, 200, pow, spl), Side(mob, 99, race: race), lv));
    }

    [Fact]
    public void AncillaMakesDivinusFlosAndAdoramusNeutral()
    {
        // modifyElement: divinusflos.cpp:34 and adoramus.cpp:32-37 turn the element neutral under SC_ANCILLA
        var env = new SkillEnv();
        var p = Cardinal(env, 10, 10, out _);
        const int EleHoly = 6, EleNeutral = 0;
        Assert.Equal(EleHoly, CardinalSkills.Element(Combat.Side(p), ArchBishopSkills.AB_ADORAMUS, EleHoly));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ArchBishopSc.Ancilla, 10000, 1, 60_000));
        Assert.True(p.Sc.Has(ArchBishopSc.Ancilla));
        Assert.Equal(EleNeutral, CardinalSkills.Element(Combat.Side(p), ArchBishopSkills.AB_ADORAMUS, EleHoly));
        Assert.Equal(EleNeutral, CardinalSkills.Element(Combat.Side(p), CardinalSkills.CD_DIVINUS_FLOS, EleHoly));
        Assert.Equal(EleHoly, CardinalSkills.Element(Combat.Side(p), ArchBishopSkills.AB_JUDEX, EleHoly));
    }

    [Fact]
    public void BuffsRaiseTraitsAndTheirDerivedValues()
    {
        var env = new SkillEnv();
        var p = Cardinal(env, 10, 10, out _);
        var (pow, sta, crate, patk, smatk) = (p.Status.Pow, p.Status.Sta, p.Status.Crate, p.Status.Patk, p.Status.Smatk);
        foreach (var id in new[] { CardinalSkills.CD_BENEDICTUM, CardinalSkills.CD_RELIGIO, CardinalSkills.CD_PRESENS_ACIES })
            env.Run(() => SkillImpls.Get(id)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(pow + 10, p.Status.Pow); // 2 * 5
        Assert.Equal(sta + 10, p.Status.Sta);
        Assert.Equal(10, p.Sc.Get(CardinalSc.PreAcies)!.Val2);
        Assert.True(p.Status.Crate >= crate + 10); // + 2 * 5, plus CRT / 3 from Benedictum
        // Competentia alone: heals 100% at lv 5 and gives P.ATK / S.MATK + 10 * lv
        p.Character.Hp = 1;
        env.Run(() => SkillImpls.Get(CardinalSkills.CD_COMPETENTIA)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(p.Character.MaxHp, p.Character.Hp);
        Assert.True(p.Status.Patk >= patk + 50);
        Assert.True(p.Status.Smatk >= smatk + 50);
    }

    [Fact]
    public void ArgutusPiercesResAndMres()
    {
        var env = new SkillEnv();
        var p = Cardinal(env, 10, 10, out _);
        env.Run(() => SkillImpls.Get(CardinalSkills.CD_ARGUTUS_TELUM)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        env.Run(() => SkillImpls.Get(CardinalSkills.CD_ARGUTUS_VITA)!.CastEndNoDamageId(env.Map, p, p, 3, env.Clock.NowMs, 0));
        Assert.Equal(25, CardinalSkills.IgnoreRes(Combat.Side(p), RcFormless)); // 5 * 5
        Assert.Equal(15, CardinalSkills.IgnoreMres(Combat.Side(p), RcFormless)); // 5 * 3
    }

    [Fact]
    public void MasteriesAndRangeDependOnTheWeapon()
    {
        var env = new SkillEnv();
        var p = Cardinal(env, 10, 10, out _);
        var b = new BonusState();
        p.Status.Weapon = 8; // W_MACE
        CardinalSkills.PcPassives(p, b);
        Assert.Equal(new[] { 10, 15, 18 }, b.RightWeapon.AddSize.Take(3));
        Assert.Equal(15, b.MagicAtkEle[6]); // Fidus Animus lv 10: holy MATK
        Assert.True(CardinalSkills.LongRange(Combat.Side(p), CardinalSkills.CD_EFFLIGO));
        Assert.True(CardinalSkills.LongRange(Combat.Side(p), CardinalSkills.CD_PETITIO));
        p.Status.Weapon = 15; // W_BOOK: melee
        Assert.False(CardinalSkills.LongRange(Combat.Side(p), CardinalSkills.CD_EFFLIGO));
        Assert.False(CardinalSkills.LongRange(Combat.Side(p), CardinalSkills.CD_FRAMEN));
    }

    [Fact]
    public void HealFormulas()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        var src = new BattleUnit(mob, BlType.Pc, new StatusData { Int = 100 }, 200, 0, 0, 1, 1);
        Assert.Equal(1800, CardinalSkills.HealBase(src, CardinalSkills.CD_DILECTIO_HEAL)); // (200 + 100) / 5 * 30
        Assert.Null(CardinalSkills.HealBase(src, SkillIds.AL_HEAL));
        Assert.Equal(1400, (int)(1000 * CardinalSkills.HealGlobal(CardinalSkills.CD_DILECTIO_HEAL, 5))); // float 1.4
        Assert.Equal(1f, CardinalSkills.HealGlobal(CardinalSkills.CD_MEDIALE_VOTUM, 5));
    }

    [Fact]
    public void MedialeVotumHealsEveryTwoSeconds()
    {
        var env = new SkillEnv();
        var p = Cardinal(env, 10, 10, out var client);
        env.Run(() => SkillImpls.Get(CardinalSkills.CD_MEDIALE_VOTUM)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        var sce = p.Sc.Get(CardinalSc.Mediale)!;
        Assert.Equal((2, 20), (sce.Val2, sce.Val4)); // 2 * lv heal rate; 40 s / 2 s
        p.Character.Hp = 1;
        client.Clear();
        env.Advance(2000);
        Assert.True(p.Character.Hp > 1);
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.AL_HEAL);
    }

    [Fact]
    public void ReparatioFillsAPlayersHpOnly()
    {
        var env = new SkillEnv();
        var p = Cardinal(env, 10, 10, out var client);
        var mob = env.AddMob("PORING", 12, 10);
        p.Character.Hp = 1;
        env.Run(() => SkillImpls.Get(CardinalSkills.CD_REPARATIO)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.Equal(p.Character.MaxHp, p.Character.Hp);
        env.Run(() => SkillImpls.Get(CardinalSkills.CD_REPARATIO)!.CastEndNoDamageId(env.Map, p, mob, 1, env.Clock.NowMs, 0));
        Assert.NotEmpty(client.Of<ZcAckTouseskill>());
    }

    [Fact]
    public void PneumaticusProcellaLeavesAUnitThatHits()
    {
        var env = new SkillEnv();
        var p = Cardinal(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 10, CardinalSkills.CD_PNEUMATICUS_PROCELLA, 1, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == CardinalSkills.CD_PNEUMATICUS_PROCELLA);
        env.Advance(4000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }
}
