// Pets (Units/PetPort.cs): pet_db loading, the capture formula worked out by hand, taming, hatching, the hunger
// clock on a manual clock, feeding, returning to the egg and the owner leaving.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests.Pets;

/// <summary>rnd() that always gives the lowest value (Between(min, max) = min): every roll succeeds.</summary>
public sealed class LowRandom : IRandom
{
    public int Next(int maxExclusive) => 0;
    public int Between(int min, int max) => min;
}

/// <summary>rnd() that always gives the highest value: every roll fails.</summary>
public sealed class HighRandom : IRandom
{
    public int Next(int maxExclusive) => maxExclusive - 1;
    public int Between(int min, int max) => max;
}

public sealed class PetEnv
{
    private static int _nextAid = 2_300_000;
    private static readonly Lazy<PetDb> _pets = new(() => PetDb.Load(TestData.Paths, TestData.Mobs, TestData.Items));
    public static PetDb Pets => _pets.Value;
    private int _nextUnit = 110_500_000;

    public PetEnv(BattleConfig? battle = null)
    {
        var d = TestData.Data(battle);
        Data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix,
            SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, Pets = Pets,
        };
        Clock = new ManualClock(10_000);
        Map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 60), 60).ToArray()), Clock) { Data = Data, Random = new LowRandom() };
    }

    public GameData Data { get; }
    public ManualClock Clock { get; }
    public MapInstance Map { get; }
    public InMemoryPetStorage Storage { get; } = new();
    public int NewId() => Interlocked.Increment(ref _nextUnit);

    public void Run(Action a)
    {
        Map.Actor.Post(a);
        Map.Actor.Pump();
    }

    public T Run<T>(Func<T> f)
    {
        T result = default!;
        Run(() => { result = f(); });
        return result;
    }

    public void Advance(long ms)
    {
        // step through so interval timers see every tick
        for (var left = ms; left > 0; left -= Math.Min(left, 1000))
        {
            Clock.Advance(Math.Min(left, 1000));
            Map.Actor.Pump();
        }
    }

    public Player AddPlayer(int x, int y, out FakeClient client)
    {
        var aid = Interlocked.Increment(ref _nextAid);
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = aid - 2_000_000, AccountId = aid, Name = "P" + aid, Class = 0, BaseLevel = 10, JobLevel = 1,
            LastMap = "test", LastX = (short)x, LastY = (short)y, InventorySlots = 100,
        };
        var p = new Player(client, aid, 0, row);
        p.Status = Data.Status.Calc(p);
        row.MaxHp = row.Hp = p.Status.MaxHp;
        row.MaxSp = row.Sp = p.Status.MaxSp;
        PetOwnerState.Of(p).Storage = Storage;
        Run(() => Map.Add(p));
        client.Clear();
        return p;
    }

    public void Give(Player p, int itemId, int amount = 1) =>
        Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, Data, new InventoryItem { NameId = itemId, Identify = true }, amount)));

    public Mob SpawnMob(string aegis, int x, int y)
    {
        var data = Data.Mobs.Get(aegis)!;
        var md = new Mob(NewId(), data, null, data.JapaneseName, 0, x, y);
        Run(() => Map.Add(md));
        return md;
    }

    /// <summary>makepet + the egg list + CZ_SELECT_PETEGG: a Poring out of its egg next to p.</summary>
    public Pet Hatch(Player p, int mobId = 1002)
    {
        Run(() => Assert.True(PetPort.MakePet(p, Data, mobId)));
        var egg = p.Inventory.Single(i => i.Cards[0] == GameConstants.Card0Pet);
        Run(() => PetPort.SendEggList(p, Data));
        Run(() => PetPort.SelectEgg(p, egg.Index, Data, NewId));
        return Assert.IsType<Pet>(PetPort.PetOf(p));
    }
}

public sealed class PetTests
{
    private const int UnripeApple = 619, PoringEgg = 9001, AppleJuice = 531, Backpack = 10013, PoringId = 1002;

    private static BattleConfig Config(params (string Key, int Value)[] values) =>
        BattleConfig.FromValues(values.ToDictionary(v => v.Key, v => v.Value));

