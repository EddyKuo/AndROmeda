// The transcendent 2nd job wrap-up of 2026-12-16 (docs/4-status/42-coverage/423-server-skills-coverage.md 〈轉生二轉收尾（2026-12-16）〉).
// Expected behaviour from rathena (commit 1c33058), cited per test.
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class TransSecondWrapUpTests
{
    // clif_getareachar BL_SKILL (clif.cpp:5588-5590), clif_insight / clif_outsight (clif.cpp:5633-5635, 5649-5650,
    // 5677-5679): a player who appears or walks into view later is sent the skill units around, and loses them again
    // with ZC_SKILL_DISAPPEAR when walking away.
    [Fact]
    public void SkillUnitsAreSentToPlayersWhoComeIntoView()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(5, 5, out _, job: 2, baseLv: 99);
        env.Run(() => SkillUnits.Place(env.Map, caster, SkillIds.MG_SAFETYWALL, 10, 5, 6, env.Clock.NowMs));

        var late = env.AddPlayer(7, 7, out var lateClient, job: 1, baseLv: 99); // appears next to it: clif_getareachar
        var entry = Assert.Single(lateClient.Of<ZcSkillEntry>());
        Assert.Equal(1, entry.IsVisible);
        Assert.Equal((short)5, entry.X);

        var walker = env.AddPlayer(38, 38, out var walkerClient, job: 1, baseLv: 99);
        Assert.Empty(walkerClient.Of<ZcSkillEntry>());
        env.Run(() => env.Map.MoveBlock(walker, 19, 19)); // 14 cells from (5,6): comes into view
        Assert.Single(walkerClient.Of<ZcSkillEntry>());
        walkerClient.Clear();
        env.Run(() => env.Map.MoveBlock(walker, 18, 18)); // still in view: nothing new
        Assert.Empty(walkerClient.Of<ZcSkillEntry>());
        env.Run(() => env.Map.MoveBlock(walker, 30, 30)); // out of view
        Assert.Single(walkerClient.Of<ZcSkillDisappear>());
        _ = late;
    }

    // skill_getareachar_skillunit_visibilty_single (skill.cpp:11666-11681): a hidden trap seen later by someone outside the
    // master's party is UNT_DUMMYSKILL with the visible byte 0 (clif.cpp:5449-5450, 5497).
    [Fact]
    public void HiddenTrapsStayHiddenForLaterViewers()
    {
        var env = new SkillEnv();
        var hunter = env.AddPlayer(10, 10, out _, job: 11, baseLv: 99);
        hunter.Character.PartyId = 42;
        env.Run(() => SkillUnits.Place(env.Map, hunter, SkillIds.HT_LANDMINE, 5, 12, 10, env.Clock.NowMs));
        var stranger = env.AddPlayer(38, 38, out var strangerClient, job: 1, baseLv: 99);
        var mate = env.AddPlayer(38, 37, out var mateClient, job: 1, baseLv: 99);
        mate.Character.PartyId = 42;
        env.Run(() => env.Map.MoveBlock(stranger, 20, 20));
        env.Run(() => env.Map.MoveBlock(mate, 20, 19));
        var seen = Assert.Single(strangerClient.Of<ZcSkillEntry>());
        Assert.Equal(SkillUnits.UntDummySkill, seen.Job);
        Assert.Equal(0, seen.IsVisible);
        var real = Assert.Single(mateClient.Of<ZcSkillEntry>());
        Assert.NotEqual(SkillUnits.UntDummySkill, real.Job);
        Assert.Equal(1, real.IsVisible);
    }

    // battle.cpp:4141-4176: a non-player's Sharp Shooting drops BDMG_CRIT before battle_calc_base_damage, so the damage is
    // a normal roll between ATK and ATK2 (a critical base would be ATK2 x 1.4 every time).
    [Fact]
    public void ANonPlayerSharpShootingIsNotACriticalBase()
    {
        var env = new SkillEnv();
        var archer = env.AddMob("ORC_ARCHER", 10, 10);
        var target = env.AddMob("PORING", 12, 10);
        archer.Status.Cri = 10000; // every hit critical
        var totals = new HashSet<long>();
        var crits = 0;
        for (var seed = 1; seed <= 40; seed++)
        {
            var d = env.Run(() => WeaponAttack.Calc(Combat.Side(archer), Combat.Side(target), env.Data,
                new MapBattleRandom(new SeededRandom(seed)), SniperSkills.SN_SHARPSHOOTING, 5));
            if (d.Type != DamageType.Critical) continue; // the critical type stays (is_attack_critical), only the base changes
            crits++;
            totals.Add(d.Total);
        }
        Assert.True(crits > 1);
        Assert.True(totals.Count > 1, string.Join(",", totals));
    }

    // battle_get_atkpercent (battle.cpp:4355-4358): a player's skill that does not stack masteries (AM_ACIDTERROR, PA_SHIELDCHAIN
    // and the others of battle_skill_stacks_masteries_vvs, 3393-3420) ignores the ATK percent statuses; other skills and
    // monsters keep them. SC_SKE adds 300 (4378-4379).
    [Fact]
    public void AtkPercentSkipsAPlayersNonMasterySkills()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 18, baseLv: 99);
        var mob = env.AddMob("PORING", 11, 10);
        long Hit(int skillId) => env.Run(() => WeaponAttack.Calc(Combat.Side(p), Combat.Side(mob), env.Data,
            new MapBattleRandom(new SeededRandom(1)), skillId, 5).Total);
        var acid = Hit(SkillIds.AM_ACIDTERROR);
        var bash = Hit(SkillIds.SM_BASH);
        Lord(env, p, LordKnightSc.Concentration, val2: 15);
        Assert.Equal(acid, Hit(SkillIds.AM_ACIDTERROR));
        Assert.True(Hit(SkillIds.SM_BASH) > bash);

        var ske = env.AddMob("PORING", 12, 10);
        var plain = StatusChangeCalc.AtkPercent(ske.Sc);
        env.Run(() => StatusChange.Start(env.Map, ske, ske, TaekwonSc.Ske, 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid));
        Assert.Equal(plain + 300, StatusChangeCalc.AtkPercent(ske.Sc));
    }

    private static void Lord(SkillEnv env, Unit u, int type, int val2) =>
        env.Run(() => StatusChange.Start(env.Map, u, u, type, 10000, 5, val2, 0, 0, 60_000, ScStart.NoAvoid));

    // skill_produce_mix (skill.cpp:13265-13270): produce_item_name_input 0x10 names Create Deadly Poison's bottle, 0x8 Holy
    // Water and Ancilla; the default 0x03 names neither.
    [Fact]
    public void ProduceItemNameInputCoversDeadlyPoisonAndAncilla()
    {
        Assert.Equal(0, ProduceMix.NameFlag(AssassinCrossSkills.ASC_CDP, 0x03));
        Assert.Equal(0x10, ProduceMix.NameFlag(AssassinCrossSkills.ASC_CDP, 0x10));
        Assert.Equal(0x8, ProduceMix.NameFlag(ArchBishopSkills.AB_ANCILLA, 0x8));
        Assert.Equal(0x2, ProduceMix.NameFlag(SkillIds.AM_PHARMACY, 0x03));
    }

    // status.cpp:10723-10726: SC_DELUGE starting on someone in Blinding Mist (SC_FOGWALL) ends their blindness.
    // mob.cpp:1943-1946: a webbed monster counts as held in place for the rude-attacked check.
    [Fact]
    public void DelugeCuresFogBlindAndWebsHoldMonsters()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        void Start(int type) => env.Run(() => StatusChange.Start(env.Map, mob, mob, type, 10000, 1, 0, 0, 0, 60_000, ScStart.NoAvoid));
        Start(Sc.Blind);
        Start(SageSc.Deluge);
        Assert.True(mob.Sc.Has(Sc.Blind)); // no fog: stays
        env.Run(() => StatusChange.End(env.Map, mob, SageSc.Deluge));
        Start(ProfessorSc.FogWall);
        Start(SageSc.Deluge);
        Assert.False(mob.Sc.Has(Sc.Blind));

        Assert.False(MobAi.HeldInPlace(mob));
        Start(ProfessorSc.SpiderWeb);
        Assert.True(MobAi.HeldInPlace(mob));
    }

    // status.cpp:11069-11070, 13158-13162, 13654-13655, 14044-14048: the SC_DANCING of Sheltering Bliss shows EFST_MOON and
    // sets OPT3_MOONLIT; both go away when it ends. Other dances get neither.
    [Fact]
    public void ShelteringBlissShowsTheMoon()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 19, baseLv: 99);
        env.Run(() => StatusChange.Start(env.Map, p, p, ClownSc.Dancing, 10000, ClownSkills.CG_MOONLIT, 0, 5, SkillFlag.BctSelf, 60_000, ScStart.NoAvoid));
        Assert.Contains(client.Of<ZcMsgStateChange3>(), m => m.Index == Efst.Moon);
        Assert.Equal(0x200, p.Sc.Opt3 & 0x200);
        client.Clear();
        env.Run(() => StatusChange.End(env.Map, p, ClownSc.Dancing));
        Assert.Contains(client.Of<ZcMsgStateChange>(), m => m.Index == Efst.Moon && m.State == 0);
        Assert.Equal(0, p.Sc.Opt3 & 0x200);

        env.Run(() => StatusChange.Start(env.Map, p, p, ClownSc.Dancing, 10000, ClownSkills.CG_HERMODE, 0, 5, SkillFlag.BctSelf, 60_000, ScStart.NoAvoid));
        Assert.Equal(0, p.Sc.Opt3 & 0x200);
    }

    // mob.cpp:3357-3370: the player with loot priority who knows BS_FINDINGORE adds one IG_ORE drop (GROUP_ALGORITHM_DROP);
    // without the skill nothing is added.
    [Fact]
    public void OreDiscoveryAddsAnOreDrop()
    {
        var env = new SkillEnv();
        env.Map.Random = new RoServer.Core.Tests.ItemUi.LowRandom(); // the first entry, and its rate roll passes
        var smith = env.AddPlayer(10, 10, out _, job: 10, baseLv: 99);
        var poring = env.Data.Mobs.Get(1002)!;
        var drops = new List<(RoServer.Core.Items.InventoryItem Item, RoServer.Core.Data.MobData? Mob)>();
        env.Run(() => RoServer.Core.Items.MobRewards.OreDiscovery(env.Map, env.Data, smith, poring, drops));
        Assert.Empty(drops);
        env.Run(() => smith.SkillState.Temporary[SkillIds.BS_FINDINGORE] = 1); // known (SKILL_FLAG_TEMPORARY is enough for pc_checkskill)
        Assert.Equal(1, SkillTree.Check(smith, SkillIds.BS_FINDINGORE));
        env.Run(() => RoServer.Core.Items.MobRewards.OreDiscovery(env.Map, env.Data, smith, poring, drops));
        Assert.Equal(1002, Assert.Single(drops).Item.NameId); // Iron_Ore, index 0 of ORE
    }

    // skill.cpp:9534-9539: too few arrows for the skill sends msg 381 in red to the player, not the arrow fail.
    [Fact]
    public void TooFewArrowsSaysHowManyTheSkillNeeds()
    {
        var env = new SkillEnv();
        env.Map.Data = WithMessages(env.Data);
        var ranger = env.AddPlayer(10, 10, out var client, job: 4012, baseLv: 99);
        var bow = env.Data.Items.Get("Bow")!;
        var arrow = env.Data.Items.Get("Arrow")!;
        ranger.Inventory.Add(new RoServer.Core.Items.InventoryItem { Index = 50, NameId = bow.Id, Amount = 1, Identify = true, Equip = (uint)RoServer.Core.Data.EquipPos.HandR });
        ranger.Inventory.Add(new RoServer.Core.Items.InventoryItem { Index = 51, NameId = arrow.Id, Amount = 2, Identify = true, Equip = (uint)RoServer.Core.Data.EquipPos.Ammo });
        env.Run(() => StatusNotify.Recalc(ranger, env.Data));
        client.Clear();
        var storm = env.Data.Skills.Get(RangerSkills.RA_ARROWSTORM)!;
        Assert.False(env.Run(() => Ammo.CheckSkill(env.Map, ranger, storm, 1)));
        var msg = Assert.Single(client.Of<ZcNpcChat>());
        Assert.Equal("Skill Failed. [Arrow Storm] requires 5x Arrow.", System.Text.Encoding.Latin1.GetString(msg.Message).TrimEnd('\0'));
        Assert.Equal(0x0000FFu, msg.Color); // COLOR_RED as BGR
        Assert.Empty(client.Of<ZcActionFailure>());
    }

    // skill_isCopyable (skill.cpp:794-796): status.skill[idx].id is set for every skill of the tree whose requirements are
    // met (pc_calc_skilltree), learned or not, so Plagiarism cannot copy a skill the Rogue could learn now.
    [Fact]
    public void PlagiarismSkipsASkillTheRogueCanAlreadyLearn()
    {
        var env = new SkillEnv();
        var rogue = env.AddPlayer(10, 10, out _, job: 17, baseLv: 99);
        // the Novice and Thief points spent, so pc_calc_skilltree_normalize_job keeps the Rogue tree
        rogue.Skills[SkillIds.NV_BASIC] = 9;
        foreach (var t in new[] { SkillIds.TF_DOUBLE, SkillIds.TF_MISS, SkillIds.TF_STEAL, SkillIds.TF_HIDING, SkillIds.TF_POISON }) rogue.Skills[t] = 10;
        env.Learn(rogue, SkillIds.AC_VULTURE, 9);
        env.Run(() => rogue.SkillState.Temporary[SkillIds.RG_PLAGIARISM] = 10);
        Assert.Equal(1, RogueSkills.IsCopyable(rogue, env.Data, SkillIds.AC_DOUBLE)); // AC_DOUBLE needs AC_VULTURE 10
        env.Learn(rogue, SkillIds.AC_VULTURE, 10);
        env.Run(() => rogue.SkillState.Temporary[SkillIds.RG_PLAGIARISM] = 10);
        Assert.Contains(SkillIds.AC_DOUBLE, rogue.SkillState.Tree);
        Assert.Equal(0, RogueSkills.IsCopyable(rogue, env.Data, SkillIds.AC_DOUBLE)); // in the tree at level 0
    }

    private static RoServer.Core.World.GameData WithMessages(RoServer.Core.World.GameData d) => new()
    {
        Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix,
        SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, Skills = d.Skills,
        SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra, MagicMushroom = d.MagicMushroom,
        Spellbook = d.Spellbook, ItemGroups = d.ItemGroups, CreateArrow = d.CreateArrow,
        Messages = RoServer.Core.Data.MsgTable.Load(TestData.Paths),
    };
}
