// M6-1 skills and status changes: skill_db / skill_tree / status loading, cast and delay formulas, skill ratios,
// heal, and cast / status timing on a manual clock. Expected numbers are worked out by hand in the comments.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public static class SkillData_
{
    private static readonly Lazy<SkillDb> _skills = new(() => SkillDb.Load(TestData.Paths, TestData.Items));
    private static readonly Lazy<SkillTreeDb> _tree = new(() => SkillTreeDb.Load(TestData.Paths, Skills, TestData.Jobs));
    private static readonly Lazy<StatusDb> _status = new(() => StatusDb.Load(TestData.Paths, Skills));
    public static SkillDb Skills => _skills.Value;
    public static SkillTreeDb Tree => _tree.Value;
    public static StatusDb StatusChanges => _status.Value;
    private static readonly Lazy<ProduceDb> _produce = new(() => ProduceDb.Load(TestData.Paths, TestData.Items));
    public static ProduceDb Produce => _produce.Value;
    private static readonly Lazy<AbraDb> _abra = new(() => AbraDb.Load(TestData.Paths, Skills));
    public static AbraDb Abra => _abra.Value;
    private static readonly Lazy<MagicMushroomDb> _mushroom = new(() => MagicMushroomDb.Load(TestData.Paths, Skills));
    private static readonly Lazy<SpellbookDb> _spellbook = new(() => SpellbookDb.Load(TestData.Paths, Skills, TestData.Items));
    public static SpellbookDb Spellbook => _spellbook.Value;
    private static readonly Lazy<ItemGroupDb> _itemGroups = new(() => ItemGroupDb.Load(TestData.Paths, TestData.Items, RandomOptionDb.Load(TestData.Paths)));
    /// <summary>item_group_db.yml (GC_POISONINGWEAPON looks up IG_POISON).</summary>
    public static ItemGroupDb ItemGroups => _itemGroups.Value;
    private static readonly Lazy<CreateArrowDb> _createArrow = new(() => CreateArrowDb.Load(TestData.Paths, TestData.Items));
    /// <summary>create_arrow_db.yml (AC_MAKINGARROW, Skills/ClassicGapSkills.cs).</summary>
    public static CreateArrowDb CreateArrow => _createArrow.Value;

    /// <summary>TestData.Data() plus the skill tables.</summary>
    public static GameData Data(IReadOnlyDictionary<string, MapCells>? maps = null)
    {
        var d = TestData.Data();
        return new GameData
        {
            Items = d.Items, Maps = maps ?? d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
            AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            Skills = Skills, SkillTree = Tree, StatusChanges = StatusChanges, Produce = Produce, Abra = Abra, MagicMushroom = _mushroom.Value, Spellbook = Spellbook,
            ItemGroups = ItemGroups, CreateArrow = CreateArrow,
        };
    }
}

/// <summary>An open 40x40 map on a manual clock with the skill tables loaded.</summary>
public sealed class SkillEnv
{
    private static int _nextAid = 2_600_000;
    private int _nextMobId = 120_000_000;