    [Fact]
    public void PoringComesFromPetDbWithTheDefaults()
    {
        var poring = PetEnv.Pets.Get(PoringId)!;
        Assert.Equal(UnripeApple, poring.TameItem);
        Assert.Equal(PoringEgg, poring.EggItem);
        Assert.Equal(Backpack, poring.EquipItem);
        Assert.Equal(AppleJuice, poring.FoodItem);
        Assert.Equal(3, poring.Fullness);
        Assert.Equal(50, poring.IntimacyFed);
        Assert.Equal(2000, poring.CaptureRate);
        // defaults of PetDatabase::parseBodyNode
        Assert.Equal(60000, poring.HungryDelay);
        Assert.Equal(20, poring.HungerIncrease);
        Assert.Equal(250, poring.IntimacyStart);
        Assert.Equal(-100, poring.IntimacyOverfed);
        Assert.Equal(-5, poring.IntimacyHungry);
        Assert.Equal(-20, poring.IntimacyOwnerDie);
        Assert.Contains("getpetinfo(PETINFO_INTIMATE)", poring.Script);
        var mastering = TestData.Mobs.Get("MASTERING")!.Id;
        var evo = poring.Evolution[mastering];
        Assert.Equal(10, evo.Requirements[TestData.Items.Get("Leaf_Of_Yggdrasil")!.Id]);
        Assert.Equal(3, evo.Requirements[UnripeApple]);
        Assert.Same(poring, PetEnv.Pets.Search(PoringEgg, PetItemType.Egg));
        Assert.Same(poring, PetEnv.Pets.Search(UnripeApple, PetItemType.Catch));
    }

    [Theory]
    // pet.cpp:1320: capture + ((100 - hp%) * capture) / 100
    [InlineData(55, 55, 2000)]                    // full HP: 2000 + 0
    [InlineData(25, 50, 3000)]                    // 50%: 2000 + 50 * 2000 / 100
    [InlineData(1, 55, 3980)]                     // floor(100 * 1 / 55) = 1%: 2000 + 99 * 2000 / 100
    [InlineData(54, 55, 2040)]                    // floor(98.18) = 98%: 2000 + 2 * 2000 / 100
    public void CaptureRateFollowsTheCurrentFormula(int hp, int maxHp, int expected)
    {
        var poring = PetEnv.Pets.Get(PoringId)!;
        Assert.Equal(expected, PetPort.CaptureRate(poring, hp, maxHp, 10, 1, 5, Config()));
    }

    [Fact]
    public void CaptureRateLegacyFormulaAndRates()
    {
        var poring = PetEnv.Pets.Get(PoringId)!;
        // pet.cpp:1318: (capture + (blv - mlv) * 30 + luk * 20) * (200 - hp%) / 100
        Assert.Equal(2370, PetPort.CaptureRate(poring, 55, 55, 10, 1, 5, Config(("pet_legacy_formula", 1))));  // (2000 + 270 + 100) * 100 / 100
        Assert.Equal(3555, PetPort.CaptureRate(poring, 25, 50, 10, 1, 5, Config(("pet_legacy_formula", 1))));  // 2370 * 150 / 100
        // a negative chance becomes 1, then pet_catch_rate applies
        var hard = new PetData { MobId = 1, CaptureRate = 10 };
        Assert.Equal(1, PetPort.CaptureRate(hard, 55, 55, 1, 99, 1, Config(("pet_legacy_formula", 1))));        // (10 - 2940 + 20) * 1 -> 1
        Assert.Equal(1500, PetPort.CaptureRate(poring, 25, 50, 10, 1, 5, Config(("pet_catch_rate", 50))));     // 3000 * 50 / 100
    }

    [Fact]
    public void TamingAPoringGivesAnEggAndRemovesTheMonster()
    {
        var env = new PetEnv();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.SpawnMob("PORING", 22, 20);
        env.Run(() => PetPort.CatchStart(p, UnripeApple, PetCatchFlag.Normal));
        Assert.Single(client.Of<ZcStartCapture>());
        env.Run(() => PetPort.CatchEnd(env.Map, p, md.Id, env.Data));
        Assert.Equal(1, Assert.Single(client.Of<ZcTrycaptureMonster>()).Result);
        Assert.Null(env.Run(() => env.Map.Find(md.Id)));
        var egg = Assert.Single(p.Inventory, i => i.NameId == PoringEgg);
        var rec = Assert.Single(env.Storage.All);
        // pet_get_egg: CARD0_PET, the pet id in two words, card3 = Neutral (250 -> 3 << 1), not named
        Assert.Equal(new[] { GameConstants.Card0Pet, rec.PetId & 0xFFFF, rec.PetId >> 16, 6 }, egg.Cards);
        Assert.Equal((PoringId, 1, PoringEgg, 250, 100, true), (rec.Class, rec.Level, rec.EggId, rec.Intimate, rec.Hungry, rec.Incubate));
        Assert.Equal(p.CharId, rec.CharId);
    }

