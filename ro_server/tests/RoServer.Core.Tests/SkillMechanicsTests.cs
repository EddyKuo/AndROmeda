// M6 follow-ups: SC_SUB_WEAPONPROPERTY (Magnum Break), party Angelus, TF_STEAL, MC_IDENTIFY, ZC_SKILLINFO_DELETE,
// battle_calc_misc_attack formulas, knockback (skill_blown / path_blownpos) and arrow use. Expected numbers follow
// rathena (commit 1c33058); the hand-worked ones are in the comments.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

internal sealed class FuncBattleRandom(Func<int, int> f) : IBattleRandom
{
    public int Next(int n) => f(n);
}

internal sealed class FixedMapRandom(int value) : IRandom
{
    public int Next(int maxExclusive) => Math.Min(value, maxExclusive - 1);
    public int Between(int min, int max) => Math.Clamp(value, min, max);
}

public sealed class SubWeaponPropertyTests
{
    private const int Knife = 1201;

    [Fact]
    public void MagnumBreakStartsTwentyPercentFire()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 1 /* JOB_SWORDMAN */);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.SM_MAGNUM, 10, env.Map.Now, 0));
        var sce = p.Sc.Get(Sc.SubWeaponProperty);
        Assert.NotNull(sce);
        Assert.Equal((3, 20, SkillIds.SM_MAGNUM), (sce!.Val1, sce.Val2, sce.Val3)); // ELE_FIRE, 20%
        var time2 = UnitSkill.Time2(env.Map, SkillIds.SM_MAGNUM, 10);
        Assert.True(time2 > 0);
        env.Advance(time2);
        Assert.False(p.Sc.Has(Sc.SubWeaponProperty));
    }

    [Fact]
    public void TheBonusIsAddedToTheWeaponAttack()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        p.Inventory.Add(new InventoryItem { NameId = Knife, Amount = 1, Equip = (uint)EquipPos.HandR });
        p.Status = env.Data.Status.Calc(p);
        var target = env.AddMob("PORING", 11, 10);
        // every roll 0 except the 1000-sided ones (no critical, no lucky dodge): the same rolls with and without the status
        long Roll() => WeaponAttack.Calc(Combat.Side(p), Combat.Side(target), env.Data, new FuncBattleRandom(n => n >= 1000 ? n - 1 : 0)).Total;
        var without = Roll();
        env.Run(() => StatusChange.ScStart4(env.Map, p, p, Sc.SubWeaponProperty, 100, 0 /* neutral */, 100, 0, 0, 60_000));
        var with = Roll();
        Assert.True(with > without, $"{with} > {without}");
        // a monster with the status gets nothing (battle.cpp:3920 checks sd)
        env.Run(() => StatusChange.ScStart4(env.Map, target, target, Sc.SubWeaponProperty, 100, 0, 100, 0, 0, 60_000));
        var mobWithout = WeaponAttack.Calc(Combat.Side(target), Combat.Side(p), env.Data, new FuncBattleRandom(n => n >= 1000 ? n - 1 : 0)).Total;
        env.Run(() => StatusChange.End(env.Map, target, Sc.SubWeaponProperty));
        var mobAfter = WeaponAttack.Calc(Combat.Side(target), Combat.Side(p), env.Data, new FuncBattleRandom(n => n >= 1000 ? n - 1 : 0)).Total;
        Assert.Equal(mobAfter, mobWithout);
    }
}

