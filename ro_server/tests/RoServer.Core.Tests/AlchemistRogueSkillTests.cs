// Alchemist (Skills/AlchemistSkills.cs, ProduceMix.cs), Rogue (Skills/RogueSkills.cs), equipment break / strip
// (Skills/EquipBreak.cs), and the two shared fixes: SkillAttack.CheckTarget's BCT_PARTY and SkillDb's skill_get_lv.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class AlchemistRogueSkillTests
{
    private const int JobRogue = 17, JobAlchemist = 18, JobBlacksmith = 10, JobMage = 2;
    private const int Knife = 1201, CottonShirt = 2301, Guard = 2101, RedPotion = 501, RedHerb = 507, EmptyBottle = 1093,
        MedicineBowl = 7144, Iron = 998, Jellopy = 909, FireBottle = 7135;

    private static Player Job(SkillEnv env, int x, int y, short job, string prefix, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: job, baseLv: 99, dex: 99);
        var first = prefix switch { "RG_" => "TF_", "AM_" or "BS_" => "MC_", _ => prefix };
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith(prefix, StringComparison.Ordinal) || s.Name.StartsWith(first, StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    private static InventoryItem Give(SkillEnv env, Player p, int nameId, int amount = 1)
    {
        var it = new InventoryItem { Index = p.Inventory.Count == 0 ? 0 : p.Inventory.Max(i => i.Index) + 1, NameId = nameId, Amount = amount, Identify = true };
        p.Inventory.Add(it);
        p.Status.Weight += (env.Data.Items.Get(nameId)?.Weight ?? 0) * amount;
        return it;
    }

    private static InventoryItem Wear(SkillEnv env, Player p, int nameId, EquipPos pos)
    {
        var it = Give(env, p, nameId);
        Assert.True(env.Run(() => InventoryOps.Equip(p, env.Data, it.Index, (uint)pos)));
        return it;
    }

    // ---- shared fixes ----------------------------------------------------------------------------------------

    [Fact]
    public void PartyTargetsAreSelfAndPartyMembersOnly()
    {
        var env = new SkillEnv();
        var a = env.AddPlayer(10, 10, out _, job: 4);
        var mate = env.AddPlayer(11, 10, out _, job: 4);
        var stranger = env.AddPlayer(12, 10, out _, job: 4);
        a.Character.PartyId = mate.Character.PartyId = 501;
        var mob = env.AddMob("PORING", 13, 10);
        Assert.True(SkillAttack.CheckTarget(a, a, SkillFlag.BctParty));
        Assert.True(SkillAttack.CheckTarget(a, mate, SkillFlag.BctParty));
        Assert.False(SkillAttack.CheckTarget(a, stranger, SkillFlag.BctParty)); // neutral, not party
        Assert.False(SkillAttack.CheckTarget(a, mob, SkillFlag.BctParty));
        Assert.True(SkillAttack.CheckTarget(a, stranger, SkillFlag.BctNoEnemy)); // BCT_NEUTRAL
        Assert.False(SkillAttack.CheckTarget(a, mob, SkillFlag.BctNoEnemy));
        Assert.True(SkillAttack.CheckTarget(a, mob, SkillFlag.BctEnemy));
        Assert.False(SkillAttack.CheckTarget(a, a, SkillFlag.BctEnemy));
    }

    [Fact]
    public void SingleValuesFillEveryLevelAndLevelsPastTheTableFollowTheTrend()
    {
        var singer = SkillData_.Skills.Get(SkillIds.CG_SPECIALSINGER)!;
        Assert.Equal(1, singer.MaxLevel);
        Assert.Equal(10000, singer.GetTime(5)); // a scalar fills all MAX_SKILL_LEVEL entries
        // skill_get_lv past MAX_SKILL_LEVEL: c + (lv-12)*(b-a)/2 + (lv-13)*(c-b)/2 on a linear table keeps the step
        var arr = Enumerable.Range(1, SkillData.MaxSkillLevel).Select(i => i * 100).ToArray();
        Assert.Equal(1300, SkillData.At(arr, 13));
        Assert.Equal(1300 + 2 * 100 / 2 + 1 * 100 / 2, SkillData.At(arr, 14));
        Assert.Equal(1300 + 3 * 100 / 2 + 2 * 100 / 2, SkillData.At(arr, 15));
    }

    // ---- Alchemist ---------------------------------------------------------------------------------------------

    [Fact]
    public void AcidTerrorRatioAndIgnoresStatusDefense()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, JobAlchemist, "AM_", out _);
        var ratio = 100;
        SkillImpls.Get(SkillIds.AM_ACIDTERROR)!.CalculateSkillRatio(Combat.Side(p), Combat.Side(p), 5, ref ratio, 0);
        Assert.Equal(100 - 100 + 200 * 5 + 100, ratio); // RENEWAL with Potion Research
    }

    [Fact]
    public void BreakingArmorUnequipsItUnlessProtected()
    {
        var env = new SkillEnv();
        var src = Job(env, 10, 10, JobAlchemist, "AM_", out _);
        var t = env.AddPlayer(11, 10, out _, job: 1);
        var shirt = Wear(env, t, CottonShirt, EquipPos.Armor);
        env.Run(() => StatusChange.ScStart1(env.Map, src, t, StripSc.CpArmor, 100, 5, 60_000));
        Assert.Equal(0, env.Run(() => EquipBreak.Break(env.Map, src, t, EquipBreak.EqpArmor, 10000, SkillFlag.BctEnemy)));
        Assert.NotEqual(0u, shirt.Equip);
        env.Run(() => StatusChange.End(env.Map, t, StripSc.CpArmor));
        Assert.Equal(EquipBreak.EqpArmor, env.Run(() => EquipBreak.Break(env.Map, src, t, EquipBreak.EqpArmor, 10000, SkillFlag.BctEnemy)));
        Assert.Equal(1, shirt.Attribute);
        Assert.Equal(0u, shirt.Equip);
    }

    [Fact]
    public void ChemicalProtectionNeedsTheItemWorn()
    {
        var env = new SkillEnv();
        var src = Job(env, 10, 10, JobAlchemist, "AM_", out var client);
        var t = env.AddPlayer(11, 10, out _, job: 1);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, src, t, SkillIds.AM_CP_WEAPON, 5, env.Clock.NowMs, 0));
        Assert.False(t.Sc.Has(StripSc.CpWeapon));
        Assert.True(SkillImpls.Get(SkillIds.AM_CP_WEAPON)!.SkipConsume(src)); // SKILL_NOCONSUME_REQ
        Wear(env, t, Knife, EquipPos.HandR);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, src, t, SkillIds.AM_CP_WEAPON, 5, env.Clock.NowMs, 0));
        Assert.True(t.Sc.Has(StripSc.CpWeapon));
        Assert.False(SkillImpls.Get(SkillIds.AM_CP_WEAPON)!.SkipConsume(src));
    }

    [Fact]
    public void PharmacyListsAndBrewsRedPotions()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, JobAlchemist, "AM_", out var client);
        p.Character.JobLevel = 50;
        p.Character.Luk = 99;
        p.Status = env.Data.Status.Calc(p);
        Give(env, p, MedicineBowl);
        Give(env, p, RedHerb, 3);
        Give(env, p, EmptyBottle, 3);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.AM_PHARMACY, 10, env.Clock.NowMs, 0));
        var list = client.Of<ZcMakableitemlist>().Single();
        Assert.Contains(list.Items, i => i.ItemId == RedPotion);
        Assert.Equal((SkillIds.AM_PHARMACY, 22), (p.SkillState.MenuSkillId, p.SkillState.MenuSkillVal));
        // make_per = 5*50 + 10*300 + 50*20 + 99/2*10 + 99*10 + 99*10 + 2000.. > 10000: always works
        env.Run(() => ProduceMix.Request(env.Map, p, RedPotion, 0, 0, 0));
        Assert.Equal(2, client.Of<ZcAckReqmakingitem>().Single().Result); // success (alchemist)
        Assert.Equal(1, InventoryOps.Count(p, RedPotion));
        Assert.Equal(2, InventoryOps.Count(p, RedHerb));
        Assert.Equal(1, InventoryOps.Count(p, MedicineBowl)); // amount 0: only needed, not used
        Assert.Equal(0, p.SkillState.MenuSkillId);
        Assert.Equal(0, ProduceMix.CanProduce(p, env.Data, Knife, 22, 1)); // not in the potion group
    }

    [Fact]
    public void ForgingAKnifeNamesTheSmith()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, JobBlacksmith, "BS_", out var client);
        p.Character.JobLevel = 50;
        p.Character.Luk = 99;
        p.Status = env.Data.Status.Calc(p);
        Give(env, p, Iron, 1);
        Give(env, p, Jellopy, 10);
        env.Run(() => ProduceMix.SendList(p, env.Data, -1, 1)); // `produce 1` from an anvil
        Assert.Contains(client.Of<ZcMakableitemlist>().Single().Items, i => i.ItemId == Knife);
        // 50*20 + 99*10 + 99*10 + rnd*10 + 4000 + 1500 + 1000 > 10000
        env.Run(() => ProduceMix.Request(env.Map, p, Knife, 0, 0, 0));
        Assert.Equal(0, client.Of<ZcAckReqmakingitem>().Single().Result);
        var knife = p.Inventory.Single(i => i.NameId == Knife);
        Assert.Equal(0x00FF, knife.Cards[0]); // CARD0_FORGE
        Assert.Equal(p.CharId & 0xFFFF, knife.Cards[2]);
        Assert.Equal(0, InventoryOps.Count(p, Iron));
    }

    [Fact]
    public void WeaponRepairFixesTheTargetsBrokenWeaponWithIron()
    {
        var env = new SkillEnv();
        var smith = Job(env, 10, 10, JobBlacksmith, "BS_", out var client);
        var t = env.AddPlayer(11, 10, out var tclient, job: 1);
        var knife = Wear(env, t, Knife, EquipPos.HandR); // weapon level 1: iron ore
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, smith, t, SkillIds.BS_REPAIRWEAPON, 1, env.Clock.NowMs, 0));
        Assert.NotEmpty(client.Of<ZcAckTouseskill>()); // nothing broken: fails
        knife.Attribute = 1;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, smith, t, SkillIds.BS_REPAIRWEAPON, 1, env.Clock.NowMs, 0));
        Assert.Equal(knife.Index, client.Of<ZcRepairitemlist>().Single().Items.Single().Index);
        env.Run(() => BlacksmithSkills.Repair(env.Map, smith, knife.Index));
        Assert.Equal(1, knife.Attribute); // no iron ore
        Assert.Equal(0, smith.SkillState.MenuSkillId);
        Give(env, smith, 1002, 2);
        smith.SkillState.MenuSkillId = SkillIds.BS_REPAIRWEAPON;
        smith.SkillState.MenuSkillVal = t.Id;
        smith.SkillState.MenuSkillVal2 = 1;
        env.Run(() => BlacksmithSkills.Repair(env.Map, smith, knife.Index));
        Assert.Equal(0, knife.Attribute);
        Assert.Equal(1, InventoryOps.Count(smith, 1002));
        Assert.Equal(0, tclient.Of<ZcAckItemrepair>().Single().Result);
    }

    [Fact]
    public void TrustAndDragonologyPassives()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 14, baseLv: 99); // Crusader
        var hp = env.Data.Status.Calc(p).MaxHp;
        p.Skills[SkillIds.CR_TRUST] = 10;
        p.SkillState.Tree.Add(SkillIds.CR_TRUST); // without its prerequisites
        var st = env.Data.Status.Calc(p);
        Assert.True(st.MaxHp >= hp + 2000); // +200 per level before the rates
        Assert.Equal(50, st.Bonus.SubEle[6]);
        var sage = env.AddPlayer(11, 10, out _, job: 16, baseLv: 99);
        var intel = env.Data.Status.Calc(sage).Int;
        sage.Skills[SkillIds.SA_DRAGONOLOGY] = 5;
        sage.SkillState.Tree.Add(SkillIds.SA_DRAGONOLOGY);
        st = env.Data.Status.Calc(sage);
        Assert.Equal(intel + 3, st.Int);
        Assert.Equal((20, 10, 20), (st.Bonus.RightWeapon.AddRace[9], st.Bonus.MagicAddRace[9], st.Bonus.SubRace[9]));
    }

    [Fact]
    public void ShieldBoomerangBaseDamageGrowsWithShieldRefine()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 14, baseLv: 99);
        var guard = Wear(env, p, Guard, EquipPos.HandL);
        p.Status = env.Data.Status.Calc(p);
        var mob = env.AddMob("PORING", 11, 10);
        long Hit() => env.Run(() => WeaponAttack.Calc(Combat.Side(p), Combat.Side(mob), env.Data,
            new MapBattleRandom(new SeededRandom(1)), SkillIds.CR_SHIELDBOOMERANG, 5).Total);
        var plain = Hit();
        guard.Refine = 10;
        Assert.True(Hit() > plain); // +40 weapon ATK
    }

    private sealed class HealRunner(int hp) : IItemScriptRunner
    {
        public void Run(ItemScriptCall call) => ItemUse.ItemHeal(call.Player.Map!, call.Player, call.Item.Id, hp, 0);
    }

    [Fact]
    public void BerserkPitcherNeedsTheTargetToMeetThePotionsLevel()
    {
        var env = new SkillEnv();
        env.Data.Status.Scripts = new HealRunner(0);
        var p = Job(env, 10, 10, JobAlchemist, "AM_", out var client);
        var low = env.AddPlayer(11, 10, out _, job: 1, baseLv: 84);
        Give(env, p, 657, 2); // Berserk_Potion, EquipLevelMin 85
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, low, SkillIds.AM_BERSERKPITCHER, 1, env.Clock.NowMs, 0));
        Assert.True(SkillImpls.Get(SkillIds.AM_BERSERKPITCHER)!.SkipConsume(p)); // aidberserkpotion.cpp:43-47
        Assert.NotEmpty(client.Of<ZcAckTouseskill>());
        var high = env.AddPlayer(12, 10, out _, job: 1, baseLv: 85);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, high, SkillIds.AM_BERSERKPITCHER, 1, env.Clock.NowMs, 0));
        Assert.False(SkillImpls.Get(SkillIds.AM_BERSERKPITCHER)!.SkipConsume(p));
    }

    [Fact]
    public void AidPotionThrowsTheLevelsPotion()
    {
        var env = new SkillEnv();
        env.Data.Status.Scripts = new HealRunner(50); // Red Potion: itemheal rand(45,65),0 (fixed here)
        var p = Job(env, 10, 10, JobAlchemist, "AM_", out _);
        var t = env.AddPlayer(11, 10, out _, job: 1, baseLv: 50);
        t.Character.Hp = 1;
        t.Character.Vit = 10;
        t.Status = env.Data.Status.Calc(t);
        Give(env, p, RedPotion);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, t, SkillIds.AM_POTIONPITCHER, 1, env.Clock.NowMs, 0));
        // 50 * (100 + 5*10 + 10*5) / 100 = 100; * (100 + 2*10 VIT) / 100 = 120
        Assert.Equal(1 + 120, t.Character.Hp);
        Assert.Equal(0, InventoryOps.Count(p, RedPotion)); // skill_consume_requirement after the cast takes the potion
        var p2 = Job(env, 12, 12, JobAlchemist, "AM_", out var c2);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p2, t, SkillIds.AM_POTIONPITCHER, 1, env.Clock.NowMs, 0));
        Assert.True(SkillImpls.Get(SkillIds.AM_POTIONPITCHER)!.SkipConsume(p2)); // no potion: fails, nothing taken
        Assert.NotEmpty(c2.Of<ZcAckTouseskill>());
    }

    [Fact]
    public void PotionPitcherAsksOnlyForTheLevelsPotion()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, JobAlchemist, "AM_", out _);
        var s = env.Data.Skills.Get(SkillIds.AM_POTIONPITCHER)!;
        Assert.Equal([(RedPotion, 1)], UnitSkill.Requirement(p, s, 1).Items);
        Assert.Single(UnitSkill.Requirement(p, s, 5).Items);
    }

    [Fact]
    public void DemonstrationBurnsEnemiesOnItsCells()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, JobAlchemist, "AM_", out _);
        var mob = env.AddMob("PORING", 14, 10);
        mob.Status.Def = 0;
        var hp = mob.Hp;
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 14, 10, SkillIds.AM_DEMONSTRATION, 5, env.Clock.NowMs, 0));
        env.Advance(1000);
        Assert.True(mob.Hp < hp || mob.IsDead);
    }

    // Batch 19 asked for Demonstration on the cell where the other character stood and got skillfail cause 0:
    // AM_DEMONSTRATION has UF_NOFOOTSET with unit range 1 (db/re/skill_db.yml:6563-6569), skill_nofootset is BL_PC
    // (conf/battle/skill.conf:125), so skill_pos_maxcount_check (skill.cpp:491) -> skill_check_unit_range2
    // (skill.cpp:3461-3530) refuses a cell with a character within 1 cell and clif_skill_fail sends USESKILL_FAIL_LEVEL.
    [Fact]
    public void DemonstrationNeedsNoCharacterWithinOneCell()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, JobAlchemist, "AM_", out var client);
        bool Check(int x, int y) => env.Run(() => SkillUnits.PosMaxCountCheck(env.Map, p, x, y, SkillIds.AM_DEMONSTRATION, 5, (int)BlType.Pc, true));
        env.AddMob("PORING", 20, 10);
        client.Clear();
        Assert.False(Check(20, 10)); // on it
        Assert.False(Check(21, 11)); // next to it
        Assert.All(client.Of<ZcAckTouseskill>(), f => Assert.Equal((0, (ushort)SkillIds.AM_DEMONSTRATION), (f.Cause, f.SkillId)));
        Assert.Equal(2, client.Of<ZcAckTouseskill>().Count());
        Assert.True(Check(22, 10));
        Assert.False(Check(11, 10)); // the caster counts too
        env.AddMob("EMPELIUM", 30, 10);
        Assert.True(Check(30, 10)); // "Allow casting Bomb/Demonstration Right under emperium" (skill.cpp:3455-3456)
        // BL_CHAR only: an item on the floor is not a character (map.hpp:309)
        env.Run(() => FloorItems.Add(env.Map, env.Data, new InventoryItem { NameId = RedPotion, Identify = true }, 1, 25, 25,
            0, 0, 0, 0, null, false, null, BlType.Pc));
        Assert.True(Check(25, 25));
        var dead = env.AddMob("PORING", 30, 20);
        env.Run(() => Combat.StatusDamage(env.Map, null, dead, dead.Hp, 0));
        Assert.True(Check(30, 20)); // status_isdead (skill.cpp:3446)
    }

    [Fact]
    public void DemonstrationLastsByLevelHitsEveryHalfSecondAndBreaksWeaponsAt300PerLevel()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, JobAlchemist, "AM_", out _);
        var s = env.Data.Skills.Get(SkillIds.AM_DEMONSTRATION)!;
        Assert.Equal([(FireBottle, 1)], UnitSkill.Requirement(p, s, 5).Items); // ItemCost Fire_Bottle (skill_db.yml:6559-6560)
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 20, 20, SkillIds.AM_DEMONSTRATION, 1, env.Clock.NowMs, 0));
        var g1 = Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.AM_DEMONSTRATION);
        Assert.Equal((40_000L, 500), (g1.Limit, g1.Interval)); // Duration1 40 s at level 1, Interval 500
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 30, 30, SkillIds.AM_DEMONSTRATION, 5, env.Clock.NowMs, 0));
        var g5 = SkillUnits.Groups(env.Map).Single(g => g.SkillId == SkillIds.AM_DEMONSTRATION && g != g1);
        Assert.Equal(60_000L, g5.Limit); // 60 s at level 5
        env.Advance(40_500);
        Assert.DoesNotContain(g1, SkillUnits.Groups(env.Map));
        Assert.Contains(g5, SkillUnits.Groups(env.Map));
        env.Advance(20_000);
        Assert.DoesNotContain(g5, SkillUnits.Groups(env.Map));

        // a hit every 500 ms on whoever stands in it
        var mob = env.AddMob("ORC_LORD", 20, 30);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 20, 30, SkillIds.AM_DEMONSTRATION, 5, env.Clock.NowMs, 0));
        var hp0 = mob.Hp;
        env.Advance(250);
        var hp1 = mob.Hp;
        env.Advance(500);
        var hp2 = mob.Hp;
        env.Advance(500);
        Assert.True(hp0 > hp1 && hp1 > hp2 && hp2 > mob.Hp);

        // bomb.cpp:24-30 (RENEWAL): EQP_WEAPON at 300 * skill_lv in 10000, BCT_ENEMY
        foreach (var (roll, broken) in new[] { (1499, true), (1500, false) })
        {
            var e = new SkillEnv();
            e.Map.Random = new FixedMapRandom(roll);
            var a = Job(e, 10, 10, JobAlchemist, "AM_", out _);
            var t = e.AddPlayer(11, 10, out _, job: 1);
            var knife = Wear(e, t, Knife, EquipPos.HandR);
            e.Run(() => SkillAttack.AdditionalEffect(e.Map, a, t, SkillIds.AM_DEMONSTRATION, 5, 0x111, DamageLevel.Def, e.Clock.NowMs));
            Assert.Equal(broken, knife.Attribute == 1);
        }
    }

    // ---- Rogue ---------------------------------------------------------------------------------------------------

    [Fact]
    public void GankStealsOnANormalHitAndTunnelDriveWalksHidden()
    {
        var env = new SkillEnv();
        env.Map.Random = new FixedMapRandom(0);
        var rogue = Job(env, 10, 10, JobRogue, "RG_", out _);
        var mob = env.AddMob("PORING", 11, 10);
        var before = rogue.Inventory.Count;
        // a hit: (10 * 15 + 55) + 10 * 10 > rnd() % 1000 rolls, then pc_steal_item (skill.cpp:1380-1388)
        env.Run(() => SkillAttack.AdditionalEffect(env.Map, rogue, mob, 0, 0, 0x11, DamageLevel.Def, env.Clock.NowMs));
        Assert.True(rogue.Inventory.Count > before);
        // a splash (BF_SKILL) hit does not gank
        var mob2 = env.AddMob("PORING", 12, 10);
        var count = rogue.Inventory.Count;
        env.Run(() => SkillAttack.AdditionalEffect(env.Map, rogue, mob2, 0, 0, 0x111, DamageLevel.Def, env.Clock.NowMs));
        Assert.Equal(count, rogue.Inventory.Count);

        env.Run(() => StatusChange.ScStart1(env.Map, rogue, rogue, Sc.Hiding, 10000, 10, 60_000));
        Assert.True(Combat.CanMove(rogue, env.Map.Now)); // RG_TUNNELDRIVE 5 lets the hidden rogue walk
        Assert.True(env.Data.Status.Calc(rogue).Speed > 150); // at 120 - 6 * 5 = 90% slow
        rogue.Skills.Remove(SkillIds.RG_TUNNELDRIVE);
        env.Run(() => SkillTree.Calc(rogue, env.Data));
        Assert.False(Combat.CanMove(rogue, env.Map.Now));
    }

    [Fact]
    public void StripWeaponTakesItOffAndKeepsItOff()
    {
        var env = new SkillEnv();
        var rogue = Job(env, 10, 10, JobRogue, "RG_", out _);
        var t = env.AddPlayer(11, 10, out _, job: 1);
        var knife = Wear(env, t, Knife, EquipPos.HandR);
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, rogue, t, StripSc.StripWeapon, 100, 5, 10_000)));
        Assert.Equal(0u, knife.Equip);
        Assert.False(env.Run(() => InventoryOps.Equip(t, env.Data, knife.Index, (uint)EquipPos.HandR)));
        // nothing to take off: the status fails
        var bare = env.AddPlayer(12, 10, out _, job: 1);
        Assert.False(env.Run(() => StatusChange.ScStart1(env.Map, rogue, bare, StripSc.StripWeapon, 100, 5, 10_000)));
        // chemical protection blocks the strip
        var guarded = env.AddPlayer(13, 10, out _, job: 1);
        Wear(env, guarded, Knife, EquipPos.HandR);
        env.Run(() => StatusChange.ScStart1(env.Map, rogue, guarded, StripSc.CpWeapon, 100, 5, 60_000));
        Assert.False(env.Run(() => EquipBreak.Strip(env.Map, rogue, guarded, SkillIds.RG_STRIPWEAPON, 5)));
    }

    [Fact]
    public void StripOnMonstersLowersTheirStats()
    {
        var env = new SkillEnv();
        var rogue = Job(env, 10, 10, JobRogue, "RG_", out _);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, rogue, mob, StripSc.StripWeapon, 100, 5, 10_000)));
        Assert.Equal(25, mob.Sc.Get(StripSc.StripWeapon)!.Val2);
        Assert.Equal(75, StatusChangeCalc.AtkPercent(mob.Sc));
        var vit = mob.Status.Vit;
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, rogue, mob, StripSc.StripArmor, 100, 5, 10_000)));
        Assert.Equal(vit - vit * 40 / 100, mob.Status.Vit);
    }

    [Fact]
    public void MugStealsZenyOnce()
    {
        var env = new SkillEnv();
        var rogue = Job(env, 10, 10, JobRogue, "RG_", out _);
        var mob = env.AddMob("PORING", 11, 10);
        var impl = SkillImpls.Get(SkillIds.RG_STEALCOIN)!;
        Assert.Null(impl.CheckTarget(rogue, mob));
        for (var i = 0; i < 50 && !RogueSkills.CoinStolen(mob); i++)
            env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, rogue, mob, SkillIds.RG_STEALCOIN, 10, env.Clock.NowMs, 0));
        Assert.True(RogueSkills.CoinStolen(mob));
        Assert.True(rogue.Character.Zeny >= 8 * mob.Level);
        Assert.NotNull(impl.CheckTarget(rogue, mob)); // already mugged
        Assert.NotNull(impl.CheckTarget(rogue, env.AddPlayer(12, 10, out _)));
    }

    [Fact]
    public void BackStabStepsBehindTheTarget()
    {
        var env = new SkillEnv();
        var rogue = Job(env, 10, 10, JobRogue, "RG_", out _);
        Wear(env, rogue, Knife, EquipPos.HandR);
        rogue.Status = env.Data.Status.Calc(rogue);
        var mob = env.AddMob("PORING", 13, 10);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, rogue, mob, SkillIds.RG_BACKSTAP, 10, env.Clock.NowMs, 0));
        Assert.Equal((14, 10), (rogue.X, rogue.Y)); // dir 6 (east): one cell past the target
        var d = new DamageData { Div = 1 };
        SkillImpls.Get(SkillIds.RG_BACKSTAP)!.ModifyDamageData(d, Combat.Side(rogue), Combat.Side(mob), 10);
        Assert.Equal(2, d.Div); // dagger
    }

    [Fact]
    public void RaidHitsAroundAndMakesTargetsTakeMore()
    {
        var env = new SkillEnv();
        var rogue = Job(env, 10, 10, JobRogue, "RG_", out _);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var hp = mob.Hp;
        rogue.Character.Option |= 0x2; // hidden
        env.Run(() => StatusChange.ScStart1(env.Map, rogue, rogue, Sc.Hiding, 100, 10, 60_000));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, rogue, rogue, SkillIds.RG_RAID, 5, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.False(rogue.Sc.Has(Sc.Hiding));
        if (mob.Hp < hp && !mob.IsDead)
        {
            Assert.True(mob.Sc.Has(RogueSc.Raid));
            Assert.Equal(130, StatusDamage.Increase(Combat.Side(rogue), Combat.Side(mob), 100, 0));
        }
    }

    [Fact]
    public void CloseConfineHoldsBothAndReleasesTogether()
    {
        var env = new SkillEnv();
        var rogue = Job(env, 10, 10, JobRogue, "RG_", out _);
        var t = env.AddPlayer(11, 10, out _, job: 1);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, rogue, t, SkillIds.RG_CLOSECONFINE, 1, env.Clock.NowMs, 0));
        Assert.Equal(rogue.Id, t.Sc.Get(RogueSc.CloseConfine2)!.Val2);
        var hold = rogue.Sc.Get(RogueSc.CloseConfine)!;
        Assert.Equal(50, hold.Val3); // RENEWAL flee
        Assert.True(t.Sc.CantMove > 0 && rogue.Sc.CantMove > 0);
        env.Run(() => StatusChange.End(env.Map, rogue, RogueSc.CloseConfine));
        Assert.False(t.Sc.Has(RogueSc.CloseConfine2));
    }

    [Fact]
    public void IntimidateTakesTheTargetAlong()
    {
        var env = new SkillEnv();
        var rogue = Job(env, 20, 20, JobRogue, "RG_", out _);
        var mob = env.AddMob("PORING", 21, 20);
        env.Run(() => RogueSkills.IntimidateTimer(env.Map, rogue, mob));
        Assert.True(Math.Abs(mob.X - rogue.X) <= 1 && Math.Abs(mob.Y - rogue.Y) <= 1);
    }

    private sealed class Vars : ICharVariables
    {
        public Dictionary<(int, string), long> Values { get; } = new();
        public bool IsLoaded(int charId) => true;
        public long GetNum(int charId, string name) => Values.GetValueOrDefault((charId, name));
        public bool SetNum(int charId, string name, long value) { Values[(charId, name)] = value; return true; }
    }

    [Fact]
    public void PlagiarismCopiesTheSkillThatHitAndLoadsItBack()
    {
        var env = new SkillEnv();
        var rogue = Job(env, 10, 10, JobRogue, "RG_", out var client);
        rogue.Character.Hp = rogue.Character.MaxHp = 100_000;
        var mage = env.AddPlayer(12, 10, out _, job: JobMage, baseLv: 10, intStat: 1);
        Assert.True(env.Data.Skills.Get(SkillIds.MG_FIREBOLT)!.CopyPlagiarism);
        Assert.Equal(10, SkillTree.Check(rogue, SkillIds.RG_PLAGIARISM));
        Assert.Equal(1, RogueSkills.IsCopyable(rogue, env.Data, SkillIds.MG_FIREBOLT));
        env.Run(() => SkillAttack.Attack(env.Map, BattleFlagType.Magic, mage, mage, rogue, SkillIds.MG_FIREBOLT, 9, env.Clock.NowMs, 0));
        Assert.Equal(SkillIds.MG_FIREBOLT, rogue.SkillState.CloneSkillId);
        Assert.Equal(9, SkillTree.Check(rogue, SkillIds.MG_FIREBOLT)); // capped by Plagiarism 10
        Assert.Contains(SkillIds.MG_FIREBOLT, rogue.SkillState.Tree);
        Assert.False(rogue.Skills.ContainsKey(SkillIds.MG_FIREBOLT)); // not a learned (saved) skill
        // relog: a new session reads CLONE_SKILL / CLONE_SKILL_LV back
        var vars = new Vars();
        vars.SetNum(rogue.CharId, RogueSkills.CloneSkillVar, SkillIds.MG_FIREBOLT);
        vars.SetNum(rogue.CharId, RogueSkills.CloneSkillLvVar, 9);
        var again = Job(env, 15, 15, JobRogue, "RG_", out _);
        again.Character.CharId = rogue.CharId;
        RogueSkills.LoadClone(again, vars);
        env.Run(() => SkillTree.Calc(again, env.Data));
        Assert.Equal(9, SkillTree.Check(again, SkillIds.MG_FIREBOLT));
        Assert.Contains(SkillIds.MG_FIREBOLT, again.SkillState.Tree);
    }

    [Fact]
    public void GangstersParadiseNeedsTwoSittingRogues()
    {
        var env = new SkillEnv();
        var a = Job(env, 10, 10, JobRogue, "RG_", out _);
        var b = Job(env, 11, 10, JobRogue, "RG_", out _);
        var mob = env.AddMob("PORING", 14, 10);
        env.Run(() => RogueSkills.SkillSit(env.Map, a, true));
        Assert.False(a.SkillState.GangsterParadise);
        env.Run(() => RogueSkills.SkillSit(env.Map, b, true));
        Assert.True(a.SkillState.GangsterParadise && b.SkillState.GangsterParadise);
        Assert.True(RogueSkills.Protected(mob, a));
        env.Run(() => RogueSkills.SkillSit(env.Map, b, false));
        Assert.False(a.SkillState.GangsterParadise || b.SkillState.GangsterParadise);
    }
}