    [Fact]
    public void TamingFailsWithTheWrongLureOrTooFarAwayOrOnABadRoll()
    {
        var env = new PetEnv();
        var p = env.AddPlayer(20, 20, out var client);
        var md = env.SpawnMob("PORING", 22, 20);
        // a lure of another pet (Orange_Juice tames Drops)
        env.Run(() => PetPort.CatchStart(p, 620, PetCatchFlag.Normal));
        env.Run(() => PetPort.CatchEnd(env.Map, p, md.Id, env.Data));
        // no process left: the second try fails at once
        env.Run(() => PetPort.CatchEnd(env.Map, p, md.Id, env.Data));
        var far = env.SpawnMob("PORING", 30, 20);
        env.Run(() => PetPort.CatchStart(p, UnripeApple, PetCatchFlag.Normal));
        env.Run(() => PetPort.CatchEnd(env.Map, p, far.Id, env.Data)); // distance 10 > pet_distance_check 5
        env.Map.Random = new HighRandom();
        env.Run(() => PetPort.CatchStart(p, UnripeApple, PetCatchFlag.Normal));
        env.Run(() => PetPort.CatchEnd(env.Map, p, md.Id, env.Data)); // roll 10000 > 2000
        Assert.All(client.Of<ZcTrycaptureMonster>(), r => Assert.Equal(0, r.Result));
        Assert.Equal(4, client.Of<ZcTrycaptureMonster>().Count());
        Assert.DoesNotContain(p.Inventory, i => i.NameId == PoringEgg);
        Assert.NotNull(env.Run(() => env.Map.Find(md.Id)));
    }

    [Fact]
    public void HatchingShowsThePetAndHidesTheEgg()
    {
        var env = new PetEnv();
        var p = env.AddPlayer(20, 20, out var client);
        var pd = env.Hatch(p);
        Assert.Contains(client.Of<ZcPeteggList>(), l => l.Eggs.Count == 1);
        var egg = p.Inventory.Single(i => i.NameId == PoringEgg);
        Assert.Equal(1, egg.Attribute); // hidden while the pet is out
        Assert.Same(pd, env.Run(() => env.Map.Find(pd.Id)));
        Assert.True(Combat_Distance(p, pd) <= 2);
        Assert.Equal("Poring", pd.Record.Name);
        Assert.False(pd.Record.Incubate);
        var status = Assert.Single(client.Of<ZcPropertyPet>());
        Assert.Equal((250, 100, PoringId, 1), ((int)status.Relationship, (int)status.Fullness, (int)status.Job, (int)status.Level));
        Assert.Contains(client.Of<ZcChangestatePet>(), c => c.Type == (byte)ChangeStatePet.Init && c.Gid == pd.Id);
        Assert.Contains(client.Of<ZcChangestatePet>(), c => c.Type == (byte)ChangeStatePet.UpdateEgg && c.Data == 1);
        Assert.Contains(client.Of<ZcConfig>(), c => c.ConfigType == 2);
        // a second egg list is refused while the pet is out (birthpet)
        Assert.False(env.Run(() => PetPort.BirthPet(p, env.Data)));
        // the appear packet of the pet: NPC_PET_TYPE, the monster's look
        var idle = Assert.IsType<ZcNotifyStandentry>(pd.AppearPacket(0, false));
        Assert.Equal((7, PoringId, 100), ((int)idle.Objecttype, (int)idle.Job, (int)idle.Head));
    }

    private static int Combat_Distance(Unit a, Unit b) => RoServer.Core.Battle.Combat.Distance(a, b);

    [Fact]
    public void HungerDropsEveryMinuteAndStarvingCostsIntimacyEveryTwentySeconds()
    {
        var env = new PetEnv();
        var p = env.AddPlayer(20, 20, out var client);
        var pd = env.Hatch(p);
        client.Clear();
        env.Advance(59_000);
        Assert.Equal(100, pd.Record.Hungry);
        env.Advance(1_000);
        Assert.Equal(97, pd.Record.Hungry); // Fullness 3 every HungryDelay 60 s
        Assert.Contains(client.Of<ZcChangestatePet>(), c => c.Type == (byte)ChangeStatePet.Hunger && c.Data == 97);
        pd.Record.Hungry = 2;
        env.Advance(60_000);
        // 2 - 3 < 0: hunger 0, intimacy + IntimacyHungry (-5), next in 20 s
        Assert.Equal((0, 245), (pd.Record.Hungry, pd.Record.Intimate));
        Assert.Contains(client.Of<ZcChangestatePet>(), c => c.Type == (byte)ChangeStatePet.Intimacy && c.Data == 245);
        env.Advance(20_000);
        Assert.Equal(240, pd.Record.Intimate);
        // the egg's card[3] follows the intimacy level (240 < 250: Shy)
        Assert.Equal(2 << 1, p.Inventory.Single(i => i.NameId == PoringEgg).Cards[3]);
    }

