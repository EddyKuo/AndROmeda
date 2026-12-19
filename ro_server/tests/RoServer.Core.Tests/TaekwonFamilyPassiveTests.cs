using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Tests.ItemUi;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// The passive and linked parts of the Taekwon family, Doram and Spirit Handler skills: the soul statuses, SC_SPIRIT's
/// temporary skills and job bonuses, SG_ / SU_ passives, the death counter, the feel map index and the Taekwon mission.
/// Expected values follow rathena (commit 1c33058) as cited in Skills/TaekwonSkills.cs, TaekwonHooks.cs,
/// SoulLinkerSkills.cs, SummonerSkills.cs, SpiritHandlerSkills.cs and Status/DieCounter.cs.
/// </summary>
public sealed class TaekwonFamilyPassiveTests
{
    // e_job (mmo.hpp)
    private const short JobKnight = 7, JobPriest = 8, JobMonk = 15, JobSuperNovice = 23, JobStalker = 4018, JobTaekwon = 4046,
        JobSummoner = 4218;

    /// <summary>A "prontera" map in a GameWorld with the skill data, db/map_index.txt, the summon groups and char variables.</summary>
    private sealed class WorldEnv
    {
        private static int _nextAid = 2_770_000;
        private int _nextMobId = 127_000_000;

        public WorldEnv()
        {
            var d = SkillData_.Data(new Dictionary<string, MapCells> { ["prontera"] = new MapCells("prontera", 40, 40, new byte[40 * 40]) });
            Data = new GameData
            {
                Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
                AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
                Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra,
                Spellbook = d.Spellbook, ItemGroups = d.ItemGroups, CreateArrow = d.CreateArrow,
                MapIndex = MapIndexDb.Load(TestData.Paths), MobSummon = MobSummonDb.Load(TestData.Paths, d.Mobs),
            };
            World = new GameWorld(Data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false, CharVariables = Vars };
            Map = World.Map("prontera")!;
            Map.Random = new SeededRandom(3);
            Map.Actor.Pump();
        }

        public GameData Data { get; }
        public GameWorld World { get; }
        public MapInstance Map { get; }
        public MemoryCharVariables Vars { get; } = new();

        public T Run<T>(Func<T> f)
        {
            T r = default!;
            Map.Actor.Post(() => { r = f(); });
            Map.Actor.Pump();
            return r;
        }

        public void Run(Action a) => Run(() => { a(); return 0; });

