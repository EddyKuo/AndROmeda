// Homunculus skills (Core/Units/HomunSkillTree.cs, Core/Skills/HomunSkills.cs). Expected behaviour from rathena
// (commit 1c33058): homunculus.cpp hom_calc_skilltree_sub 319-355 / hom_skillup 448-477, clif.cpp
// clif_homskillinfoblock 1969-2004 and clif_parse_UseSkillToId_homun 12761-12787, skill.cpp
// skill_check_condition_mercenary 3552-3655, skills/homunculus/*.cpp; the trees from db/re/homunculus_db.yml (Lif:
// HLIF_AVOID needs HLIF_HEAL 3, HLIF_CHANGE needs intimacy 910 and the evolution; Eira: MH_ERASER_CUTTER at level 106)
// and the costs from db/re/skill_db.yml (HLIF_HEAL: 13 SP at level 1 and one Red_Slim_Potion, 20 s cooldown).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Companions;

public sealed class HomunSkillTests
{
    private const int Lif = 6001, Amistr = 6002, Filir = 6003, Vanilmirth = 6004, LifH = 6009, Eira = 6048;
    private const int HLIF_HEAL = 8001, HLIF_AVOID = 8002, HLIF_BRAIN = 8003, HLIF_CHANGE = 8004, HAMI_CASTLE = 8005,
        HFLI_MOON = 8009, HVAN_CAPRICE = 8013;
    private const int RedSlimPotion = 545;

    private static readonly Lazy<HomunculusDb> Homs = new(() => HomunculusDb.Load(TestData.Paths, TestData.Items, SkillData_.Skills));

    private sealed class Env
    {
        private int _nextId = 150_000_000;
        private static int _nextAid = 2_700_000;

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
                CharId = aid - 2_000_000, AccountId = aid, Name = "H" + aid, Class = 18, BaseLevel = 50, JobLevel = 1,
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

        public Homunculus Homun(Player p, int cls) =>
            Run(() => HomunculusPort.Create(Map, p, cls, Data, _nextId++)) ?? throw new InvalidOperationException("no homunculus");

        public Mob AddMob(string aegis, int x, int y)
        {
            var data = Data.Mobs.Get(aegis) ?? throw new ArgumentException(aegis);
            var md = new Mob(_nextId++, data, null, data.Name, -1, x, y);
            Assert.Equal(0, Run(() => Spawner.Spawn(Map, md)));
            return md;
        }

        public void Recalc(Homunculus hd) => Run(() => HomunculusPort.Calc(hd, Data.Battle, first: false));

        /// <summary>Enough SP for any of the basic skills (Amistr starts with 10, Vanilmirth with 11).</summary>
        public void FillSp(Homunculus hd)
        {
            hd.BaseMaxSp = 200;
            Recalc(hd);
            hd.SetVitals(hd.Hp, 200);
        }
    }

    [Fact]
    public void The_database_reads_the_skill_trees()
    {
        var lif = Homs.Value.Search(Lif)!;
        Assert.Equal([HLIF_HEAL, HLIF_AVOID, HLIF_BRAIN, HLIF_CHANGE], lif.SkillTree.Select(e => e.Id));
        Assert.Equal(5, lif.SkillTree[0].Max);
        Assert.Equal(3, lif.SkillTree[1].Need[HLIF_HEAL]);
        Assert.Equal(91000, lif.SkillTree[3].Intimacy);
        Assert.True(lif.SkillTree[3].Evolution);
        var eraser = SkillData_.Skills.IdOf("MH_ERASER_CUTTER");
        Assert.Equal(106, Homs.Value.Search(Eira)!.SkillTree.Single(e => e.Id == eraser).NeedLevel);
    }