    [Fact]
    public void FeedingRaisesIntimacyByHungerAndOverfeedingLowersIt()
    {
        var env = new PetEnv();
        var p = env.AddPlayer(20, 20, out var client);
        var pd = env.Hatch(p);
        // no food: ZC_FEED_PET 0
        env.Run(() => PetPort.Menu(env.Map, p, (int)PetMenuCommand.Feed, env.Data));
        Assert.Equal(0, Assert.Single(client.Of<ZcFeedPet>()).Result);
        env.Give(p, AppleJuice, 3);
        pd.Record.Hungry = 50;
        env.Run(() => PetPort.Menu(env.Map, p, (int)PetMenuCommand.Feed, env.Data));
        Assert.Equal((300, 70), (pd.Record.Intimate, pd.Record.Hungry)); // +IntimacyFed 50, +HungerIncrease 20
        pd.Record.Hungry = 80;
        env.Run(() => PetPort.Menu(env.Map, p, (int)PetMenuCommand.Feed, env.Data));
        Assert.Equal((325, 100), (pd.Record.Intimate, pd.Record.Hungry)); // hungry > 75: half (25); hunger capped at 100
        env.Run(() => PetPort.Menu(env.Map, p, (int)PetMenuCommand.Feed, env.Data));
        Assert.Equal(225, pd.Record.Intimate); // hungry > 90: overfed, IntimacyOverfed -100
        Assert.Equal(0, InventoryOps.Count(p, AppleJuice));
        Assert.Equal(new byte[] { 0, 1, 1, 1 }, client.Of<ZcFeedPet>().Select(f => f.Result));
        Assert.Contains(client.Of<ZcChangestatePet>(), c => c.Type == (byte)ChangeStatePet.Intimacy && c.Data == 300);
    }

    [Fact]
    public void ReturningToTheEggSavesThePetAndShowsTheEggAgain()
    {
        var env = new PetEnv();
        var p = env.AddPlayer(20, 20, out var client);
        var pd = env.Hatch(p);
        pd.Record.Intimate = 400;
        env.Run(() => PetPort.Menu(env.Map, p, (int)PetMenuCommand.ReturnToEgg, env.Data));
        Assert.Null(PetPort.PetOf(p));
        Assert.Equal(0, PetOwnerState.Of(p).PetId);
        Assert.Null(env.Run(() => env.Map.Find(pd.Id)));
        Assert.Equal(0, p.Inventory.Single(i => i.NameId == PoringEgg).Attribute);
        var saved = Assert.Single(env.Storage.All);
        Assert.Equal((true, 400), (saved.Incubate, saved.Intimate));
        // hatch it again: the saved intimacy comes back
        var egg = p.Inventory.Single(i => i.NameId == PoringEgg);
        env.Run(() => PetPort.SendEggList(p, env.Data));
        env.Run(() => PetPort.SelectEgg(p, egg.Index, env.Data, env.NewId));
        Assert.Equal(400, PetPort.PetOf(p)!.Record.Intimate);
    }