        public Player AddPlayer(int x, int y, short job, out FakeClient client, int jobLevel = 50)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            client = new FakeClient();
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "T" + aid, Class = job, BaseLevel = 99, JobLevel = (short)jobLevel,
                LastMap = "prontera", LastX = (short)x, LastY = (short)y, InventorySlots = 100, Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1,
            };
            var p = new Player(client, aid, 0, row);
            p.Skills[SkillIds.NV_BASIC] = 9;
            p.Status = Data.Status.Calc(p);
            row.MaxHp = row.Hp = p.Status.MaxHp;
            row.MaxSp = row.Sp = p.Status.MaxSp;
            Assert.True(World.TryAddOnline(p));
            Run(() => Map.Add(p));
            return p;
        }

        public Mob AddMob(string aegis, int x, int y)
        {
            var data = Data.Mobs.Get(aegis)!;
            var md = new Mob(_nextMobId++, data, null, data.Name, -1, x, y);
            Assert.Equal(0, Run(() => Spawner.Spawn(Map, md)));
            return md;
        }
    }

    private static void Recalc(SkillEnv env, Player p) => env.Run(() => StatusNotify.Recalc(p, env.Data));

    [Fact]
    public void MapIndexReadsRathenasTable()
    {
        var db = MapIndexDb.Load(TestData.Paths);
        // db/map_index.txt: "alb_ship 1" starts the numbering, then every line counts up
        Assert.Equal(1, db.IndexOf("alb_ship"));
        Assert.Equal(3, db.IndexOf("alberta"));
        Assert.Equal(187, db.IndexOf("prontera"));
        Assert.Equal(187, db.IndexOf("prontera.gat"));
        Assert.Equal("prontera", db.NameOf(187));
        Assert.Equal(0, db.IndexOf("no_such_map"));
        Assert.Equal("", db.NameOf(0));
    }

    [Fact]
    public void FeelStoresTheMapIndexAndKnowledgeStartsThere()
    {
        var env = new WorldEnv();
        var sg = env.AddPlayer(10, 10, JobTaekwon + 1, out var client); // JOB_STAR_GLADIATOR
        Assert.Equal(187, TaekwonSkills.FeelIndex(env.Map));
        sg.SkillState.MenuSkillId = TaekwonSkills.SG_FEEL;
        sg.SkillState.MenuSkillVal = 1;
        env.Run(() => TaekwonSkills.FeelSaveOk(env.Map, sg, 0));
        Assert.Equal(187, env.Vars.GetNum(sg.CharId, "PC_FEEL_SUN")); // clif.cpp:15660-15662: map_id2index
        Assert.True(TaekwonSkills.OnFeelMap(env.Map, sg, 0));
        var star = client.Sent.OfType<ZcStarskill>().Last();
        Assert.Equal("prontera.gat", System.Text.Encoding.ASCII.GetString(star.MapName).TrimEnd('\0'));

        // clif.cpp:10930-10935: SG_KNOWLEDGE on a felt map at login, + 10% max weight per level (status.cpp:3684-3685)
        sg.Skills[TaekwonSkills.SG_KNOWLEDGE] = 5;
        var weight = sg.Status.MaxWeight;
        env.Run(() => TaekwonSkills.KnowledgeOnLogin(env.Map, sg));
        Assert.Equal(5, sg.Sc.Get(TaekwonSc.Knowledge)?.Val1);
        Assert.Equal(weight + weight * 5 / 10, sg.Status.MaxWeight);
    }

    [Fact]
    public void BlessGivesExpForTheHatedMonsterUnderMiracle()
    {
        var env = new WorldEnv();
        var sg = env.AddPlayer(10, 10, JobTaekwon + 1, out _);
        var poring = env.Data.Mobs.Get("PORING")!.Id;
        sg.Skills[TaekwonSkills.SG_STAR_BLESS] = 3;
        env.Vars.SetNum(sg.CharId, "PC_HATE_MOB_STAR", poring + 1); // the variable keeps class + 1 (pc.cpp:2335)
        Assert.Equal(0, TaekwonSkills.BlessExpBonus(env.Map, sg, poring + 1)); // another monster
        env.Run(() => StatusChange.ScStart1(env.Map, sg, sg, TaekwonSc.Miracle, 100, 1, 60_000));
        Assert.Equal(60, TaekwonSkills.BlessExpBonus(env.Map, sg, poring + 1)); // mob.cpp:3095: every monster is a Star target, 20 * 3
    }

    [Fact]
    public void MissionCountsTheHuntedKillsAndPicksANewOneAtHundred()
    {
        var env = new WorldEnv();
        var tk = env.AddPlayer(10, 10, JobTaekwon, out var client);
        var mob = env.AddMob("PORING", 12, 10);
        env.Vars.SetNum(tk.CharId, TaekwonSkills.MissionIdVar, mob.Data.Id);
        env.Run(() => TaekwonSkills.MissionKill(env.Map, tk, mob));
        Assert.Equal(1, env.Vars.GetNum(tk.CharId, TaekwonSkills.MissionCountVar));

        env.Vars.SetNum(tk.CharId, TaekwonSkills.MissionCountVar, 99);
        env.Run(() => TaekwonSkills.MissionKill(env.Map, tk, mob));
        var next = env.Vars.GetNum(tk.CharId, TaekwonSkills.MissionIdVar);
        Assert.NotEqual(0, next);
        Assert.Equal(0, env.Vars.GetNum(tk.CharId, TaekwonSkills.MissionCountVar));
        var target = env.Data.Mobs.Get((int)next)!;
        Assert.True(target.Level <= tk.Character.BaseLevel); // RMF_CHECK_MOB_LV

        // another job does not count (mob.cpp:3557: MAPID_TAEKWON only)
        var sn = env.AddPlayer(11, 11, JobSuperNovice, out _);
        env.Vars.SetNum(sn.CharId, TaekwonSkills.MissionIdVar, mob.Data.Id);
        env.Run(() => TaekwonSkills.MissionKill(env.Map, sn, mob));
        Assert.Equal(0, env.Vars.GetNum(sn.CharId, TaekwonSkills.MissionCountVar));
    }

    // mob.cpp:3559-3562: with taekwon_mission_mobname 1 any RC2_GOBLIN kill counts for a goblin mission; the default 0
    // counts only the same monster.
    [Fact]
    public void MissionMobnameOneCountsEveryGoblin()
    {
        var env = new WorldEnv();
        var tk = env.AddPlayer(10, 10, JobTaekwon, out _);
        var goblins = env.Data.Mobs.All.Where(m => m.Race2.Contains(1 /* RC2_GOBLIN */)).Take(2).ToList();
        Assert.Equal(2, goblins.Count);
        var mob = env.AddMob(goblins[1].AegisName, 12, 10);
        env.Vars.SetNum(tk.CharId, TaekwonSkills.MissionIdVar, goblins[0].Id);
        env.Run(() => TaekwonSkills.MissionKill(env.Map, tk, mob));
        Assert.Equal(0, env.Vars.GetNum(tk.CharId, TaekwonSkills.MissionCountVar));
        env.Run(() => TaekwonSkills.MissionKill(env.Map, tk, mob, missionMobname: 1));
        Assert.Equal(1, env.Vars.GetNum(tk.CharId, TaekwonSkills.MissionCountVar));
        var poring = env.AddMob("PORING", 13, 10);
        env.Run(() => TaekwonSkills.MissionKill(env.Map, tk, poring, missionMobname: 1));
        Assert.Equal(1, env.Vars.GetNum(tk.CharId, TaekwonSkills.MissionCountVar));
    }

    [Fact]
    public void DieCounterTakesTheSuperNoviceBonusAway()
    {
        var env = new WorldEnv();
        var sn = env.AddPlayer(10, 10, JobSuperNovice, out _, jobLevel: 70);
        env.Run(() => StatusNotify.Recalc(sn, env.Data));
        Assert.Equal(0, DieCounter.Get(sn));
        var str = sn.Status.Str; // status.cpp:4268-4276: never died at job 70, + 10
        env.Run(() => DieCounter.Died(env.Map, sn));
        Assert.Equal(1, env.Vars.GetNum(sn.CharId, DieCounter.Var));
        Assert.Equal(str - 10, sn.Status.Str); // pc.cpp:10634-10643: the first death recalculates
        Assert.Equal(sn.Status.Agi, sn.Status.Str); // every stat lost the same 10
    }

    [Fact]
    public void SoulStatusesChangeTheStats()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobKnight, baseLv: 99);
        Recalc(env, p);
        foreach (var (name, id) in new[] { ("SOULGOLEM", SoulReaperSc.SoulGolem), ("SOULSHADOW", SoulReaperSc.SoulShadow),
                     ("SOULFALCON", SoulReaperSc.SoulFalcon), ("SOULFAIRY", SoulReaperSc.SoulFairy) })
            Assert.Equal((name, env.Data.StatusChanges.IdOf(name)), (name, id));
        var before = p.Status;
        StatusData With(int type)
        {
            // a fresh player each time: the links fail on each other, also just after one ended (sc->lastEffect)
            var q = env.AddPlayer(12, 12, out _, job: JobKnight, baseLv: 99);
            Recalc(env, q);
            env.Run(() => StatusChange.ScStart1(env.Map, q, q, type, 100, 5, 60_000));
            Assert.True(q.Sc.Has(type));
            return q.Status;
        }
        var golem = With(SoulReaperSc.SoulGolem);
        Assert.Equal(before.Def + 300, golem.Def); // SC_SOULGOLEM val2 60 * lv (status.cpp:7752-7753)
        Assert.Equal(before.Mdef + 40, golem.Mdef); // val3 15 + 5 * lv
        var shadow = With(SoulReaperSc.SoulShadow);
        Assert.Equal(before.Cri + 200, shadow.Cri); // SC_SOULSHADOW 10 * val3 (status.cpp:7527-7528)
        Assert.Equal(before.Amotion - 30, shadow.Amotion); // 10 * val2 off the ASPD (status.cpp:8387-8388)
        var falcon = With(SoulReaperSc.SoulFalcon);
        Assert.Equal(before.Hit + 13, falcon.Hit); // SC_SOULFALCON val3
        Assert.Equal(before.Watk + before.Watk2 + 50, falcon.Watk + falcon.Watk2); // val2 10 * lv (bare hands: on watk2)
        var fairy = With(SoulReaperSc.SoulFairy);
        Assert.Equal(before.MatkMin + 50, fairy.MatkMin); // SC_SOULFAIRY val2 (status.cpp:7458-7459)
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SoulReaperSc.SoulFairy, 100, 5, 60_000));
        Assert.Equal(7, TaekwonHooks.VarCastReduction(p.Sc)); // val3, the variable cast cut
    }

    [Fact]
    public void KnightSpiritShowsOneHandQuickenOnlyWhileLinked()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobKnight, baseLv: 99);
        // player_skillup_limit: the Knight tree shows once the 49 Swordman points are spent
        foreach (var (id, lv) in new[] { (SkillIds.SM_SWORD, 10), (SkillIds.SM_TWOHAND, 10), (SkillIds.SM_RECOVERY, 10), (SkillIds.SM_BASH, 10), (SkillIds.SM_PROVOKE, 9) })
            p.Skills[id] = lv;
        env.Learn(p, SkillIds.KN_TWOHANDQUICKEN, 10);
        Assert.Equal(10, SkillTree.Check(p, SkillIds.KN_TWOHANDQUICKEN));
        Assert.Equal(0, SkillTree.Check(p, SkillIds.KN_ONEHAND));
        env.Run(() => StatusChange.ScStart2(env.Map, p, p, TaekwonSc.Spirit, 100, 1, SoulLinkerSkills.SL_KNIGHT, 60_000));
        Assert.True(SoulLinkerSkills.HasSpirit(p, SoulLinkerSkills.SL_KNIGHT));
        Assert.Equal(1, SkillTree.Check(p, SkillIds.KN_ONEHAND)); // pc.cpp:2742-2747: level 1, SKILL_FLAG_TEMPORARY
        Assert.False(p.Skills.ContainsKey(SkillIds.KN_ONEHAND)); // not saved
        Assert.Contains(client.Sent.OfType<ZcSkillinfoList>(), l => l.Skills.Any(i => i.Id == SkillIds.KN_ONEHAND && i.UpFlag == 0));
        env.Run(() => StatusChange.End(env.Map, p, TaekwonSc.Spirit));
        Assert.Equal(0, SkillTree.Check(p, SkillIds.KN_ONEHAND));
    }

    [Fact]
    public void PriestSpiritMakesHolyLightFiveTimes()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobPriest, baseLv: 99);
        var mob = env.AddMob("PORING", 12, 10);
        int Ratio()
        {
            var r = 100;
            SkillImpls.Get(ClassicGapSkills.AL_HOLYLIGHT)!.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), 1, ref r, 0);
            return r;
        }
        var plain = env.Run(Ratio);
        Assert.Equal(15, ClassicGapSkills.ConsumeSp(p, ClassicGapSkills.AL_HOLYLIGHT, 15));
        env.Run(() => StatusChange.ScStart2(env.Map, p, p, TaekwonSc.Spirit, 100, 1, SoulLinkerSkills.SL_PRIEST, 60_000));
        Assert.Equal(plain * 5, env.Run(Ratio)); // holylight.cpp: x5 under the Priest link
        Assert.Equal(75, ClassicGapSkills.ConsumeSp(p, ClassicGapSkills.AL_HOLYLIGHT, 15)); // skill.cpp:9600-9612
    }

    [Fact]
    public void MonkSpiritMakesCombosCostTwoSp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobMonk, baseLv: 99);
        Assert.Equal(11, SoulLinkerSkills.AdjustSp(p, SkillIds.MO_CHAINCOMBO, 11));
        env.Run(() => StatusChange.ScStart2(env.Map, p, p, TaekwonSc.Spirit, 100, 1, SoulLinkerSkills.SL_MONK, 60_000));
        Assert.Equal(2, SoulLinkerSkills.AdjustSp(p, SkillIds.MO_CHAINCOMBO, 11)); // skill.cpp:9986-9992
        Assert.Equal(2, SoulLinkerSkills.AdjustSp(p, SkillIds.MO_COMBOFINISH, 14));
        Assert.Equal(30, SoulLinkerSkills.AdjustSp(p, SkillIds.MO_INVESTIGATE, 30));
    }

    [Fact]
    public void KainaCutsTheEsSpAndRaisesMaxSp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobTaekwon + 3, baseLv: 90); // JOB_SOUL_LINKER
        Recalc(env, p);
        var maxSp = p.Status.MaxSp;
        p.Skills[SoulLinkerSkills.SL_KAINA] = 5;
        Recalc(env, p);
        Assert.Equal(maxSp + 150, p.Status.MaxSp); // status.cpp:3310-3311: 30 * lv
        Assert.Equal(100 - 100 * 7 * 5 / 100, SoulLinkerSkills.AdjustSp(p, SoulLinkerSkills.SL_STUN, 100)); // base level 90: 7% per level
    }

    [Fact]
    public void RogueSpiritSpeedsChaseWalk()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobStalker, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, StalkerSc.ChaseWalk, 100, 5, 60_000));
        Assert.Equal(10, p.Sc.Get(StalkerSc.ChaseWalk)!.Val3); // 35 - 5 * lv
        env.Run(() => StatusChange.End(env.Map, p, StalkerSc.ChaseWalk));
        env.Run(() => StatusChange.ScStart2(env.Map, p, p, TaekwonSc.Spirit, 100, 1, SoulLinkerSkills.SL_ROGUE, 60_000));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, StalkerSc.ChaseWalk, 100, 5, 60_000));
        Assert.Equal(-30, p.Sc.Get(StalkerSc.ChaseWalk)!.Val3); // status.cpp:11261-11262: 40 more
    }

    [Fact]
    public void NyangGrassTakesThePlayersDefAway()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobKnight, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SoulReaperSc.SoulGolem, 100, 5, 60_000));
        Assert.True(p.Status.Def > 0);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SummonerSc.NyangGrass, 100, 1, 60_000));
        Assert.Equal(0, p.Status.Def); // status.cpp:7765-7770: a player has no DEF
        Assert.Equal(0, p.Status.Mdef); // status.cpp:7935-7940
    }

    [Fact]
    public void SonicClawCritsOnlyWithTheCommune()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobKnight, baseLv: 99);
        Assert.True(SpiritHandlerSkills.NoCritical(p, SpiritHandlerSkills.SH_CHUL_HO_SONIC_CLAW)); // battle.cpp:3121-3125
        Assert.False(SpiritHandlerSkills.NoCritical(p, SpiritHandlerSkills.SH_HOGOGONG_STRIKE));
        p.Skills[SpiritHandlerSkills.SH_COMMUNE_WITH_CHUL_HO] = 1;
        Assert.False(SpiritHandlerSkills.NoCritical(p, SpiritHandlerSkills.SH_CHUL_HO_SONIC_CLAW));
    }

    [Fact]
    public void TaekwonPowerAndDevil()
    {
        var env = new SkillEnv();
        var tk = env.AddPlayer(10, 10, out _, job: JobTaekwon, baseLv: 99);
        Assert.Equal(0, TaekwonSkills.PowerRate(tk));
        tk.Skills[TaekwonSkills.TK_POWER] = 5;
        Assert.Equal(100, TaekwonSkills.PowerRate(tk)); // battle.cpp:4216-4222: 20 * lv

        var sg = env.AddPlayer(11, 10, out _, job: JobTaekwon + 1, baseLv: 99); // JOB_STAR_GLADIATOR, job level 1
        sg.Skills[TaekwonSkills.SG_DEVIL] = 10;
        Assert.Equal(0, TaekwonSkills.DevilAspd(env.Data.Jobs, sg)); // only at the max job level
        sg.Character.JobLevel = (short)env.Data.Jobs.Get(sg.Character.Class)!.MaxJobLevel;
        Assert.Equal(11, TaekwonSkills.DevilAspd(env.Data.Jobs, sg)); // status.cpp:2390-2391: 1 + lv
    }

    [Fact]
    public void SummonerPassives()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobSummoner, baseLv: 99);
        Recalc(env, p);
        var before = p.Status;
        p.Skills[SummonerSkills.SU_POWEROFLIFE] = 1;
        p.Skills[SummonerSkills.SU_POWEROFLAND] = 1;
        p.Skills[SummonerSkills.SU_POWEROFSEA] = 1;
        p.Skills[SummonerSkills.SU_SPRITEMABLE] = 1;
        p.Skills[SummonerSkills.SU_SOULATTACK] = 1;
        Recalc(env, p);
        var s = p.Status;
        Assert.Equal(before.Int + 20, s.Int); // status.cpp:4287-4288
        Assert.True(s.Hit >= before.Hit + 20); // + 20, and the INT does not touch HIT
        Assert.Equal(before.Flee + 20, s.Flee); // status.cpp:4521-4522
        Assert.Equal(before.Cri + 200, s.Cri); // status.cpp:4440-4441
        Assert.Equal(before.Rhw.Range + SummonerSkills.SoulAttackRange, s.Rhw.Range); // status.cpp:4511-4512
        Assert.True(s.MaxHp >= before.MaxHp + 2000); // SU_SPRITEMABLE + SU_POWEROFSEA (status.cpp:3152-3158)
        Assert.True(s.MaxSp >= before.MaxSp + 200); // status.cpp:3316-3322 (INT raises it too)
        Assert.True(p.Sc.Has(SummonerSc.SpriteMable)); // status.cpp:4985-4989: the status of a learned skill
        Assert.True(p.Sc.Has(SummonerSc.SoulAttack));
        Assert.True(SummonerSkills.LongNormalAttack(p)); // battle.cpp:5316-5317
        Assert.True(SummonerSkills.StrForRanged(p)); // battle.cpp:2465-2468
        Assert.Equal(10, SummonerSkills.HealBonus(p)); // skill.cpp:610-621, fewer than 20 Sea levels
        Assert.Equal(0, SummonerSkills.LifeAtkRate(p, 0x40, 0x40, 0x02)); // needs 20 Life levels

        p.Skills.Remove(SummonerSkills.SU_SOULATTACK); // pc_resetskill / pc_jobchange
        Recalc(env, p);
        Assert.False(p.Sc.Has(SummonerSc.SoulAttack));
    }
}