    [Fact]
    public void The_tree_unlocks_by_needed_skills_intimacy_evolution_and_level()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Lif);
        Assert.Equal(0, hd.Skills[HLIF_HEAL]); // known at level 0, no requirement
        Assert.False(hd.Skills.ContainsKey(HLIF_AVOID));

        hd.Skills[HLIF_HEAL] = 3;
        env.Recalc(hd);
        Assert.True(hd.Skills.ContainsKey(HLIF_AVOID));
        Assert.False(hd.Skills.ContainsKey(HLIF_BRAIN)); // needs HLIF_HEAL 5

        hd.Intimacy = 95000; // intimacy is enough, but Lif is not evolved
        env.Recalc(hd);
        Assert.False(hd.Skills.ContainsKey(HLIF_CHANGE));
        hd.Class = LifH;
        hd.Intimacy = 90000; // evolved, intimacy below 910
        env.Recalc(hd);
        Assert.False(hd.Skills.ContainsKey(HLIF_CHANGE));
        hd.Intimacy = 91000;
        env.Recalc(hd);
        Assert.True(hd.Skills.ContainsKey(HLIF_CHANGE));

        // Eira (mutated from Lif_H): the previous form's tree plus its own skills from their level
        var eraser = env.Data.Skills.IdOf("MH_ERASER_CUTTER");
        var p2 = env.AddPlayer(10, 10, out _);
        var eira = env.Homun(p2, Eira);
        eira.PrevClass = LifH;
        eira.HomLevel = 105;
        env.Recalc(eira);
        Assert.True(eira.Skills.ContainsKey(HLIF_HEAL));
        Assert.False(eira.Skills.ContainsKey(eraser));
        eira.HomLevel = 106;
        env.Recalc(eira);
        Assert.True(eira.Skills.ContainsKey(eraser));
    }

    [Fact]
    public void Skill_up_spends_a_point_and_is_refused_without_one()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Lif);
        hd.SkillPoints = 0;
        Assert.False(env.Run(() => SkillTree.SkillUp(p, env.Data, HLIF_HEAL)));
        Assert.Equal(0, hd.Skills[HLIF_HEAL]);

        hd.SkillPoints = 1;
        client.Clear();
        Assert.True(env.Run(() => SkillTree.SkillUp(p, env.Data, HLIF_HEAL)));
        Assert.Equal(1, hd.Skills[HLIF_HEAL]);
        Assert.Equal(0, hd.SkillPoints);
        Assert.Equal(0, client.Of<ZcPropertyHomun>().Last().SkillPoints);
        var heal = client.Of<ZcHoskillinfoList>().Last().Skills.Single(s => s.Id == HLIF_HEAL);
        Assert.Equal(1, heal.Level);
        Assert.False(env.Run(() => SkillTree.SkillUp(p, env.Data, HLIF_AVOID))); // not unlocked yet

        // a skill at its tree maximum cannot go up
        hd.SkillPoints = 1;
        hd.Skills[HLIF_HEAL] = 5;
        Assert.False(env.Run(() => SkillTree.SkillUp(p, env.Data, HLIF_HEAL)));
        Assert.Equal(1, hd.SkillPoints);
    }

    [Fact]
    public void The_skill_list_carries_the_known_skills()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Lif);
        var list = client.Of<ZcHoskillinfoList>().Last();
        var heal = Assert.Single(list.Skills);
        Assert.Equal(HLIF_HEAL, heal.Id);
        Assert.Equal(0, heal.Level);
        Assert.Equal(0, heal.Sp);
        Assert.Equal(4, heal.Inf); // INF_SELF_SKILL
        Assert.Equal(1, heal.Upgradable);
        Assert.Equal("HLIF_HEAL", System.Text.Encoding.ASCII.GetString(heal.Name).TrimEnd('\0'));

        hd.Skills[HLIF_HEAL] = 5;
        client.Clear();
        env.Recalc(hd);
        list = client.Of<ZcHoskillinfoList>().Last();
        heal = list.Skills.Single(s => s.Id == HLIF_HEAL);
        Assert.Equal(5, heal.Level);
        Assert.Equal(25, heal.Sp);
        Assert.Equal(0, heal.Upgradable); // at MaxLevel 5
        Assert.Equal([HLIF_HEAL, HLIF_AVOID, HLIF_BRAIN], list.Skills.Select(s => (int)s.Id));
        // the encoded packet: 4 header bytes and 37 per skill
        Assert.Equal(4 + 3 * Hoskillinfo.Size, list.Encode().Length);
    }

    [Fact]
    public void Healing_touch_heals_the_master_and_takes_a_potion()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Lif);
        hd.Skills[HLIF_HEAL] = 1;
        p.Character.Hp = 10;
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = RedSlimPotion }, 2)));
        var sp = hd.Sp;
        Assert.True(sp > 13);

        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, HLIF_HEAL, 1, p.Id)));
        Assert.True(p.Character.Hp > 10);
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == RedSlimPotion).Amount);
        Assert.Equal(sp - 13, hd.Sp);
        Assert.Contains(client.Of<ZcSkillPostdelay>(), d => d.SkillId == HLIF_HEAL && d.DelayTm == 20000);

        // cooling down: refused with USESKILL_FAIL_SKILLINTERVAL
        env.Advance(2000);
        client.Clear();
        p.SkillState.ShowDelay = true; // display_skill_fail&2 hides it by default (pc.cpp:2170, clif.cpp:6013)
        env.Run(() => UnitSkill.RequestId(env.Map, p, HLIF_HEAL, 1, p.Id));
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == HLIF_HEAL && f.Cause == (byte)SkillFail.SkillInterval);
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == RedSlimPotion).Amount);

        // after the cooldown, without a potion: no heal, no SP spent
        env.Advance(20000);
        env.Run(() => InventoryOps.Delete(p, env.Data, p.Inventory.Single(i => i.NameId == RedSlimPotion).Index, 1));
        p.Character.Hp = 10;
        sp = hd.Sp;
        env.Run(() => UnitSkill.RequestId(env.Map, p, HLIF_HEAL, 1, p.Id));
        Assert.Equal(10, p.Character.Hp);
        Assert.Equal(sp, hd.Sp);
    }

    [Fact]
    public void Castling_swaps_the_homunculus_and_the_master_and_takes_the_monster()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Amistr);
        hd.Skills[HAMI_CASTLE] = 5; // 100 %
        env.FillSp(hd);
        var mob = env.AddMob("PORING", 24, 20);
        env.Run(() => Combat.SetTarget(env.Map, mob, p.Id));
        var (hx, hy) = (hd.X, hd.Y);
        Assert.NotEqual((20, 20), (hx, hy));

        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, HAMI_CASTLE, 5, hd.Id)));
        Assert.Equal((20, 20), (hd.X, hd.Y));
        Assert.Equal((hx, hy), (p.X, p.Y));
        Assert.Equal(hd.Id, mob.Target);
        Assert.Equal(hd.Id, mob.TargetId);
    }

    [Fact]
    public void Moonlight_hits_the_target()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Filir);
        hd.Skills[HFLI_MOON] = 1;
        env.FillSp(hd);
        var mob = env.AddMob("PORING", 22, 22);
        var before = mob.Hp;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, HFLI_MOON, 1, mob.Id)));
        var hit = Assert.Single(client.Of<ZcNotifySkill>(), n => n.SkillId == HFLI_MOON);
        Assert.Equal((uint)hd.Id, hit.Aid);
        Assert.Equal(196, hd.Sp); // 4 SP at level 1
        env.Advance(1000); // the damage lands after the delay
        Assert.True(mob.Hp < before || mob.IsDead || hit.Damage == 0); // a weapon skill may miss
        Assert.Contains(client.Of<ZcSkillPostdelay>(), d => d.SkillId == HFLI_MOON && d.DelayTm == 2000);
    }

    [Fact]
    public void Caprice_casts_a_bolt_of_the_same_level()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Vanilmirth);
        hd.Skills[HVAN_CAPRICE] = 2;
        env.FillSp(hd);
        var mob = env.AddMob("PORING", 23, 20);
        var before = mob.Hp;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, HVAN_CAPRICE, 2, mob.Id)));
        env.Advance(3000); // the bolt has a cast time
        var hit = client.Of<ZcNotifySkill>().Single(n => n.Aid == (uint)hd.Id);
        Assert.Contains(hit.SkillId, new ushort[] { SkillIds.MG_COLDBOLT, SkillIds.MG_FIREBOLT, SkillIds.MG_LIGHTNINGBOLT, SkillIds.WZ_EARTHSPIKE });
        Assert.Equal(2, hit.Level);
        Assert.Equal(200 - 24, hd.Sp);
        env.Advance(1000);
        Assert.True(mob.Hp < before || mob.IsDead);
    }

    [Fact]
    public void A_resting_homunculus_cannot_use_or_raise_skills()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Vanilmirth);
        hd.Skills[HVAN_CAPRICE] = 1;
        hd.SkillPoints = 1;
        var mob = env.AddMob("PORING", 23, 20);
        Assert.True(env.Run(() => HomunculusPort.Vaporize(env.Map, p, HomState.Rest, env.Data)));
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, HVAN_CAPRICE, 1, mob.Id)));
        Assert.False(env.Run(() => SkillTree.SkillUp(p, env.Data, HVAN_CAPRICE)));
        Assert.Equal(1, hd.SkillPoints);
        Assert.Equal(mob.MaxHp, mob.Hp);
    }

    // skill_isNotOk_hom uses the master's skill_isNotOk (rathena skill.cpp:1086-1088): a master on the rental mount
    // (SC_ALL_RIDING, skill.cpp:865-866) gets no homunculus skill either (R7 mount fix)
    [Fact]
    public void A_master_on_the_rental_mount_gets_no_homunculus_skill()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Filir);
        hd.Skills[HFLI_MOON] = 1;
        env.FillSp(hd);
        var mob = env.AddMob("PORING", 22, 22);
        env.Run(() => RoServer.Core.Status.StatusChange.Start(env.Map, p, p, RoServer.Core.Status.Sc.AllRiding, 10000, 1, 0, 0, 0,
            RoServer.Core.Status.StatusChange.Infinite));
        var sp = hd.Sp;
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, HFLI_MOON, 1, mob.Id)));
        Assert.Equal(sp, hd.Sp);
        env.Advance(1000);
        Assert.Equal(mob.MaxHp, mob.Hp);
    }

    [Fact]
    public void A_homunculus_skill_the_homunculus_does_not_know_is_refused()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Lif); // HLIF_HEAL at level 0
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, HLIF_HEAL, 1, p.Id)));
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, HFLI_MOON, 1, hd.Id)));
    }

    // ---- HomunBasicSkills.cs (skills/homunculus/homunculus_avoid.cpp, ..., status.cpp:11672-11732) ----

    [Fact]
    public void Avoid_and_defence_buff_the_master_and_the_homunculus()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Lif);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, hd, p, HLIF_AVOID, 2, env.Clock.NowMs, 0));
        Assert.Equal(20, p.Sc.Get(HomunBasicSkills.ScAvoid)!.Val2); // 10 * lv for the master
        Assert.Equal(80, hd.Sc.Get(HomunBasicSkills.ScAvoid)!.Val2); // 40 * lv for the homunculus
        Assert.Equal(120, Status.StatusChangeCalc.Speed(p.Sc, 150)); // status.cpp:8163-8164
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == HLIF_AVOID && u.TargetAid == (uint)hd.Id);

        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, hd, p, HomunSkillTree.HAMI_DEFENCE, 2, env.Clock.NowMs, 0));
        Assert.Equal(15, p.Sc.Get(HomunBasicSkills.ScDefence)!.Val2); // RENEWAL 5 + 5 * lv
        Assert.True(hd.Sc.Has(HomunBasicSkills.ScDefence));
    }

    [Fact]
    public void Bloodlust_and_fleet_raise_the_attack_and_change_ends_with_10_hp()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Amistr);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, hd, hd, HomunSkillTree.HAMI_BLOODLUST, 3, env.Clock.NowMs, 0));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, hd, hd, HomunSkillTree.HFLI_FLEET, 2, env.Clock.NowMs, 0));
        var bl = hd.Sc.Get(HomunBasicSkills.ScBloodlust)!;
        Assert.Equal((50, 27, 20), (bl.Val2, bl.Val3, bl.Val4));
        Assert.Equal(100 + 50 + 15, Status.StatusChangeCalc.AtkPercent(hd.Sc)); // battle.cpp:4380-4383
        Assert.Equal(5, Status.StatusChangeCalc.AspdFixed(hd.Sc)); // status.cpp:8253-8254

        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, hd, hd, HLIF_CHANGE, 1, env.Clock.NowMs, 0));
        var ch = hd.Sc.Get(HomunBasicSkills.ScChange)!;
        Assert.Equal((30, 20), (ch.Val2, ch.Val3));
        env.Advance(60_000);
        Assert.False(hd.Sc.Has(HomunBasicSkills.ScChange));
        Assert.Equal(10, hd.Hp); // status.cpp:13773-13778
    }

    [Fact]
    public void Sbr44_hits_for_the_intimacy_and_drops_it()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Filir);
        hd.Intimacy = 50_000;
        var mob = env.AddMob("PORING", 22, 20);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, hd, mob, HomunSkillTree.HFLI_SBR44, 1, env.Clock.NowMs, 0));
        var hit = client.Of<ZcNotifySkill>().Single(n => n.SkillId == HomunSkillTree.HFLI_SBR44);
        if (hit.Damage > 0)
        {
            Assert.True(hit.Damage >= 1000); // the 50000 intimacy as the base, against a Poring's few HP
            // skill_counter_additional_effect runs when the delayed damage lands, not at the cast (homunculus_sbr44.cpp)
            Assert.Equal(50_000, hd.Intimacy);
            env.Advance(2_000);
            Assert.Equal(100, hd.Intimacy); // HOMGRADE_HATE_WITH_PASSION
            Assert.Contains(client.Of<ZcChangestateMer>(), c => c.State == HomunculusPort.StateIntimate && c.Data == 1);
        }
        else Assert.Equal(50_000, hd.Intimacy);
    }

    [Fact]
    public void Bio_explosion_hits_around_and_kills_the_homunculus_later()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out _);
        var hd = env.Homun(p, Vanilmirth);
        hd.Intimacy = 50_000;
        var mob = env.AddMob("PORING", 22, 20);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, hd, hd, HomunSkillTree.HVAN_EXPLOSION, 1, env.Clock.NowMs, 0));
        Assert.Equal(100, hd.Intimacy);
        env.Advance(1000); // the hit lands after the homunculus's attack motion
        Assert.True(mob.IsDead || mob.Hp < mob.MaxHp); // MaxHp * (50 + 50 * lv) % (battle.cpp:6535-6536)
        Assert.False(hd.IsDead);
        env.Advance(600); // Duration1: 1500 after the cast
        Assert.True(hd.IsDead);
    }

    [Fact]
    public void Benediction_of_chaos_heals_with_the_heal_packet_first()
    {
        var env = new Env();
        var p = env.AddPlayer(20, 20, out var client);
        var hd = env.Homun(p, Vanilmirth);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, hd, hd, HomunSkillTree.HVAN_CHAOTIC, 1, env.Clock.NowMs, 0));
        var uses = client.Of<ZcUseSkill>().Where(u => u.SrcAid == (uint)hd.Id).ToList();
        Assert.Equal(SkillIds.AL_HEAL, uses[0].SkillId);
        Assert.Equal(HomunSkillTree.HVAN_CHAOTIC, uses[1].SkillId);
        Assert.Equal(1, uses[1].Level);
        Assert.Contains(uses[1].TargetAid, new[] { (uint)hd.Id, (uint)p.Id }); // no enemy targets the master
    }

    private sealed class FixedRandom(bool high) : IBattleRandom
    {
        public int Next(int n) => n <= 0 ? 0 : high ? n - 1 : 0;
    }

    // Live (batch 21, Healing Touch 5 twice): rathena healed 377 and 385, ro_server 396 both times. skill_calc_heal adds
    // min + rnd() % (max - min) from status_base_matk_min / _max (skill.cpp, status.cpp:2567-2568, 2586-2587), not the
    // homunculus' matk_min that HOMSET_SAME_MATK (hom_setting 0x3D) sets to the max.
    [Fact]
    public void HealingTouchRollsItsMatkPart()
    {
        var env = new Env();
        var p = env.AddPlayer(10, 10, out _);
        var hd = env.Homun(p, Lif);
        hd.HomLevel = 30;
        hd.Int10 = 400;
        hd.Dex10 = 300;
        hd.Luk10 = 200;
        env.Recalc(hd);
        Assert.Equal(hd.Status.MatkMin, hd.Status.MatkMax); // hom_setting 0x20
        var low = MagicAttack.Heal(Combat.Side(hd), Combat.Side(p), env.Data, new FixedRandom(false), HLIF_HEAL, 5, heal: true);
        var high = MagicAttack.Heal(Combat.Side(hd), Combat.Side(p), env.Data, new FixedRandom(true), HLIF_HEAL, 5, heal: true);
        Assert.True(high > low, $"{low} {high}");
    }
}