public sealed class PartyAngelusTests
{
    [Fact]
    public void AngelusReachesPartyMembersInTheSplashArea()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(10, 10, out _, job: 4 /* JOB_ACOLYTE */);
        var near = env.AddPlayer(20, 20, out _);
        var far = env.AddPlayer(10, 30, out _);   // 20 cells away, SplashArea 18
        var stranger = env.AddPlayer(11, 10, out _);
        caster.Character.PartyId = near.Character.PartyId = far.Character.PartyId = 77;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, caster, caster, SkillIds.AL_ANGELUS, 5, env.Map.Now, 0));
        Assert.True(caster.Sc.Has(Sc.Angelus));
        Assert.True(near.Sc.Has(Sc.Angelus));
        Assert.False(far.Sc.Has(Sc.Angelus));
        Assert.False(stranger.Sc.Has(Sc.Angelus));
    }

    [Fact]
    public void WithoutAPartyOnlyTheCasterGetsIt()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(10, 10, out _, job: 4);
        var other = env.AddPlayer(11, 10, out _);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, caster, caster, SkillIds.AL_ANGELUS, 1, env.Map.Now, 0));
        Assert.True(caster.Sc.Has(Sc.Angelus));
        Assert.False(other.Sc.Has(Sc.Angelus));
    }
}

public sealed class StealTests
{
    [Fact]
    public void StealTakesTheFirstDropThatRollsAndOnlyOnce()
    {
        var env = new SkillEnv();
        var thief = env.AddPlayer(10, 10, out var client, job: 6 /* JOB_THIEF */, dex: 99);
        var poring = env.AddMob("PORING", 11, 10);
        env.Map.Random = new FixedMapRandom(0); // the chance roll and the first drop's roll both pass
        var count = thief.Inventory.Count;
        Assert.True(env.Run(() => ThiefSkills.StealItem(env.Map, thief, poring, 10)));
        var first = poring.Data.Drops.First(d => !d.StealProtected && env.Data.Items.Get(d.ItemId) is not null);
        Assert.Equal(count + 1, thief.Inventory.Count);
        Assert.Contains(thief.Inventory, i => i.NameId == first.ItemId);
        Assert.Equal(byte.MaxValue, ThiefSkills.StealFlag(poring));
        // already stolen from: the skill fails (USESKILL_FAIL)
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, thief, poring, SkillIds.TF_STEAL, 10, env.Map.Now, 0));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == SkillIds.TF_STEAL);
    }

    [Fact]
    public void ChanceRollAndStatusImmuneMonsters()
    {
        var env = new SkillEnv();
        // DEX 1 vs Poring: (1 - DEX) / 2 + 1 * 6 + 4 is below 100: the roll 99 fails
        var thief = env.AddPlayer(10, 10, out _, job: 6);
        var poring = env.AddMob("PORING", 11, 10);
        env.Map.Random = new FixedMapRandom(99);
        Assert.False(env.Run(() => ThiefSkills.StealItem(env.Map, thief, poring, 1)));
        Assert.NotEqual(byte.MaxValue, ThiefSkills.StealFlag(poring)); // a failed roll can be tried again

        var boss = env.AddMob("PORING", 12, 10);
        boss.ModeOverride = boss.Data.Mode | MobMode.StatusImmune;
        env.Map.Random = new FixedMapRandom(0);
        Assert.False(env.Run(() => ThiefSkills.StealItem(env.Map, thief, boss, 10)));
        Assert.Equal(byte.MaxValue, ThiefSkills.StealFlag(boss));
    }
}

public sealed class IdentifyTests
{
    [Fact]
    public void ItemAppraisalListsUnidentifiedItemsAndIdentifiesOne()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 5 /* JOB_MERCHANT */);
        env.Learn(p, SkillIds.MC_IDENTIFY, 1);
        p.Inventory.Add(new InventoryItem { Index = 0, NameId = 1201, Amount = 1, Identify = true });
        p.Inventory.Add(new InventoryItem { Index = 1, NameId = 1202, Amount = 1, Identify = false });
        var sp = p.Character.Sp;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.MC_IDENTIFY, 1, p.Id)));
        env.Advance(1000);
        var list = client.Of<ZcItemidentifyList>().Single();
        Assert.Equal([3], list.Items.Select(i => (int)i.Index)); // client index = 1 + 2
        Assert.Equal(SkillIds.MC_IDENTIFY, p.SkillState.MenuSkillId);
        Assert.Equal(sp - env.Data.Skills.Get(SkillIds.MC_IDENTIFY)!.Require.Sp[0], p.Character.Sp);

        env.Run(() => MerchantSkills.Identify(p, env.Data, 3));
        Assert.True(p.Inventory.Single(i => i.Index == 1).Identify);
        Assert.Equal((3, 0), client.Of<ZcAckItemidentify>().Select(a => ((int)a.Index, (int)a.Result)).Single());
        Assert.Equal(0, p.SkillState.MenuSkillId);
        // the menu is closed: another request is ignored
        env.Run(() => MerchantSkills.Identify(p, env.Data, 3));
        Assert.Single(client.Of<ZcAckItemidentify>());
    }

    [Fact]
    public void NothingToIdentifyCostsNothing()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 5);
        env.Learn(p, SkillIds.MC_IDENTIFY, 1);
        var sp = p.Character.Sp;
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.MC_IDENTIFY, 1, p.Id)));
        env.Advance(1000);
        Assert.Empty(client.Of<ZcItemidentifyList>());
        Assert.Equal(0, p.SkillState.MenuSkillId);
        Assert.Equal(sp, p.Character.Sp);
    }
}

