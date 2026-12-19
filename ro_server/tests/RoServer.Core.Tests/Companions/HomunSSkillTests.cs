// Homunculus S skills and the homunculus's status changes (Core/Skills/HomunSSkills.cs, Core/Units/HomunculusPort.cs
// ApplyStatusChanges). Expected behaviour from rathena (commit 1c33058): status.cpp status_change_start 12379-12441,
// status_calc_flee 7627-7628 / 7697-7704, status_calc_def 7780-7781 / 7788-7789 / 7836-7837, status_calc_fix_aspd
// 8380-8381, status_calc_homunculus_ 5150-5153 (Eleanor), status_change_end 13530-13536 (Granitic Armor);
// skill.cpp skill_isNotOk_hom 1022-1097, skill_combo 2498-2512, skill_castend_nodamage_id 4432-4440 (Steinwand);
// battle.cpp battle_calc_damage 1899-1902 (Pain Killer), 1998-2002 (spheres); map.cpp map_moveblock 541-542;
// skills/homunculus/homunculus_summonlegion.cpp, homunculus_sonicclaw.cpp, homunculus_tinderbreaker.cpp.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using static RoServer.Core.Skills.HomunSSkills;

namespace RoServer.Core.Tests.Companions;

public sealed class HomunSSkillTests
{
    private const int Amistr = 6002, Eira = 6048, Bayeri = 6049, Sera = 6050, Dieter = 6051, Eleanor = 6052;
    private static readonly Lazy<HomunculusDb> Homs = new(() => HomunculusDb.Load(TestData.Paths, TestData.Items, SkillData_.Skills));

    private sealed class Env
    {
        private int _nextId = 160_000_000;
        private static int _nextAid = 2_800_000;

        public Env(int seed = 5)
        {
            var d = SkillData_.Data();
            Data = new GameData
            {
                Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
                AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
                Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra,
                Spellbook = d.Spellbook, ItemGroups = d.ItemGroups, Homunculi = Homs.Value,
            };
            Clock = new ManualClock(10_000);
            Map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()), Clock)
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

        public Player AddPlayer(int x, int y, out FakeClient client)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            client = new FakeClient();
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "S" + aid, Class = 18, BaseLevel = 50, JobLevel = 1,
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

        public Homunculus Homun(Player p, int cls, int level = 120)
        {
            var hd = Run(() => HomunculusPort.Create(Map, p, cls, Data, _nextId++)) ?? throw new InvalidOperationException("no homunculus");
            hd.HomLevel = level;
            hd.BaseMaxSp = 2000;
            hd.BaseMaxHp = 20000;
            Run(() => HomunculusPort.Recalc(hd, Data));
            hd.SetVitals(hd.MaxHp, hd.MaxSp);
            return hd;
        }

        public Mob AddMob(string aegis, int x, int y)
        {
            var data = Data.Mobs.Get(aegis) ?? throw new ArgumentException(aegis);
            var md = new Mob(_nextId++, data, null, data.Name, -1, x, y);
            Assert.Equal(0, Run(() => Spawner.Spawn(Map, md)));
            return md;
        }

