// Mercenary skills (Core/Skills/MercenarySkills.cs, MercenaryPort, the UnitSkill hooks). Expected behaviour from rathena
// (commit 1c33058): clif.cpp clif_parse_UseSkillToId_mercenary 12818-12840 / _ToPos_ 12842-12868 and
// clif_mercenary_skillblock 18322-18355, skill.cpp skill_isNotOk_mercenary 1111-1127, skill_check_condition_mercenary
// 3552-3655, skill_blockmerc_start / _clear 14022-14053, skills/mercenary/*.cpp; the skill lists from
// db/mercenary_db.yml (Archer01 6017: MA_DOUBLE 2, MER_AUTOBERSERK 1) and the costs from db/re/skill_db.yml
// (MS_BASH 8 SP at level 1, MS_MAGNUM 30 SP and 20 % HP it does not take, MER_INVINCIBLEOFF2 30 s cooldown).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Skills.MercenarySkills;

namespace RoServer.Core.Tests.Companions;

public sealed class MercenarySkillTests
{
    private const int Archer01 = 6017, Swordman10 = 6046;
    private static readonly Lazy<MercenaryDb> Mercs = new(() => MercenaryDb.Load(TestData.Paths, SkillData_.Skills));

    private sealed class Env
    {
        private int _nextId = 160_000_000;
        private static int _nextAid = 2_800_000;