    public SkillEnv(int seed = 1)
    {
        Data = SkillData_.Data();
        Clock = new ManualClock(10_000);
        Map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()), Clock)
        {
            Data = Data,
            Random = new SeededRandom(seed),
        };
    }

    public GameData Data { get; }
    public ManualClock Clock { get; }
    public MapInstance Map { get; }

    public void Run(Action a) { Map.Actor.Post(a); Map.Actor.Pump(); }

    public T Run<T>(Func<T> f) { T r = default!; Run(() => { r = f(); }); return r; }

    public void Advance(long ms)
    {
        var until = Clock.NowMs + ms;
        while (Map.Actor.NextDue is { } due && due <= until)
        {
            if (due > Clock.NowMs) Clock.Advance(due - Clock.NowMs);
            Map.Actor.Pump();
        }
        if (until > Clock.NowMs) Clock.Advance(until - Clock.NowMs);
        Map.Actor.Pump();
    }

    public Player AddPlayer(int x, int y, out FakeClient client, short job = 0, int baseLv = 1, int intStat = 1, int dex = 1)
    {
        var aid = Interlocked.Increment(ref _nextAid);
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = aid - 2_000_000, AccountId = aid, Name = "S" + aid, Class = job, BaseLevel = (short)baseLv, JobLevel = 1,
            LastMap = "test", LastX = (short)x, LastY = (short)y, Str = 1, Agi = 1, Vit = 1, Int = (short)intStat, Dex = (short)dex, Luk = 1,
            SaveMap = "test", SaveX = (short)x, SaveY = (short)y,
        };
        var p = new Player(client, aid, 0, row);
        // player_skillup_limit: a first job sees its own tree only after the 9 Novice points are spent
        if (job != 0) p.Skills[SkillIds.NV_BASIC] = 9;
        p.Status = Data.Status.Calc(p);
        row.MaxHp = row.Hp = p.Status.MaxHp;
        row.MaxSp = row.Sp = p.Status.MaxSp;
        Run(() => Map.Add(p));
        return p;
    }

    public Mob AddMob(string aegis, int x, int y)
    {
        var data = Data.Mobs.Get(aegis) ?? throw new ArgumentException(aegis);
        var md = new Mob(_nextMobId++, data, null, data.Name, -1, x, y);
        Assert.Equal(0, Run(() => Spawner.Spawn(Map, md)));
        return md;
    }

    /// <summary>Learn skillId at lv (pc_skill ADDSKILL_PERMANENT) and rebuild the tree.</summary>
    public void Learn(Player p, int skillId, int lv) => Run(() =>
    {
        p.Skills[skillId] = lv;
        SkillTree.Calc(p, Data);
    });
}

public sealed class SkillDbTests
{
    [Fact]
    public void SkillDbReadsFireBolt()
    {
        var s = SkillData_.Skills.Get(SkillIds.MG_FIREBOLT)!;
        Assert.Equal("MG_FIREBOLT", s.Name);
        Assert.Equal(10, s.MaxLevel);
        Assert.Equal(500, s.GetCast(1));      // CastTime level 1
        Assert.Equal(300, s.GetFixedCast(1)); // FixedCastTime level 1
        Assert.Equal(1400, s.GetDelay(1));    // AfterCastActDelay
        Assert.Equal(12, s.Require.Sp[0]);    // SpCost level 1
    }

    [Fact]
    public void SkillTreeInheritsNoviceSkillsAndGatesFireBall()
    {
        var mage = 2; // JOB_MAGE
        var tree = SkillData_.Tree.Of(mage);
        Assert.Contains(SkillIds.NV_BASIC, tree.Keys); // Inherit: Novice
        Assert.Equal(10, tree[SkillIds.MG_FIREBOLT].MaxLevel);
        Assert.Equal(4, tree[SkillIds.MG_FIREBALL].Need[SkillIds.MG_FIREBOLT]); // Fire Ball needs Fire Bolt 4
        Assert.DoesNotContain(SkillIds.AL_HEAL, tree.Keys);
    }

    [Fact]
    public void StatusDbHasStunWithItsIcon()
    {
        var stun = SkillData_.StatusChanges.Get(Sc.Stun)!;
        Assert.NotEqual(0, stun.Icon);
        Assert.Contains("NoMove", stun.States);
        Assert.Equal(SkillIds.AL_INCAGI, SkillData_.StatusChanges.Get(Sc.IncreaseAgi)!.Skill);
    }
}

public sealed class SkillFormulaTests
{
    private static Player Caster(int dex, int intStat)
    {
        var p = new Player(new FakeClient(), 2_700_001, 0, new CharacterRow { Class = 2, BaseLevel = 1 });
        p.Status = new StatusData { Dex = dex, Int = intStat };
        return p;
    }

    [Theory]
    // FixedCastTime is given, so all 500 ms of CastTime is variable.
    // DEX 1 INT 1: 500 * (1 - sqrt((2 + 1) / 530)) = 500 * (1 - 0.07524) = 462.38 -> 462; + fixed 300 = 762
    [InlineData(1, 1, 762)]
    // DEX 99 INT 99: 500 * (1 - sqrt(297 / 530)) = 500 * (1 - 0.74858) = 125.7 -> 125; + 300 = 425
    [InlineData(99, 99, 425)]
    // DEX*2 + INT >= 530: no variable cast left, only the fixed 300
    [InlineData(200, 130, 300)]
    public void FireBoltCastTime(int dex, int intStat, int expected)
    {
        var data = SkillData_.Data();
        var s = data.Skills.Get(SkillIds.MG_FIREBOLT)!;
        var time = UnitSkill.CastFix(data, s, 1);
        Assert.Equal(500, time);
        Assert.Equal(expected, UnitSkill.VfCastFix(data, Caster(dex, intStat), s, 1, time));
    }