public sealed class SkillDeleteTests
{
    [Fact]
    public void DeleteSendsSkillInfoDeleteThenTheList()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 2);
        env.Learn(p, SkillIds.MG_FIREBOLT, 3);
        client.Clear();
        env.Run(() =>
        {
            p.Skills.Remove(SkillIds.MG_FIREBOLT);
            SkillTree.Calc(p, env.Data);
            SkillTree.Delete(p, env.Data, SkillIds.MG_FIREBOLT);
        });
        Assert.Equal(SkillIds.MG_FIREBOLT, client.Of<ZcSkillinfoDelete>().Single().SkillId);
        Assert.IsType<ZcSkillinfoDelete>(client.Sent.First(x => x is ZcSkillinfoDelete or ZcSkillinfoList));
        Assert.NotEmpty(client.Of<ZcSkillinfoList>());
    }
}

public sealed class MiscAttackTests
{
    /// <summary>A real monster unit (the range check reads its cell) with its status replaced.</summary>
    private static BattleUnit Target(SkillEnv env, StatusData s)
    {
        var mob = env.AddMob("PORING", 11, 10);
        return Combat.Side(mob) with { Status = s, DefElement = 0, ElementLevel = 1 };
    }

    [Fact]
    public void ThrowStoneIsFiftyFromAPlayerAndThirtyFromAMonster()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var target = Target(env, new StatusData());
        var hit = new FuncBattleRandom(_ => 0);
        var d = MiscAttack.Calc(Combat.Side(p), target, env.Data, hit, MiscAttack.TfThrowStone, 1, 0);
        Assert.Equal(50, d.Total);
        Assert.Equal(DamageLevel.Def, d.Level);
        Assert.NotEqual(0, d.Flag & 0x0001); // BF_WEAPON
        var mob = env.AddMob("PORING", 12, 10);
        Assert.Equal(30, MiscAttack.Calc(Combat.Side(mob), target, env.Data, hit, MiscAttack.TfThrowStone, 1, 0).Total);
    }

    [Fact]
    public void LandMineRenewalFormula()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, dex: 10);
        // lv 1 * DEX 10 * (3 + BaseLv 1 / 100) * (1 + INT 1 / 35) = 10 * 3.01 * 1.02857 = 30.96 -> 30; variance roll 10 -> +0
        var rnd = new FuncBattleRandom(n => n == 20 ? 10 : 0);
        var d = MiscAttack.Calc(Combat.Side(p), Target(env, new StatusData()), env.Data, rnd, MiscAttack.HtLandMine, 1, 0);
        // HT_LANDMINE is Earth: earth vs neutral 1 is 100%
        Assert.Equal(30, d.Total);
    }

    [Fact]
    public void IgnoreFleeSkillsHitAnyFlee()
    {
        // every misc skill a first or second job has is IgnoreFlee in db/re/skill_db.yml
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var target = Target(env, new StatusData { Flee = 10_000 });
        var d = MiscAttack.Calc(Combat.Side(p), target, env.Data, new FuncBattleRandom(n => n - 1), MiscAttack.TfThrowStone, 1, 0);
        Assert.Equal(50, d.Total);
        Assert.Equal(DamageLevel.Def, d.Level);
    }

    [Fact]
    public void FlingIsTheJobLevel()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        p.Character.JobLevel = 37;
        var d = MiscAttack.Calc(Combat.Side(p), Target(env, new StatusData()), env.Data, new FuncBattleRandom(_ => 0), MiscAttack.GsFling, 1, 0);
        Assert.Equal(37, d.Total);
    }
}