        public Env(int seed = 3, bool serverAi = false)
        {
            var d = SkillData_.Data();
            Data = new GameData
            {
                Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
                AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
                Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra,
                Spellbook = d.Spellbook, ItemGroups = d.ItemGroups, Mercenaries = Mercs.Value, CompanionServerAi = serverAi,
            };
            Clock = new ManualClock(10_000);
            Map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 50), 50).ToArray()), Clock)
            {
                Data = Data, Random = new SeededRandom(seed),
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

        public Player AddPlayer(int x, int y, out FakeClient client, int baseLevel = 90)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            client = new FakeClient();
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "M" + aid, Class = 1, BaseLevel = (short)baseLevel, JobLevel = 1,
                LastMap = "test", LastX = (short)x, LastY = (short)y, Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1,
                SaveMap = "test", SaveX = (short)x, SaveY = (short)y,
            };
            var p = new Player(client, aid, 0, row);
            p.Status = Data.Status.Calc(p);
            row.MaxHp = row.Hp = p.Status.MaxHp;
            row.MaxSp = row.Sp = p.Status.MaxSp;
            Run(() => Map.Add(p));
            return p;
        }

        /// <summary>A mercenary with the status of a database entry and the given skills (a copy, the shared database is not changed).</summary>
        public Mercenary Merc(Player p, int template, params (int Id, int Lv)[] skills)
        {
            var t = Mercs.Value.Get(template)!;
            var db = new MercenaryData
            {
                Id = t.Id, AegisName = t.AegisName, Name = t.Name, Level = t.Level, MaxHp = t.MaxHp, MaxSp = 1000, Atk = t.Atk, Atk2 = t.Atk2,
                Def = t.Def, Mdef = t.Mdef, Str = t.Str, Agi = t.Agi, Vit = t.Vit, Int = t.Int, Dex = t.Dex, Luk = t.Luk, Range = t.Range,
                ViewRange = t.ViewRange, ChaseRange = t.ChaseRange, Size = t.Size, Race = t.Race, Element = t.Element,
                ElementLevel = t.ElementLevel, Speed = t.Speed, Adelay = t.Adelay, Amotion = t.Amotion, Dmotion = t.Dmotion,
            };
            foreach (var (id, lv) in skills) db.Skills[id] = lv;
            var md = new Mercenary(_nextId++, p, db) { LifeTime = 3_600_000 };
            md.SetVitals(db.MaxHp, db.MaxSp);
            Run(() => MercenaryPort.Attach(Map, p, md, Data, newContract: true, Map.Now));
            Assert.Same(Map, md.Map);
            return md;
        }

        public Mob AddMob(string aegis, int x, int y)
        {
            var data = Data.Mobs.Get(aegis) ?? throw new ArgumentException(aegis);
            var md = new Mob(_nextId++, data, null, data.Name, -1, x, y);
            Assert.Equal(0, Run(() => Spawner.Spawn(Map, md)));
            return md;
        }

        public bool UseId(Player p, int skillId, int lv, int targetId) => Run(() => UnitSkill.RequestId(Map, p, skillId, lv, targetId));
        public bool UsePos(Player p, int skillId, int lv, int x, int y) => Run(() => UnitSkill.RequestPos(Map, p, skillId, lv, x, y));

        /// <summary>Ends the cast (and the delay after it).</summary>
        public void Finish() => Advance(5000);
    }

    private static int Sc_(Env env, string name) => env.Data.StatusChanges.IdOf(name);

    private static BattleUnit Bu(int level = 90, int size = 1) =>
        new(null!, BlType.Mer, new StatusData(), level, 0, 0, 1, size);

    // ---- database and packets ----

    [Fact]
    public void The_database_reads_the_skill_lists()
    {
        var archer = Mercs.Value.Get(Archer01)!;
        Assert.Equal(2, archer.Skills[MA_DOUBLE]);
        Assert.Equal(1, archer.Skills[MER_AUTOBERSERK]);
        Assert.Equal(2, archer.Skills.Count);
        Assert.All(Mercs.Value.Get(Swordman10)!.Skills.Keys, id => Assert.True(IsMercSkill(id)));
        Assert.True(IsMercSkill(8201) && IsMercSkill(8241) && !IsMercSkill(8200) && !IsMercSkill(8242));
    }

    [Fact]
    public void The_skill_list_goes_to_the_master_on_spawn()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Archer01, (MA_DOUBLE, 2), (MA_CHARGEARROW, 1));
        var list = client.Of<ZcMerSkillinfoList>().Last();
        Assert.Equal([MA_DOUBLE, MA_CHARGEARROW], list.Skills.Select(s => (int)s.Id));
        var ds = list.Skills[0];
        Assert.Equal(2, ds.Level);
        Assert.Equal(12, ds.Sp);
        Assert.Equal(1u, ds.Inf); // INF_ATTACK_SKILL
        Assert.Equal(0, ds.Upgradable);
        Assert.Equal("MA_DOUBLE", System.Text.Encoding.ASCII.GetString(ds.Name).TrimEnd('\0'));
        Assert.Equal(4 + 2 * MerSkillinfo.Size, list.Encode().Length);
        Assert.Equal(2, CheckSkill(md, MA_DOUBLE));
        Assert.Equal(0, CheckSkill(md, MS_BASH));
    }

    // ---- the request path ----

    [Fact]
    public void Bash_hits_the_target_and_takes_the_mercenary_sp()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10, (MS_BASH, 5));
        var mob = env.AddMob("PORING", md.X + 1, md.Y);
        var sp = md.Sp;
        Assert.True(env.UseId(p, MS_BASH, 5, mob.Id));
        env.Finish();
        Assert.Equal(sp - 8, md.Sp); // MS_BASH 8 SP at levels 1-5
        var hit = Assert.Single(client.Of<ZcNotifySkill>(), n => n.SkillId == MS_BASH);
        Assert.Equal((uint)md.Id, hit.Aid);
        Assert.Contains(client.Of<ZcMerParChange>(), c => c.Type == MercenaryPort.SpSp);
    }

    [Fact]
    public void The_level_is_capped_and_unknown_skills_are_refused()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10, (MS_BASH, 1));
        var mob = env.AddMob("PORING", md.X + 1, md.Y);
        Assert.False(env.UseId(p, MA_DOUBLE, 1, mob.Id)); // the mercenary does not have it
        var sp = md.Sp;
        Assert.True(env.UseId(p, MS_BASH, 10, mob.Id));
        env.Finish();
        Assert.Equal(sp - 8, md.Sp); // level 1: 8 SP
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == MS_BASH && n.Level == 1);
        // a player without a mercenary
        var p2 = env.AddPlayer(30, 30, out _);
        Assert.False(env.UseId(p2, MS_BASH, 1, mob.Id));
    }

    [Fact]
    public void Not_enough_sp_fails_with_the_sp_message()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10, (MS_BASH, 5));
        md.SetVitals(md.Hp, 8); // needs more than 8
        var mob = env.AddMob("PORING", md.X + 1, md.Y);
        env.UseId(p, MS_BASH, 5, mob.Id);
        env.Finish();
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == MS_BASH && f.Cause == (byte)SkillFail.SpInsufficient);
        Assert.Equal(8, md.Sp);
        Assert.DoesNotContain(client.Of<ZcNotifySkill>(), n => n.SkillId == MS_BASH);
    }

    [Fact]
    public void Cooldowns_block_the_skill_until_cleared()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10, (MER_INVINCIBLEOFF2, 1));
        var mob = env.AddMob("PORING", md.X + 1, md.Y);
        Assert.True(env.UseId(p, MER_INVINCIBLEOFF2, 1, mob.Id));
        env.Finish();
        Assert.Contains(client.Of<ZcSkillPostdelay>(), d => d.SkillId == MER_INVINCIBLEOFF2 && d.DelayTm == 30000);
        Assert.True(Blocked(md, MER_INVINCIBLEOFF2, env.Map.Now));
        p.SkillState.ShowDelay = true;
        client.Clear();
        Assert.False(env.UseId(p, MER_INVINCIBLEOFF2, 1, mob.Id));
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == MER_INVINCIBLEOFF2 && f.Cause == (byte)SkillFail.SkillInterval);
        // skill_blockmerc_clear (@resetcooltime)
        client.Clear();
        env.Run(() => BlockClear(md));
        Assert.Contains(client.Of<ZcSkillPostdelay>(), d => d.SkillId == MER_INVINCIBLEOFF2 && d.DelayTm == 0);
        Assert.False(Blocked(md, MER_INVINCIBLEOFF2, env.Map.Now));
        Assert.True(env.UseId(p, MER_INVINCIBLEOFF2, 1, mob.Id));
        // and the cooldown runs out by itself
        env.Advance(31_000);
        Assert.False(Blocked(md, MER_INVINCIBLEOFF2, env.Map.Now));
    }

    [Fact]
    public void Self_skills_aim_at_the_mercenary()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10, (MS_PARRYING, 4));
        Assert.True(env.UseId(p, MS_PARRYING, 4, p.Id)); // INF_SELF_SKILL: the target becomes the mercenary
        env.Finish();
        Assert.True(md.Sc.Has(LordKnightSc.Parrying));
        Assert.False(p.Sc.Has(LordKnightSc.Parrying));
        Assert.Equal(20 + 4 * 3, md.Sc.Get(LordKnightSc.Parrying)!.Val2); // block chance
    }

    // ---- support skills ----

    [Theory]
    [InlineData(MER_BLESSING, Sc.Blessing)]
    [InlineData(MER_INCAGI, Sc.IncreaseAgi)]
    [InlineData(MER_KYRIE, Sc.Kyrie)]
    public void Buffs_start_their_status_on_the_master(int skillId, int sc)
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        env.Merc(p, Swordman10, (skillId, 5));
        Assert.True(env.UseId(p, skillId, 5, p.Id));
        env.Finish();
        Assert.True(p.Sc.Has(sc));
        Assert.Equal(5, p.Sc.Get(sc)!.Val1);
    }

    [Theory]
    [InlineData(MER_BENEDICTION, Sc.Curse)]
    [InlineData(MER_BENEDICTION, Sc.Blind)]
    [InlineData(MER_COMPRESS, Sc.Bleeding)]
    [InlineData(MER_MENTALCURE, Sc.Confusion)]
    [InlineData(MER_RECUPERATE, Sc.Poison)]
    [InlineData(MER_RECUPERATE, Sc.Silence)]
    [InlineData(MER_REGAIN, Sc.Stun)]
    [InlineData(MER_REGAIN, Sc.Sleep)]
    [InlineData(MER_TENDER, Sc.Freeze)]
    public void Cures_end_the_statuses(int skillId, int sc)
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        env.Merc(p, Swordman10, (skillId, 1));
        Assert.True(env.Run(() => StatusChange.Start(env.Map, null, p, sc, 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid)));
        env.UseId(p, skillId, 1, p.Id);
        env.Finish();
        Assert.False(p.Sc.Has(sc));
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == skillId && u.TargetAid == (uint)p.Id);
    }

    [Fact]
    public void Magnificat_covers_the_mercenary_and_its_master()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10, (MER_MAGNIFICAT, 1));
        Assert.True(env.UseId(p, MER_MAGNIFICAT, 1, md.Id));
        env.Finish();
        Assert.True(md.Sc.Has(Sc.Magnificat));
    }

    [Fact]
    public void Quicken_and_berserk_speed_up_the_attacks()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10, (MER_QUICKEN, 10), (MS_BERSERK, 1));
        var amotion = md.Status.Amotion;
        Assert.True(env.UseId(p, MER_QUICKEN, 10, md.Id));
        env.Finish();
        Assert.True(md.Sc.Has(Sc_(env, "SC_MERC_QUICKEN")));
        Assert.Equal(Math.Max(100, amotion * 700 / 1000), md.Status.Amotion); // aspd_rate 1000 - 300
        // the status ends: back to the database value
        env.Run(() => StatusChange.End(env.Map, md, Sc_(env, "SC_MERC_QUICKEN")));
        Assert.Equal(amotion, md.Status.Amotion);
    }

    [Fact]
    public void Defender_and_auto_guard_toggle()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10, (ML_DEFENDER, 1), (ML_AUTOGUARD, 5));
        env.UseId(p, ML_AUTOGUARD, 5, md.Id);
        env.Finish();
        Assert.True(md.Sc.Has(Sc.AutoGuard));
        env.UseId(p, ML_AUTOGUARD, 5, md.Id);
        env.Finish();
        Assert.False(md.Sc.Has(Sc.AutoGuard));
        var amotion = md.Status.Amotion;
        Assert.True(env.UseId(p, ML_DEFENDER, 1, md.Id));
        env.Finish();
        Assert.True(md.Sc.Has(Sc.Defender));
        Assert.Equal(200, md.Sc.Get(Sc.Defender)!.Val4); // aspd penalty 250 - 50
        Assert.Equal(Math.Min(8000, amotion * 1200 / 1000), md.Status.Amotion); // aspd_rate += val4: slower (status.cpp:8493-8494)
    }

    [Fact]
    public void Reflect_shield_auto_berserk_and_sight_start_on_the_mercenary()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10, (MS_REFLECTSHIELD, 5), (MER_AUTOBERSERK, 1), (MER_SIGHT, 1));
        env.UseId(p, MS_REFLECTSHIELD, 5, md.Id);
        env.Finish();
        Assert.Equal(10 + 5 * 3, md.Sc.Get(Sc.ReflectShield)!.Val2);
        env.UseId(p, MER_AUTOBERSERK, 1, md.Id);
        env.Finish();
        Assert.True(md.Sc.Has(Sc.AutoBerserk));
        env.UseId(p, MER_SIGHT, 1, md.Id);
        env.Finish();
        Assert.True(md.Sc.Has(Sc.Sight));
    }

    [Fact]
    public void Scapegoat_gives_the_master_its_hp_and_dies()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10, (MER_SCAPEGOAT, 1));
        p.Character.Hp = 1;
        var mhp = md.Hp;
        Assert.True(env.UseId(p, MER_SCAPEGOAT, 1, md.Id));
        env.Finish();
        Assert.Equal(Math.Min(1 + mhp, p.Status.MaxHp), p.Character.Hp);
        Assert.Null(p.Merc); // mercenary_dead
        Assert.Contains(client.Of<ZcMsg>(), m => m.MsgId == MercenaryPort.MsiMerDie);
    }

    [Fact]
    public void Devotion_protects_the_master_only()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client, baseLevel: 99);
        var md = env.Merc(p, Swordman10, (ML_DEVOTION, 3));
        Assert.True(env.UseId(p, ML_DEVOTION, 3, p.Id));
        env.Finish();
        Assert.True(md.DevotionFlag);
        var sce = p.Sc.Get(Devotion.Sc)!;
        Assert.Equal(md.Id, sce.Val1);
        Assert.Same(md, env.Run(() => Devotion.Protector(env.Map, p)));
        var link = client.Of<ZcDevotionlist>().Last();
        Assert.Equal((uint)md.Id, link.SrcId);
        Assert.Equal((uint)p.Id, link.Target0);
        // the hit goes to the mercenary
        var hp = md.Hp;
        env.Run(() => Devotion.Redirect(env.Map, md, p, 100, 0, 0, weapon: false));
        Assert.Equal(hp - 100, md.Hp);
        // the link ends
        env.Run(() => StatusChange.End(env.Map, p, Devotion.Sc));
        Assert.False(md.DevotionFlag);
        Assert.Equal(0u, client.Of<ZcDevotionlist>().Last().Target0);
    }

    // ---- skills on monsters ----

    [Fact]
    public void Decrease_agi_provoke_and_lex_divina_hit_the_monster()
    {
        var env = new Env(seed: 1);
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10, (MER_DECAGI, 5), (MER_PROVOKE, 5), (MER_LEXDIVINA, 3));
        var mob = env.AddMob("PORING", md.X + 2, md.Y);
        env.UseId(p, MER_DECAGI, 5, mob.Id);
        env.Finish();
        Assert.True(mob.Sc.Has(Sc.DecreaseAgi));
        env.UseId(p, MER_PROVOKE, 5, mob.Id);
        env.Finish();
        Assert.True(mob.Sc.Has(Sc.Provoke));
        Assert.Equal(md.Id, mob.TargetId);
        env.UseId(p, MER_LEXDIVINA, 3, mob.Id);
        Assert.False(mob.Sc.Has(Sc.Silence));
        env.Advance(1200); // silence after 1 s
        Assert.True(mob.Sc.Has(Sc.Silence));
        env.Finish();
        env.UseId(p, MER_LEXDIVINA, 3, mob.Id); // a silenced target: the silence ends
        env.Finish();
        Assert.False(mob.Sc.Has(Sc.Silence));
    }

    [Fact]
    public void Lex_divina_lifts_the_masters_silence()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        env.Merc(p, Swordman10, (MER_LEXDIVINA, 1));
        env.Run(() => StatusChange.Start(env.Map, null, p, Sc.Silence, 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid));
        Assert.True(env.UseId(p, MER_LEXDIVINA, 1, p.Id));
        env.Finish();
        Assert.False(p.Sc.Has(Sc.Silence));
    }

    [Fact]
    public void Estimation_shows_the_monster_to_the_master()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10, (MER_ESTIMATION, 1));
        var mob = env.AddMob("PORING", md.X + 2, md.Y);
        env.UseId(p, MER_ESTIMATION, 1, mob.Id);
        env.Finish();
        Assert.Contains(client.Of<ZcMonsterInfo>(), i => i.Job == mob.Data.Id);
    }

    [Fact]
    public void Mind_blaster_ends_invincible()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10, (MER_INVINCIBLEOFF2, 1));
        var mob = env.AddMob("PORING", md.X + 1, md.Y);
        var inv = Sc_(env, "SC_INVINCIBLE");
        env.Run(() => StatusChange.Start(env.Map, null, mob, inv, 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid));
        Assert.True(mob.Sc.Has(inv));
        env.UseId(p, MER_INVINCIBLEOFF2, 1, mob.Id);
        env.Finish();
        Assert.False(mob.Sc.Has(inv));
    }

    [Theory]
    [InlineData(MS_BASH, 5)]
    [InlineData(MER_CRASH, 5)]
    [InlineData(MA_DOUBLE, 2)]
    [InlineData(MA_CHARGEARROW, 1)]
    [InlineData(MA_SHARPSHOOTING, 2)]
    [InlineData(ML_PIERCE, 2)]
    [InlineData(ML_SPIRALPIERCE, 1)]
    [InlineData(MS_BOWLINGBASH, 5)]
    public void Attack_skills_hit_from_the_mercenary(int skillId, int lv)
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10, (skillId, lv));
        var mob = env.AddMob("PORING", md.X + 1, md.Y);
        Assert.True(env.UseId(p, skillId, lv, mob.Id));
        env.Finish();
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == skillId && n.Aid == (uint)md.Id);
    }

    [Fact]
    public void Magnum_break_hits_around_and_keeps_the_hp()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10, (MS_MAGNUM, 5));
        var a = env.AddMob("PORING", md.X + 1, md.Y);
        var b = env.AddMob("PORING", md.X - 1, md.Y + 1);
        var (hp, sp) = (md.Hp, md.Sp);
        Assert.True(env.UseId(p, MS_MAGNUM, 5, md.Id));
        env.Finish();
        Assert.Equal(hp, md.Hp); // needs HP, does not take it
        Assert.Equal(sp - 30, md.Sp);
        var hits = client.Of<ZcNotifySkill>().Where(n => n.SkillId == MS_MAGNUM).Select(n => n.TargetId).ToHashSet();
        Assert.Contains((uint)a.Id, hits);
        Assert.Contains((uint)b.Id, hits);
        Assert.True(md.Sc.Has(Sc.SubWeaponProperty));
    }

    [Fact]
    public void Brandish_spear_hits_in_front()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10, (ML_BRANDISH, 5));
        var mob = env.AddMob("PORING", md.X + 1, md.Y);
        var behind = env.AddMob("PORING", md.X + 2, md.Y);
        Assert.True(env.UseId(p, ML_BRANDISH, 5, mob.Id));
        env.Finish();
        var hits = client.Of<ZcNotifySkill>().Where(n => n.SkillId == ML_BRANDISH).Select(n => n.TargetId).ToHashSet();
        Assert.Contains((uint)mob.Id, hits);
        Assert.Contains((uint)behind.Id, hits);
    }

    [Fact]
    public void Arrow_shower_hits_the_ground_area()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Archer01, (MA_SHOWER, 2));
        var mob = env.AddMob("PORING", md.X + 3, md.Y);
        Assert.True(env.UsePos(p, MA_SHOWER, 2, mob.X, mob.Y));
        env.Finish();
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == MA_SHOWER && n.TargetId == (uint)mob.Id);
    }

    // ---- traps ----

    [Theory]
    [InlineData(MA_SKIDTRAP)]
    [InlineData(MA_LANDMINE)]
    [InlineData(MA_SANDMAN)]
    [InlineData(MA_FREEZINGTRAP)]
    public void Traps_are_placed_by_the_mercenary(int skillId)
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Archer01, (skillId, 1));
        Assert.True(env.UsePos(p, skillId, 1, md.X + 2, md.Y));
        env.Finish();
        var g = Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == skillId);
        Assert.Equal(md.Id, g.SrcId);
        if (skillId == MA_SKIDTRAP) Assert.Equal((md.X << 16) | md.Y, g.Val1); // the caster's position
    }

    [Fact]
    public void Remove_trap_removes_any_trap_in_range_of_the_master()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var other = env.AddPlayer(25, 25, out _);
        var md = env.Merc(p, Archer01, (MA_REMOVETRAP, 1));
        // somebody else's trap next to the master
        var g = env.Run(() => SkillUnits.Place(env.Map, other, SkillIds.HT_SKIDTRAP, 1, p.X + 1, p.Y, env.Map.Now))!;
        var cell = g.Units[0];
        Assert.True(env.UseId(p, MA_REMOVETRAP, 1, cell.Id));
        env.Finish();
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), x => x == g && x.Units.Contains(cell));
    }

    // ---- ratios (calculateSkillRatio of skills/mercenary/*.cpp, RENEWAL) ----

    [Theory]
    [InlineData(MS_BASH, 5, 0, 250)]
    [InlineData(MS_BOWLINGBASH, 5, 0, 300)]
    [InlineData(MS_MAGNUM, 5, 1, 200)]
    [InlineData(MS_MAGNUM, 5, 0, 150)]
    [InlineData(MA_DOUBLE, 2, 0, 110)]
    [InlineData(MA_SHOWER, 2, 0, 170)]
    [InlineData(MA_CHARGEARROW, 1, 0, 150)]
    [InlineData(ML_PIERCE, 2, 0, 120)]
    [InlineData(MER_CRASH, 5, 0, 150)]
    [InlineData(ML_BRANDISH, 5, 0, 200 + 100)] // ratio 200, + 200 / 2 above level 3
    [InlineData(ML_BRANDISH, 10, 0, 300 + 150 + 75 + 37)]
    [InlineData(ML_BRANDISH, 10, 2, 300 + 150)]
    [InlineData(MA_SHARPSHOOTING, 1, 0, 600)] // RE_LVL_DMOD(100) only above level 99
    public void Skill_ratios_follow_rathena(int skillId, int lv, int mflag, int expected)
    {
        var impl = SkillImpls.Get(skillId)!;
        var ratio = 100;
        impl.CalculateSkillRatio(Bu(), Bu(), lv, ref ratio, mflag);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void Pierce_hits_once_per_size_step()
    {
        var d = new DamageData { Div = 1 };
        SkillImpls.Get(ML_PIERCE)!.ModifyDamageData(d, Bu(), Bu(size: 2), 1);
        Assert.Equal(3, d.Div);
        var b = new DamageData { Blewcount = 3 };
        SkillImpls.Get(MS_BOWLINGBASH)!.ModifyDamageData(b, Bu(), Bu(), 1);
        Assert.Equal(0, b.Blewcount);
    }

    [Fact]
    public void Every_mercenary_skill_has_an_implementation()
    {
        for (var id = SkillBase; id < SkillBase + MaxMercSkill; id++)
            Assert.NotNull(SkillImpls.Get(id));
    }

    // ---- the fallback AI (not rathena) ----

    [Fact]
    public void The_server_ai_uses_an_attack_skill_on_the_masters_target()
    {
        var env = new Env(serverAi: true);
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10, (MS_BASH, 5));
        var mob = env.AddMob("PORING", md.X + 1, md.Y);
        env.Run(() => Combat.UnitAttack(env.Map, p, mob.Id, 1));
        env.Advance(1200);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == MS_BASH && n.Aid == (uint)md.Id);
    }

    // ---- natural regen, the ASPD rate, saved cooldowns, Change Undead, provoke_flag ----

    [Fact]
    public void The_mercenary_regenerates_hp_every_8_s_and_sp_every_6_s()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.Merc(p, Swordman10);
        env.Run(() => NaturalHeal.Start(env.Map));
        md.SetVitals(1, 1);
        var (hp, sp) = MercenaryPort.RegenValues(md);
        Assert.Equal((int)((md.Status.MaxHp * md.Status.Vit / 10000.0 + 1.0) * 6.0), hp);
        Assert.Equal((int)(md.Status.MaxSp * (md.Status.Int + 10.0) / 750.0 + 1.0), sp);
        env.Advance(5500);
        Assert.Equal((1, 1), (md.Hp, md.Sp));
        env.Advance(500); // natural_healsp_interval 8000 * 3 / 4, less half a heal tick
        Assert.Equal((1, 1 + sp), (md.Hp, md.Sp));
        env.Advance(2000); // natural_healhp_interval 6000 * 4 / 3
        Assert.Equal(1 + hp, md.Hp);
        Assert.Contains(client.Of<ZcMerParChange>(), c => c.Type == MercenaryPort.SpHp);
        // poisoned: no regen
        env.Run(() => StatusChange.Start(env.Map, null, md, Sc.Poison, 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid));
        var (hp2, sp2) = (md.Hp, md.Sp);
        env.Advance(10_000);
        Assert.True(md.Hp <= hp2); // the poison takes HP, nothing comes back
        Assert.Equal(sp2, md.Sp);
    }

    [Fact]
    public void The_other_aspd_rate_statuses_change_the_attack_motion()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10);
        var amotion = md.Status.Amotion;
        env.Run(() => StatusChange.Start(env.Map, null, md, Sc_(env, "SC_STEELBODY"), 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid));
        Assert.Equal(Math.Min(8000, amotion * 1250 / 1000), md.Status.Amotion); // +250 (status.cpp:8491-8492)
        env.Run(() => StatusChange.End(env.Map, md, Sc_(env, "SC_STEELBODY")));
        env.Run(() => StatusChange.Start(env.Map, null, md, Sc_(env, "SC_MADNESSCANCEL"), 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid));
        Assert.Equal(Math.Max(100, amotion * 800 / 1000), md.Status.Amotion); // -200 without SC_BERSERK
    }

    [Fact]
    public void Saved_cooldowns_come_back_when_the_mercenary_spawns()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10, (MER_INVINCIBLEOFF2, 1));
        var mob = env.AddMob("PORING", md.X + 1, md.Y);
        Assert.True(env.UseId(p, MER_INVINCIBLEOFF2, 1, mob.Id));
        env.Advance(10_000);
        var saved = env.Run(() => md.CloneForSave(env.Map.Now));
        var (skill, left) = Assert.Single(saved.SavedCooldowns);
        Assert.Equal(MER_INVINCIBLEOFF2, skill);
        Assert.InRange(left, 19_000, 20_000);

        // a load: the saved entries are applied by the spawn (mercenary_recv_data)
        var p2 = env.AddPlayer(30, 30, out var client2);
        var t = Mercs.Value.Get(Swordman10)!;
        var back = new Mercenary(170_000_000, p2, t) { LifeTime = 3_600_000 };
        back.SetVitals(t.MaxHp, t.MaxSp);
        back.SavedCooldowns.Add((MER_INVINCIBLEOFF2, 15_000));
        env.Run(() => MercenaryPort.Attach(env.Map, p2, back, env.Data, newContract: false, env.Map.Now));
        Assert.True(Blocked(back, MER_INVINCIBLEOFF2, env.Map.Now));
        Assert.Empty(back.SavedCooldowns);
        Assert.Contains(client2.Of<ZcSkillPostdelay>(), d => d.SkillId == MER_INVINCIBLEOFF2 && d.DelayTm == 15_000);
        env.Advance(15_100);
        Assert.False(Blocked(back, MER_INVINCIBLEOFF2, env.Map.Now));
    }

    [Fact]
    public void Blessing_on_a_change_undead_master_hits_for_1()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        env.Merc(p, Swordman10, (MER_BLESSING, 5));
        Assert.True(env.Run(() => StatusChange.Start(env.Map, null, p, Sc_(env, "SC_CHANGEUNDEAD"), 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid)));
        var hp = p.Character.Hp;
        Assert.True(env.UseId(p, MER_BLESSING, 5, p.Id));
        env.Finish();
        Assert.False(p.Sc.Has(Sc.Blessing));
        Assert.Equal(hp - 1, p.Character.Hp);
    }

    [Fact]
    public void Provoke_marks_the_monster()
    {
        var env = new Env(seed: 1);
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10, (MER_PROVOKE, 5));
        var mob = env.AddMob("PORING", md.X + 2, md.Y);
        env.UseId(p, MER_PROVOKE, 5, mob.Id);
        env.Finish();
        Assert.Equal(md.Id, mob.ProvokeFlag);
        Assert.Equal(md.Id, mob.TargetId);
        env.Run(() => MobAi.Target(env.Map, mob, md)); // the same target keeps the flag
        Assert.Equal(md.Id, mob.ProvokeFlag);
    }

    // ---- the kill bonus (mercenary_killbonus, status.cpp SC_MERC_*) ----

    [Fact]
    public void The_50th_kill_gives_a_kill_bonus_status()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10);
        md.KillCount = 49;
        env.Run(() => MercenaryPort.Kills(md, env.Map.Now));
        int[] types = [ScMercFleeUp, ScMercAtkUp, ScMercHpUp, ScMercSpUp, ScMercHitUp];
        var e = Assert.Single(types.Select(t => md.Sc.Get(t)).OfType<StatusChangeEntry>());
        Assert.InRange(e.Val1, 1, 5);
        Assert.Equal(300_000, e.Total);
        env.Run(() => MercenaryPort.Kills(md, env.Map.Now)); // the 51st: nothing new
        Assert.Single(types.Select(t => md.Sc.Get(t)).OfType<StatusChangeEntry>());
    }

    [Fact]
    public void Kill_bonus_statuses_raise_the_mercenary_status()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var md = env.Merc(p, Swordman10);
        var b = md.Status;
        var (atk, atk2, hit, flee, mhp, msp) = (b.Rhw.Atk, b.Rhw.Atk2, b.Hit, b.Flee, b.MaxHp, b.MaxSp);
        bool Start(int type, int lv) => env.Run(() => StatusChange.Start(env.Map, md, md, type, 10000, lv, 0, 0, 0, 300_000));
        Assert.True(Start(ScMercAtkUp, 3));
        Assert.Equal((atk + 45, atk2 + 45), (md.Status.Rhw.Atk, md.Status.Rhw.Atk2));
        Assert.True(Start(ScMercHitUp, 2));
        Assert.Equal(hit + 30, md.Status.Hit);
        Assert.True(Start(ScMercFleeUp, 1));
        Assert.Equal(flee + 15, md.Status.Flee);
        md.SetVitals(1, 1);
        Assert.True(Start(ScMercHpUp, 2));
        Assert.Equal(mhp * 110 / 100, md.Status.MaxHp);
        Assert.Equal(md.Status.MaxHp, md.Hp); // full HP after the start
        Assert.Equal(1, md.Sp);
        Assert.True(Start(ScMercSpUp, 4));
        Assert.Equal(msp * 120 / 100, md.Status.MaxSp);
        Assert.Equal(md.Status.MaxSp, md.Sp);
        // a weaker one keeps the level and renews the time
        env.Advance(1000);
        Assert.True(Start(ScMercAtkUp, 1));
        var e = md.Sc.Get(ScMercAtkUp)!;
        Assert.Equal((3, 45), (e.Val1, e.Val2));
        Assert.Equal(env.Map.Now + 300_000, e.EndTick);
        // only mercenaries take them
        Assert.False(env.Run(() => StatusChange.Start(env.Map, p, p, ScMercAtkUp, 10000, 5, 0, 0, 0, 300_000)));
    }
}