        public void Cast(Unit src, Unit target, int skillId, int lv) =>
            Run(() => UnitSkill.CastEndNoDamageId(Map, src, target, skillId, lv, Clock.NowMs, 0));
    }

    [Fact]
    public void The_sc_type_numbers_match_the_status_database()
    {
        var sc = SkillData_.Data().StatusChanges;
        Assert.Equal(ScStyleChange, sc.IdOf("SC_STYLE_CHANGE"));
        Assert.Equal(ScTinderBreaker2, sc.IdOf("SC_TINDER_BREAKER2"));
        Assert.Equal(ScEqc, sc.IdOf("SC_EQC"));
        Assert.Equal(ScOveredBoost, sc.IdOf("SC_OVERED_BOOST"));
        Assert.Equal(ScGraniticArmor, sc.IdOf("SC_GRANITIC_ARMOR"));
        Assert.Equal(ScPainKiller, sc.IdOf("SC_PAIN_KILLER"));
        Assert.Equal(ScStoneWall, sc.IdOf("SC_STONE_WALL"));
        Assert.Equal(ScToxinOfMandara, sc.IdOf("SC_TOXIN_OF_MANDARA"));
        Assert.Equal(ScTempering, sc.IdOf("SC_TEMPERING"));
        Assert.Equal(MH_SUMMON_LEGION, SkillData_.Skills.IdOf("MH_SUMMON_LEGION"));
        Assert.Equal(MH_GOLDENE_TONE, SkillData_.Skills.IdOf("MH_GOLDENE_TONE"));
    }

    [Fact]
    public void Status_changes_change_the_homunculus_status()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Amistr);
        var def0 = hd.Status.Def;
        // HAMI_DEFENCE: SC_DEFENCE adds its value to a homunculus's DEF (status.cpp:7780-7781)
        env.Run(() => StatusChange.ScStart1(env.Map, hd, hd, HomunBasicSkills.ScDefence, 100, 3, 10_000));
        Assert.Equal(def0 + 20, hd.Status.Def);
        env.Run(() => StatusChange.End(env.Map, hd, HomunBasicSkills.ScDefence));
        Assert.Equal(def0, hd.Status.Def);
    }

    [Fact]
    public void Goldene_ferse_and_angriffs_modus_change_flee_atk_and_cannot_be_combined()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Bayeri);
        hd.Skills[MH_GOLDENE_FERSE] = 5;
        hd.Skills[MH_ANGRIFFS_MODUS] = 5;
        var (flee0, batk0, def0, maxHp0, amotion0) = (hd.Status.Flee, hd.Status.Batk, hd.Status.Def, hd.Status.MaxHp, hd.Status.Amotion);

        env.Cast(hd, hd, MH_GOLDENE_FERSE, 5);
        var gf = hd.Sc.Get(ScGoldeneFerse)!;
        Assert.Equal((60, 26, 12), (gf.Val2, gf.Val3, gf.Val4));
        Assert.Equal(flee0 + flee0 * 60 / 100, hd.Status.Flee);
        // RENEWAL_ASPD for BL_HOM: (amotion * fixed + bonus) / -100 + amotion, and 26 / -100 is 0 (status.cpp:6377)
        Assert.Equal(amotion0, hd.Status.Amotion);
        // skill_isNotOk_hom: Angriffs Modus fails silently while Goldene Ferse runs (skill.cpp:1032-1034)
        Assert.True(env.Run(() => HomunSkills.IsNotOk(env.Map, hd, p, MH_ANGRIFFS_MODUS, 5)));
        env.Run(() => StatusChange.End(env.Map, hd, ScGoldeneFerse));

        env.Cast(hd, hd, MH_ANGRIFFS_MODUS, 5);
        var am = hd.Sc.Get(ScAngriffsModus)!;
        Assert.Equal((150, 75), (am.Val2, am.Val3));
        Assert.Equal(batk0 + 150, hd.Status.Batk);
        Assert.Equal(flee0 - 75, hd.Status.Flee);
        Assert.Equal(def0 - 70, hd.Status.Def);
        Assert.Equal(maxHp0 * 125 / 100, hd.Status.MaxHp);
        // the interval drains 100 HP and 20 SP (status.cpp:14934-14939)
        var (hp, sp) = (hd.Hp, hd.Sp);
        env.Advance(1_000);
        Assert.Equal((hp - 100, sp - 20), (hd.Hp, hd.Sp));
    }

    [Fact]
    public void Overed_boost_fixes_flee_and_aspd_on_the_homunculus_and_the_master()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Bayeri);
        hd.Hunger = 60;
        env.Cast(hd, hd, MH_OVERED_BOOST, 5);
        Assert.Equal(600, hd.Status.Flee); // val2 = 400 + 40 * lv, final
        Assert.Equal(2000 - 190 * 10, hd.Status.Amotion); // AMOTION_ZERO_ASPD - val3 * AMOTION_INTERVAL
        Assert.True(p.Sc.Has(ScOveredBoost));
        Assert.Equal(600, p.Status.Flee);
        env.Run(() => StatusChange.End(env.Map, hd, ScOveredBoost));
        Assert.Equal(10, hd.Hunger); // hunger - 50 (status.cpp:13914-13918)
        Assert.NotEqual(600, hd.Status.Flee);
        var sp = p.Character.Sp;
        env.Run(() => StatusChange.End(env.Map, p, ScOveredBoost));
        Assert.Equal(sp - p.Status.MaxSp / 2, p.Character.Sp); // the master loses half its SP (status_zap)
    }

    [Fact]
    public void Eleanor_starts_fighting_and_style_change_switches()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Eleanor);
        Assert.Equal(MdFighting, hd.Sc.Get(ScStyleChange)!.Val1); // status.cpp:5150-5153
        env.Cast(hd, hd, MH_STYLE_CHANGE, 1);
        Assert.Equal(MdGrappling, hd.Sc.Get(ScStyleChange)!.Val1);
        env.Cast(hd, hd, MH_STYLE_CHANGE, 1);
        Assert.Equal(MdFighting, hd.Sc.Get(ScStyleChange)!.Val1);
    }

    [Fact]
    public void Sonic_claw_needs_fighting_and_a_sphere_then_opens_the_silvervein_window()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Eleanor);
        hd.Skills[MH_SONIC_CRAW] = 5;
        hd.Skills[MH_SILVERVEIN_RUSH] = 5;
        // no sphere: USESKILL_FAIL_SPIRITS with the count (skill.cpp:1088-1092)
        Assert.True(env.Run(() => HomunSkills.IsNotOk(env.Map, hd, p, MH_SONIC_CRAW, 5)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == MH_SONIC_CRAW && a.Cause == 74);
        // Silvervein Rush needs the Sonic Claw combo (USESKILL_FAIL_COMBOSKILL)
        Assert.True(env.Run(() => HomunSkills.IsNotOk(env.Map, hd, p, MH_SILVERVEIN_RUSH, 5)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == MH_SILVERVEIN_RUSH && a.Cause == 73);

        env.Run(() => { AddSpiritBall(env.Map, hd, 10); AddSpiritBall(env.Map, hd, 10); AddSpiritBall(env.Map, hd, 10); });
        Assert.Equal(3, hd.SpiritBall);
        Assert.Contains(client.Of<ZcSpirits>(), s => s.Aid == hd.Id && s.Num == 3);
        Assert.False(env.Run(() => HomunSkills.IsNotOk(env.Map, hd, p, MH_SONIC_CRAW, 5)));
        Assert.Equal(2, hd.SpiritBall); // one sphere spent, the client not told (hom_delspiritball type 1)

        var mob = env.AddMob("PORING", 21, 20);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, hd, mob, MH_SONIC_CRAW, 5, env.Clock.NowMs, 0));
        var hit = client.Of<ZcNotifySkill>().Last(n => n.SkillId == MH_SONIC_CRAW);
        Assert.Equal(2, hit.Count); // div = the spheres (homunculus_sonicclaw.cpp)
        var combo = hd.Sc.Get(MonkSc.Combo)!; // skill_combo: 2 s, never less than the attack motion
        Assert.Equal(MH_SONIC_CRAW, combo.Val1);
        Assert.False(env.Run(() => HomunSkills.IsNotOk(env.Map, hd, p, MH_SILVERVEIN_RUSH, 5)));
    }

    [Fact]
    public void Grappling_tinder_breaker_holds_the_target_until_it_moves()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Eleanor);
        hd.Skills[MH_TINDER_BREAKER] = 5;
        Assert.True(env.Run(() => HomunSkills.IsNotOk(env.Map, hd, p, MH_TINDER_BREAKER, 5)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == MH_TINDER_BREAKER && a.Cause == 82);
        env.Cast(hd, hd, MH_STYLE_CHANGE, 1); // grappling now
        var mob = env.AddMob("BAPHOMET", 25, 20);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, hd, mob, MH_TINDER_BREAKER, 5, env.Clock.NowMs, 0));
        Assert.True(mob.Sc.Has(ScTinderBreaker2));
        Assert.Equal((25, 20), (hd.X, hd.Y)); // unit_movepos onto the target's cell
        env.Run(() => env.Map.MoveBlock(mob, 26, 20));
        Assert.False(mob.Sc.Has(ScTinderBreaker2)); // map_moveblock
    }

    [Fact]
    public void Steinwand_walls_the_homunculus_and_its_master()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Bayeri);
        var def0 = hd.Status.Def;
        env.Cast(hd, hd, MH_STEINWAND, 2);
        Assert.Equal(2, env.Run(() => SkillUnits.Groups(env.Map).Count(g => g.SkillId == MH_STEINWAND)));
        env.Advance(200); // the unit timer runs skill_unit_onplace for the units already on the cells
        Assert.Equal((200, 60), (hd.Sc.Get(ScStoneWall)!.Val2, hd.Sc.Get(ScStoneWall)!.Val3)); // DEF, MDEF
        Assert.Equal(def0 + 200, hd.Status.Def); // SC_STONE_WALL: DEF + 100 * lv
        Assert.True(p.Sc.Has(ScStoneWall));
        // a second cast finds the walls there (skill_check_unit_range)
        env.Cast(hd, hd, MH_STEINWAND, 2);
        Assert.Equal(2, env.Run(() => SkillUnits.Groups(env.Map).Count(g => g.SkillId == MH_STEINWAND)));
        // stepping off the wall ends the status (skill_unit_onout)
        env.Run(() => env.Map.MoveBlock(hd, hd.X + 3, hd.Y));
        env.Advance(200);
        Assert.False(hd.Sc.Has(ScStoneWall));
    }

    [Fact]
    public void Pain_killer_cuts_each_hit_and_granitic_armor_hurts_when_it_ends()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Dieter);
        env.Cast(hd, hd, MH_PAIN_KILLER, 10);
        var pk = p.Sc.Get(ScPainKiller)!;
        Assert.Equal(Math.Min(200 * 10 * 120 / 150, 1000), pk.Val2);
        Assert.Equal(1, StatusDamage.Reduce(p, 0x01, 500, 0)); // at least 1 (battle.cpp:1899-1902)
        Assert.Equal(1500 - 1000, StatusDamage.Reduce(p, 0x01, 1500, 0));

        env.Cast(hd, hd, MH_GRANITIC_ARMOR, 5);
        Assert.Equal(10, hd.Sc.Get(ScGraniticArmor)!.Val2);
        var hp = hd.Hp;
        env.Advance(60_000);
        Assert.False(hd.Sc.Has(ScGraniticArmor));
        Assert.Equal(hp - hd.MaxHp * 30 / 100, hd.Hp); // max_hp * 6 * lv / 100 (status.cpp:13530-13536)
    }

    [Fact]
    public void Summon_legion_calls_hornets_up_to_the_level_count()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Sera);
        env.Cast(hd, hd, MH_SUMMON_LEGION, 1);
        var legion = env.Run(() => env.Map.Units.OfType<Mob>().Where(m => m.MasterId == hd.Id).ToList());
        Assert.Equal(3, legion.Count);
        Assert.All(legion, m => Assert.Equal(2158, m.Data.Id)); // MOBID_S_HORNET
        Assert.All(legion, m => Assert.Equal(MobAiType.Legion, m.SpecialAi));
        env.Cast(hd, hd, MH_SUMMON_LEGION, 1); // max qty already spawned
        Assert.Equal(3, env.Run(() => env.Map.Units.OfType<Mob>().Count(m => m.MasterId == hd.Id)));
        env.Advance(21_000); // skill_get_time
        Assert.DoesNotContain(env.Run(() => env.Map.Units.OfType<Mob>().ToList()), m => m.MasterId == hd.Id);
    }

    [Fact]
    public void Light_of_regene_needs_a_cordial_homunculus()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Eira);
        hd.Intimacy = 75_000;
        Assert.True(env.Run(() => HomunSkills.IsNotOk(env.Map, hd, p, MH_LIGHT_OF_REGENE, 1)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == MH_LIGHT_OF_REGENE && a.Cause == 80);
        hd.Intimacy = 75_100;
        Assert.False(env.Run(() => HomunSkills.IsNotOk(env.Map, hd, p, MH_LIGHT_OF_REGENE, 1)));
        env.Cast(hd, hd, MH_LIGHT_OF_REGENE, 3);
        Assert.Equal(60, p.Sc.Get(ScLightOfRegene)!.Val2);
        Assert.Equal(60, hd.Sc.Get(ScLightOfRegene)!.Val2); // status_change_start sets val2 = 20 * lv over the level
    }

    [Fact]
    public void Standing_resurrection_uses_a_token_first_then_light_of_regene()
    {
        // pc_revive_item (pc.cpp:10170-10200): a Token of Siegfried (IG_TOKEN_OF_SIEGFRIED, item_group_db.yml:30055-30069)
        // gives 100 % HP and SP and is used up; without one SC_LIGHT_OF_REGENE gives val2 % HP, 0 SP and ends.
        // Both show ALL_RESURRECTION level 4. SC_HELLPOWER and a living player refuse.
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Eira);
        Assert.False(env.Run(() => Revive(env.Map, p))); // not dead
        void Die() { env.Run(() => Combat.StatusDamage(env.Map, null, p, p.Character.Hp + 10, 0)); Assert.True(p.IsDead); }

        hd.Intimacy = 75_100;
        env.Cast(hd, hd, MH_LIGHT_OF_REGENE, 3); // val2 60 (pc_dead vaporizes a homunculus above homunculus_auto_vapor % HP, pc.cpp:9849-9850, so cast first)
        var hell = env.Data.StatusChanges.IdOf("SC_HELLPOWER");
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, hell, 10000, 1, 60_000));
        Assert.True(p.Sc.Has(hell));
        Die();
        Assert.True(p.Sc.Has(ScLightOfRegene)); // NoRemoveOnDead (db/re/status.yml)
        Assert.False(env.Run(() => Revive(env.Map, p))); // SC_HELLPOWER
        env.Run(() => StatusChange.End(env.Map, p, hell));

        p.Inventory.Add(new RoServer.Core.Items.InventoryItem { Index = 5, NameId = 7621, Amount = 2 }); // Token_Of_Siegfried
        Assert.True(env.Run(() => Revive(env.Map, p)));
        Assert.False(p.IsDead);
        Assert.Equal(p.Character.MaxHp, p.Character.Hp);
        Assert.Equal(p.Character.MaxSp, p.Character.Sp);
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == 7621).Amount);
        Assert.Contains(client.Of<ZcDeleteItemFromBody>(), d => d.Index == 7 && d.Count == 1 && d.DeleteType == 1);
        Assert.True(p.Sc.Has(ScLightOfRegene)); // the token went first

        p.Inventory.Clear();
        Die();
        var sp0 = p.Character.Sp;
        Assert.True(env.Run(() => Revive(env.Map, p)));
        Assert.Equal((int)((long)p.Character.MaxHp * 60 / 100), p.Character.Hp);
        Assert.Equal(sp0, p.Character.Sp); // sp 0 %: nothing restored
        Assert.False(p.Sc.Has(ScLightOfRegene));
        Die();
        Assert.False(env.Run(() => Revive(env.Map, p))); // no token, no Light of Regene
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.ALL_RESURRECTION && u.Level == 4);
    }
    private sealed class MidRandom : IBattleRandom { public int Next(int n) => n / 2; } // no lucky dodge, a hit

    [Fact]
    public void Overed_boost_halves_a_players_hard_def()
    {
        // battle_calc_defense_reduction (battle.cpp:4776-4777): def1 = def1 * val4 / 100 on a BL_PC target, val4 = 50
        // (status.cpp SC_OVERED_BOOST). The homunculus keeps its own DEF rule (status_calc_def, HomDef).
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Eira);
        var md = env.AddMob("ORK_WARRIOR", 21, 20);
        p.Status.Def = 400;
        p.Status.Flee = 1;
        long Hit() => WeaponAttack.Calc(Combat.Side(md), Combat.Side(p), env.Data, new MidRandom()).Damage1;
        var full = Hit();
        p.Status.Def = 200;
        var half = Hit();
        Assert.True(half > full, $"{full} {half}");
        p.Status.Def = 400;
        env.Run(() => StatusChange.ScStart1(env.Map, hd, p, ScOveredBoost, 100, 5, 60_000));
        Assert.Equal(50, p.Sc.Get(ScOveredBoost)!.Val4);
        p.Status.Def = 400;
        p.Status.Flee = 1; // Overed Boost's FLEE (status_calc_flee) would make the hit miss
        Assert.Equal(half, Hit());
    }
    [Fact]
    public void Magma_flow_strikes_back_inside_the_damage_calculation()
    {
        // battle_calc_damage (battle.cpp:1904-1905): rnd()%100 <= val2 (3 * lv) calls skill_castend_damage_id(bl, src,
        // MH_MAGMA_FLOW, ...) on the spot, so the splash (homunculus_magmaflow.cpp castendDamageId) is out before the
        // calculation returns, not on a later timer.
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Eira);
        var mobs = Enumerable.Range(0, 6).Select(i => env.AddMob("PORING", 20 + i % 3 - 1, 22 + i / 3)).ToList();
        env.Run(() => StatusChange.ScStart1(env.Map, hd, hd, ScMagmaFlow, 100, 10, 60_000));
        var seen = false;
        env.Run(() =>
        {
            for (var k = 0; k < 10 && !seen; k++)
            {
                HomunSSkills.TargetDamage(hd, mobs[0], 100, new ZeroRandom()); // 0 <= 30: the counter strike runs
                seen = client.Of<ZcNotifySkill>().Any(n => n.SkillId == MH_MAGMA_FLOW);
            }
        });
        Assert.True(seen);
    }

    private sealed class ZeroRandom : IBattleRandom { public int Next(int n) => 0; }
}