public sealed class KnockbackTests
{
    [Fact]
    public void BlownPushesAwayFromTheSourceAndSendsHighJump()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var mob = env.AddMob("PORING", 12, 10);
        var moved = env.Run(() => Knockback.Blown(env.Map, p, mob, 5, -1, BlownFlag.None));
        Assert.Equal(5, moved);
        Assert.Equal((17, 10), (mob.X, mob.Y));
        var jump = client.Of<ZcHighjump>().Single();
        Assert.Equal(((uint)mob.Id, 17, 10), (jump.Aid, (int)jump.X, (int)jump.Y));
    }

    [Fact]
    public void BlownStopsAtTheMapEdge()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(35, 10, out _);
        var mob = env.AddMob("PORING", 37, 10);
        env.Run(() => Knockback.Blown(env.Map, p, mob, 10, -1, BlownFlag.None));
        Assert.Equal(10, mob.Y);
        Assert.True(mob.X is > 37 and < 40);
        Assert.True(env.Map.Cells.Walkable(mob.X, mob.Y));
    }

    [Fact]
    public void KnockbackImmuneMonstersStay()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        var mob = env.AddMob("PORING", 12, 10);
        mob.ModeOverride = mob.Data.Mode | MobMode.KnockbackImmune;
        Assert.Equal(0, env.Run(() => Knockback.Blown(env.Map, p, mob, 5, -1, BlownFlag.None)));
        Assert.Equal((12, 10), (mob.X, mob.Y));
    }
}

public sealed class AmmoTests
{
    private const int Bow = 1701, Arrow = 1750;

    private static Player Archer(SkillEnv env, out FakeClient client, int arrows)
    {
        var p = env.AddPlayer(10, 10, out client, job: 3 /* JOB_ARCHER */, dex: 99);
        p.Inventory.Add(new InventoryItem { Index = 0, NameId = Bow, Amount = 1, Identify = true, Equip = (uint)EquipPos.HandR });
        if (arrows > 0)
            p.Inventory.Add(new InventoryItem { Index = 1, NameId = Arrow, Amount = arrows, Identify = true, Equip = (uint)EquipPos.Ammo });
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    [Fact]
    public void ABowWithoutArrowsDoesNotAttack()
    {
        var env = new SkillEnv();
        var p = Archer(env, out var client, 0);
        var mob = env.AddMob("PORING", 13, 10);
        Assert.False(env.Run(() => Ammo.CheckAttack(env.Map, p)));
        Assert.Equal(0, client.Of<ZcActionFailure>().Single().Type);
        var hp = mob.Hp;
        env.Run(() => Combat.BattleWeaponAttack(env.Map, p, mob, env.Map.Now));
        Assert.Equal(hp, mob.Hp);
    }

    [Fact]
    public void EachNormalAttackUsesOneArrow()
    {
        var env = new SkillEnv();
        var p = Archer(env, out _, 10);
        var mob = env.AddMob("PORING", 13, 10);
        env.Run(() => Combat.BattleWeaponAttack(env.Map, p, mob, env.Map.Now));
        Assert.Equal(9, Ammo.Equipped(p)!.Amount);
    }
}

public sealed class MerchantMapRuleTests
{
    private sealed class WorldEnv
    {
        private static int _nextAid = 2_700_000;

        public WorldEnv()
        {
            Data = SkillData_.Data(new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) });
            World = new GameWorld(Data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
            Map = World.Map("test")!;
            Map.Actor.Pump();
        }

        public GameData Data { get; }
        public GameWorld World { get; }
        public MapInstance Map { get; }