    [Fact]
    public void AfterCastDelayIsTheDatabaseValueForPlayers()
    {
        // no_skill_delay 2 only shortens monsters; delay_dependon_dex 0: Fire Bolt keeps 1400 ms
        var data = SkillData_.Data();
        Assert.Equal(1400, UnitSkill.DelayFix(data, Caster(99, 99), data.Skills.Get(SkillIds.MG_FIREBOLT)!, 5));
    }

    private static BattleUnit Side(int level = 1) => new(null!, BlType.Pc, new StatusData(), level, 0, 0, 1, 1);

    [Fact]
    public void BashRatioAndHitRate()
    {
        var bash = (SwordmanSkills.Bash)SkillImpls.Get(SkillIds.SM_BASH)!;
        var ratio = 100;
        bash.CalculateSkillRatio(Side(), Side(), 10, ref ratio, 0);
        Assert.Equal(400, ratio); // 100 + 30 * 10
        var hit = 80;
        bash.ModifyHitRate(Side(), Side(), 10, ref hit);
        Assert.Equal(120, hit); // 80 + 80 * 5 * 10 / 100
    }

    [Theory]
    [InlineData(1, 10, 300)] // inner circle: 100 + 20 * 10
    [InlineData(2, 10, 200)] // outer circle: 100 + 10 * 10
    public void MagnumBreakRatioByDistance(int mflag, int lv, int expected)
    {
        var ratio = 100;
        SkillImpls.Get(SkillIds.SM_MAGNUM)!.CalculateSkillRatio(Side(), Side(), lv, ref ratio, mflag);
        Assert.Equal(expected, ratio);
    }

    [Theory]
    [InlineData(SkillIds.MG_NAPALMBEAT, 10, 0, 170)]   // 100 - 30 + 10 * 10
    [InlineData(SkillIds.MG_FIREBALL, 10, 0, 340)]     // 100 + 40 + 20 * 10
    [InlineData(SkillIds.MG_FIREBALL, 10, 2, 255)]     // edge of the area: 340 * 3 / 4
    [InlineData(SkillIds.MG_FROSTDIVER, 10, 0, 200)]   // 100 + 10 * 10
    [InlineData(SkillIds.MG_FIREWALL, 10, 0, 50)]      // 100 - 50
    [InlineData(SkillIds.AC_DOUBLE, 10, 0, 190)]       // 100 + 10 * 9
    [InlineData(SkillIds.AC_SHOWER, 10, 0, 250)]       // 100 + 50 + 10 * 10
    [InlineData(SkillIds.MC_MAMMONITE, 10, 0, 600)]    // 100 + 50 * 10
    [InlineData(SkillIds.AL_RUWACH, 1, 0, 145)]        // 100 + 45
    public void SkillRatios(int skillId, int lv, int mflag, int expected)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(), Side(), lv, ref ratio, mflag);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void HealAmount()
    {
        // skill_calc_heal (Renewal), BaseLv 10, INT 10, DEX 1, LUK 1, no weapon, level 1:
        //   (10 + 10) / 5 * 30 * 1 / 10 = 12
        //   status_base_matk: INT 10 + 10 / 2 + DEX 1 / 5 + LUK 1 / 3 + BaseLv 10 / 4 = 10 + 5 + 0 + 0 + 2 = 17
        //   12 + 17 = 29
        var src = new BattleUnit(null!, BlType.Pc, new StatusData { Int = 10, Dex = 1, Luk = 1 }, 10, 0, 0, 1, 1);
        var heal = MagicAttack.Heal(src, src, SkillData_.Data(), new MapBattleRandom(new SeededRandom(1)), SkillIds.AL_HEAL, 1, heal: true);
        Assert.Equal(29, heal);
        // level 10: (20 / 5 * 30) * 10 / 10 = 120, + 17 = 137
        Assert.Equal(137, MagicAttack.Heal(src, src, SkillData_.Data(), new MapBattleRandom(new SeededRandom(1)), SkillIds.AL_HEAL, 10, heal: true));
    }

    [Fact]
    public void EveryRegisteredSkillExistsInTheSkillDb()
    {
        Assert.NotEmpty(SkillImpls.Implemented);
        foreach (var id in SkillImpls.Implemented) Assert.NotNull(SkillData_.Skills.Get(id));
    }
}