    [Fact]
    public void AccessoryNameAndOwnerDeath()
    {
        var env = new PetEnv();
        var p = env.AddPlayer(20, 20, out var client);
        var pd = env.Hatch(p);
        env.Give(p, Backpack);
        var bag = p.Inventory.Single(i => i.NameId == Backpack);
        Assert.True(env.Run(() => PetPort.TryEquipItem(env.Map, p, bag.Index, env.Data)));
        Assert.Equal(Backpack, pd.Record.Equip);
        Assert.DoesNotContain(p.Inventory, i => i.NameId == Backpack);
        Assert.Contains(client.Of<ZcChangestatePet>(), c => c.Type == (byte)ChangeStatePet.Accessory && c.Data != 0);
        env.Run(() => PetPort.Menu(env.Map, p, (int)PetMenuCommand.Unequip, env.Data));
        Assert.Equal(0, pd.Record.Equip);
        Assert.Single(p.Inventory, i => i.NameId == Backpack);
        // rename once: control characters are refused, spaces are normalised
        Assert.False(env.Run(() => PetPort.ChangeName(env.Map, p, "a\u0001b", env.Data)));
        Assert.True(env.Run(() => PetPort.ChangeName(env.Map, p, "  Mr   Poring ", env.Data)));
        Assert.Equal("Mr Poring", pd.Record.Name);
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == PoringEgg).Cards[3] & 1);
        Assert.False(env.Run(() => PetPort.ChangeName(env.Map, p, "Again", env.Data))); // pet_rename: no
        // pc_dead: IntimacyOwnerDie -20
        env.Run(() => RoServer.Core.Battle.Combat.PcDead(env.Map, p, null));
        Assert.Equal(230, pd.Record.Intimate);
    }

    [Fact]
    public void ThePetLeavesWithItsOwnerAndComesBackOnTheNextLoad()
    {
        var env = new PetEnv();
        var p = env.AddPlayer(20, 20, out _);
        var pd = env.Hatch(p);
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        Assert.Null(env.Run(() => env.Map.Find(pd.Id)));
        Assert.Same(pd, PetPort.PetOf(p)); // kept for the next map
        Assert.NotEqual((p.X, p.Y), (pd.X, pd.Y)); // hatched two cells behind its owner
        env.Run(() => env.Map.Add(p));
        env.Run(() => PetPort.LoadEnd(env.Map, p, env.Data, false, false, env.NewId));
        Assert.Same(pd, env.Run(() => env.Map.Find(pd.Id)));
        Assert.Equal((p.X, p.Y), (pd.X, pd.Y)); // pc_setpos puts the pet on its owner's cell
        // a pet with no intimacy left is deleted when its owner leaves
        pd.Record.Intimate = 0;
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        Assert.Null(PetPort.PetOf(p));
        Assert.Empty(env.Storage.All);
    }

    [Fact]
    public void AutofeedConfigOnlyWhenTheMapChanges()
    {
        // clif_parse_LoadEndAck sends clif_pet_autofeed_status only when sd->state.changemap (clif.cpp:11014-11019),
        // which pc_setpos sets when the map index changes (pc.cpp:6951): the first load of a session, not a warp
        // to another cell of the same map. The caller passes the flag (MapServer: Player.ChangeMap or connect_new) and
        // runs EnterSequence.ChangeMapConfig only then, which sends it after ZC_PARTY_CONFIG and ZC_CONFIG_NOTIFY
        // (order46: it moved there from PetPort.LoadEnd so it follows those two as in rathena).
        var env = new PetEnv();
        var p = env.AddPlayer(20, 20, out var client);
        env.Run(() => PetPort.LoadEnd(env.Map, p, env.Data, true, true, env.NewId));
        env.Run(() => EnterSequence.ChangeMapConfig(p, env.Data));
        Assert.Single(client.Of<ZcConfig>(), c => c.ConfigType == 2);
        client.Clear();
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        env.Run(() => env.Map.Add(p));
        env.Run(() => PetPort.LoadEnd(env.Map, p, env.Data, false, false, env.NewId));
        Assert.Empty(client.Of<ZcConfig>());
    }

    [Fact]
    public void LoyalPetEvolvesWithItsMaterials()
    {
        var env = new PetEnv();
        var p = env.AddPlayer(20, 20, out var client);
        var pd = env.Hatch(p);
        var mastering = TestData.Mobs.Get("MASTERING")!;
        var masteringEgg = env.Data.Pets.Get(mastering.Id)!.EggItem;
        Assert.Equal(PetEvolutionResult.FailRgFamiliar, env.Run(() => PetPort.Evolve(env.Map, p, masteringEgg, env.Data)));
        pd.Record.Intimate = 950;
        Assert.Equal(PetEvolutionResult.FailMaterial, env.Run(() => PetPort.Evolve(env.Map, p, masteringEgg, env.Data)));
        Assert.Equal(PetEvolutionResult.FailNotPetEgg, env.Run(() => PetPort.Evolve(env.Map, p, UnripeApple, env.Data)));
        env.Give(p, TestData.Items.Get("Leaf_Of_Yggdrasil")!.Id, 10);
        env.Give(p, UnripeApple, 3);
        Assert.Equal(PetEvolutionResult.Success, env.Run(() => PetPort.Evolve(env.Map, p, masteringEgg, env.Data)));
        Assert.Equal(mastering.Id, pd.Record.Class);
        Assert.Equal(masteringEgg, p.Inventory.Single(i => i.Cards[0] == GameConstants.Card0Pet).NameId);
        Assert.Equal(env.Data.Pets.Get(mastering.Id)!.IntimacyStart, pd.Record.Intimate);
        Assert.DoesNotContain(p.Inventory, i => i.NameId == UnripeApple);
        Assert.Equal(6u, client.Of<ZcPetEvolutionResult>().Last().Result);
    }
}