        public T Run<T>(Func<T> f)
        {
            T r = default!;
            Map.Actor.Post(() => { r = f(); });
            Map.Actor.Pump();
            return r;
        }

        public Player Merchant(out FakeClient client)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            client = new FakeClient();
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "V" + aid, Class = 5, BaseLevel = 50, JobLevel = 40,
                LastMap = "test", LastX = 10, LastY = 10, InventorySlots = 100, Str = 50,
            };
            var p = new Player(client, aid, 0, row);
            p.Skills[SkillIds.NV_BASIC] = 9;
            p.Skills[SkillIds.MC_INCCARRY] = 5; // MC_PUSHCART needs it
            p.Skills[SkillIds.MC_PUSHCART] = 3;
            p.Skills[SkillIds.MC_VENDING] = 1;
            SkillTree.Calc(p, Data);
            p.Status = Data.Status.Calc(p);
            row.MaxSp = row.Sp = 500;
            Assert.True(World.TryAddOnline(p));
            Run(() => { Map.Add(p); SkillTree.Calc(p, Data); return 0; });
            client.Clear();
            return p;
        }
    }

    [Fact]
    public void VendingFailsOnANoVendingMap()
    {
        var env = new WorldEnv();
        var p = env.Merchant(out var client);
        Assert.True(env.Run(() => Cart.Set(env.World, p, 1)));
        env.World.MapFlags.Values[("test", MapFlags.NoVending)] = 1;
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.MC_VENDING, 1, p.Id)));
        Assert.Contains(client.Of<ZcNotifyPlayerchat>(), m => System.Text.Encoding.Latin1.GetString(m.Message).StartsWith(Market.NoShopHere));
        Assert.Equal(SkillIds.MC_VENDING, client.Of<ZcAckTouseskill>().Single().SkillId);

        // ALL_BUYING_STORE checks nobuyingstore the same way
        env.World.MapFlags.Values[("test", MapFlags.NoBuyingStore)] = 1;
        Assert.True(env.Run(() => UnitSkill.IsNotOk(env.Map, p, UnitSkill.AllBuyingStore)));
        env.World.MapFlags.Values[("test", MapFlags.NoVending)] = 0;
        Assert.False(env.Run(() => UnitSkill.IsNotOk(env.Map, p, SkillIds.MC_VENDING)));
    }

    [Fact]
    public void VendingFailsNextToAnNpc()
    {
        var env = new WorldEnv();
        var p = env.Merchant(out var client);
        var nd = new Npc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "test", X = 13, Y = 13, Name = "Guide"u8.ToArray(), ExName = "Guide", Class = 111,
        }, 110_000_001);
        env.Run(() => { env.Map.Add(nd); return 0; });
        // min_npc_vendchat_distance 3: (13, 13) is 3 cells from (10, 10) on both axes
        Assert.True(env.Run(() => UnitSkill.NpcIsNear(env.Map, p)));
        Assert.True(env.Run(() => UnitSkill.IsNotOk(env.Map, p, SkillIds.MC_VENDING)));
        Assert.Equal((byte)SkillFail.ThereAreNpcAround, client.Of<ZcAckTouseskill>().Single().Cause);
        Assert.False(env.Run(() => UnitSkill.IsNotOk(env.Map, p, SkillIds.MC_IDENTIFY))); // only the shop skills
        env.Run(() => env.Map.MoveBlock(nd, 14, 13));
        Assert.False(env.Run(() => UnitSkill.NpcIsNear(env.Map, p)));
    }

    [Fact]
    public void AJobWithoutPushCartLosesTheCart()
    {
        var env = new WorldEnv();
        var p = env.Merchant(out _);
        Assert.True(env.Run(() => Cart.Set(env.World, p, 1)));
        Assert.True(CartState.Of(p).On);
        Assert.True(env.Run(() => SkillTree.JobChange(env.Map, p, env.Data, 0 /* JOB_NOVICE */, -1)));
        Assert.False(CartState.Of(p).On);
    }
}