public sealed class SkillTimingTests
{
    [Fact]
    public void FireBoltCastsThenHitsAfterTheCastTime()
    {
        var env = new SkillEnv();
        var mage = env.AddPlayer(10, 10, out var client, job: 2 /* JOB_MAGE */);
        env.Learn(mage, SkillIds.MG_FIREBOLT, 1);
        var poring = env.AddMob("PORING", 14, 10);
        var hpBefore = poring.Hp;
        var spBefore = mage.Character.Sp;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, mage, SkillIds.MG_FIREBOLT, 1, poring.Id)));
        // ZC_USESKILL_ACK2 with the cast time: DEX 1 INT 1 -> 762 ms (SkillFormulaTests)
        var cast = client.Of<ZcUseskillAck>().Single();
        Assert.Equal(762u, cast.DelayTime);
        Assert.True(mage.Cast.Casting);

        env.Advance(761);
        Assert.Empty(client.Of<ZcNotifySkill>());
        Assert.Equal(spBefore, mage.Character.Sp); // SP is paid at the end of the cast

        env.Advance(1);
        var hit = client.Of<ZcNotifySkill>().Single();
        Assert.Equal(SkillIds.MG_FIREBOLT, hit.SkillId);
        Assert.Equal((uint)poring.Id, hit.TargetId);
        Assert.Equal(spBefore - 12, mage.Character.Sp);
        Assert.False(mage.Cast.Casting);
        Assert.Equal(env.Map.Now + 1400, mage.CanActTick); // AfterCastActDelay 1400

        // inside the after-cast delay a new cast fails with USESKILL_FAIL_SKILLINTERVAL
        var poring2 = env.AddMob("PORING", 14, 12);
        mage.SkillState.ShowDelay = true; // display_skill_fail&2 hides it by default (pc.cpp:2170, clif.cpp:6013)
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, mage, SkillIds.MG_FIREBOLT, 1, poring2.Id)));
        Assert.Equal((byte)SkillFail.SkillInterval, client.Of<ZcAckTouseskill>().Single().Cause);

        env.Advance(2000); // the damage lands after the motion
        Assert.True(poring.Hp < hpBefore || poring.IsDead);
    }

    [Fact]
    public void IncreaseAgiLastsItsDurationAndAddsAgi()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var agi = p.Status.Agi;
        // AL_INCAGI level 1: Duration1 60000 ms; val2 = 2 + lv = 3 AGI
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.IncreaseAgi, 100, 1, UnitSkill.Time(env.Map, SkillIds.AL_INCAGI, 1))));
        Assert.Equal(60000, UnitSkill.Time(env.Map, SkillIds.AL_INCAGI, 1));
        Assert.Equal(agi + 3, p.Status.Agi);
        Assert.Contains(client.Of<ZcMsgStateChange3>(), m => m.State == 1);

        env.Advance(59_999);
        Assert.True(p.Sc.Has(Sc.IncreaseAgi));
        env.Advance(1);
        Assert.False(p.Sc.Has(Sc.IncreaseAgi));
        Assert.Equal(agi, p.Status.Agi);
        Assert.Contains(client.Of<ZcMsgStateChange>(), m => m.State == 0);
    }

    [Fact]
    public void StunStopsWalkingAndCastsAndEndsOnDeath()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        Assert.True(env.Run(() => StatusChange.Start(env.Map, null, p, Sc.Stun, 10000, 1, 0, 0, 0, 5000, ScStart.NoAvoid)));
        Assert.Equal(1, p.Sc.CantMove);
        Assert.False(env.Run(() => env.Map.WalkTo(p, 15, 10)));
        env.Run(() => Combat.StatusDamage(env.Map, null, p, p.Character.Hp, 0));
        Assert.True(p.IsDead);
        Assert.False(p.Sc.Has(Sc.Stun));
        Assert.Equal(0, p.Sc.CantMove);
    }

    [Fact]
    public void HealOnSelfThroughThePacketPath()
    {
        var env = new SkillEnv();
        var aco = env.AddPlayer(10, 10, out var client, job: 4 /* JOB_ACOLYTE */);
        env.Learn(aco, SkillIds.AL_HEAL, 1);
        env.Run(() => aco.Character.Hp = 1);
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, aco, SkillIds.AL_HEAL, 1, aco.Id)));
        env.Advance(3000);
        // AL_HEAL has no cast time: ZC_NOTIFY_SKILL... is not sent; the heal shows as clif_skill_nodamage with the amount
        var nd = client.Of<ZcUseSkill>().Single(u => u.SkillId == SkillIds.AL_HEAL);
        Assert.True(nd.Level > 0);
        Assert.Equal(Math.Min(1 + nd.Level, aco.Character.MaxHp), aco.Character.Hp);
    }

    [Fact]
    public void JobChangeAndSkillUp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var mage = 2; // JOB_MAGE
        env.Learn(p, SkillIds.NV_BASIC, 9);
        Assert.True(env.Run(() => SkillTree.JobChange(env.Map, p, env.Data, mage, 0)));
        Assert.Equal(mage, p.Character.Class);
        Assert.Equal(1, p.Character.JobLevel);
        Assert.Contains(client.Of<ZcSkillinfoList>().Last().Skills, s => s.Id == SkillIds.MG_FIREBOLT);
        // the list encodes: every name fits NAME_LENGTH (at most 23 bytes)
        Assert.NotEmpty(client.Of<ZcSkillinfoList>().Last().Encode());
        // no skill points: pc_skillup refuses
        Assert.False(env.Run(() => SkillTree.SkillUp(p, env.Data, SkillIds.MG_FIREBOLT)));
        env.Run(() => p.Character.SkillPoint = 1);
        Assert.True(env.Run(() => SkillTree.SkillUp(p, env.Data, SkillIds.MG_FIREBOLT)));
        Assert.Equal(1, p.Skills[SkillIds.MG_FIREBOLT]);
        Assert.Equal(0, p.Character.SkillPoint);
    }

    [Fact]
    public void SwitchingASkillOffCostsNothing() // skill_disable_check (skill.cpp:8320-8322, 9753-9755, 14623)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 6 /* Thief */, baseLv: 50);
        env.Learn(p, SkillIds.TF_HIDING, 10);
        var hiding = env.Data.Skills.Get(SkillIds.TF_HIDING)!;
        int Cost() => env.Run(() => UnitSkill.Requirement(p, hiding, 10)).Sp;
        Assert.Equal(10, Cost());
        env.Run(() => p.Character.Sp = 5);
        Assert.False(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, hiding, 10)));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.Hiding, 100, 10, 60_000));
        Assert.True(p.Sc.Has(Sc.Hiding));
        Assert.Equal(0, Cost());
        Assert.True(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, hiding, 10)));
        var firebolt = env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!; // another skill costs what it did
        Assert.True(env.Run(() => UnitSkill.Requirement(p, firebolt, 10)).Sp > 0);
    }

    [Fact]
    public void EveryJobsFullSkillListEncodes()
    {
        // clif_skillinfoblock: safestrncpy(name, skill_get_name(id), NAME_LENGTH) keeps 23 bytes. skill_db has names
        // longer than that; they must be cut, not rejected by the encoder (that stopped every map entry)
        Assert.Contains(SkillData_.Skills.All, s => s.Name.Length > 23);
        var data = SkillData_.Data();
        foreach (var job in TestData.Jobs.JobIds.Values.Distinct())
        {
            var tree = data.SkillTree.Of(job);
            if (tree.Count == 0) continue;
            var client = new FakeClient();
            var p = new Player(client, 2_800_001, 0, new CharacterRow { Class = (short)job, BaseLevel = 1, JobLevel = 1 });
            p.Status = new StatusData();
            foreach (var id in tree.Keys) p.SkillState.Tree.Add(id);
            SkillTree.SendList(p, data);
            var list = client.Of<ZcSkillinfoList>().Single();
            Assert.True(list.Encode().Length > 4, $"job {job}");
        }
    }
}
