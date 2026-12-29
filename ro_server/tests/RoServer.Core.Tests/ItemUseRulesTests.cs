// pc_isUseitem and pc_useitem at rathena commit 1c33058 (pc.cpp:6276-6550): who may use an item, where, and how soon again.
// Before, every job could drink every potion, a Yggdrasil Berry had no cooldown, and a wing on a map without teleport was
// taken for nothing.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class ItemUseRulesTests
{
    private const int RedPotion = 501, FlyWing = 601, ButterflyWing = 602, YggdrasilBerry = 607, AwakeningPotion = 656, BerserkPotion = 657;
    private static int _nextAid = 2_690_000;

    private sealed class ZeroRandom : IBattleRandom { public int Next(int n) => 0; }

    private sealed class Env
    {
        public readonly ManualClock Clock = new(10_000);
        public readonly GameWorld World;
        public readonly MapInstance Map;

        public Env()
        {
            var data = SkillData_.Data(new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) });
            World = new GameWorld(data, Clock) { RunActors = false, SpawnMobs = false };
            Map = World.Map("test")!;
            Map.Actor.Pump();
        }

        public Player Player(short job, int level, out FakeClient client)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            client = new FakeClient();
            var p = new Player(client, aid, 0, new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "U" + aid, Class = job, BaseLevel = (short)level, JobLevel = 1,
                LastMap = "test", LastX = 10, LastY = 10, InventorySlots = 100, Vit = 1, Str = 90,
            });
            p.Status = World.Data.Status.Calc(p);
            p.Character.Hp = p.Character.MaxHp = p.Status.MaxHp;
            Assert.True(World.TryAddOnline(p));
            Map.Actor.Post(() => Map.Add(p));
            Map.Actor.Pump();
            client.Clear();
            return p;
        }

        /// <summary>Gives one more and uses it; true when it was used (and so taken).</summary>
        public bool Use(Player p, int itemId)
        {
            var used = false;
            Map.Actor.Post(() =>
            {
                Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, World.Data, new InventoryItem { NameId = itemId, Identify = true }, 1));
                var before = InventoryOps.Count(p, itemId);
                used = ItemUse.Use(World, Map, p, p.Inventory.Last(i => i.NameId == itemId).Index);
                var taken = used && !World.Data.Items.Get(itemId)!.IsDelayConsume; // a wing goes when its skill is cast
                Assert.Equal(taken ? before - 1 : before, InventoryOps.Count(p, itemId));
            });
            Map.Actor.Pump();
            return used;
        }
    }

    [Theory]
    [InlineData(4, AwakeningPotion, false)] // Acolyte
    [InlineData(3, AwakeningPotion, true)] // Archer
    [InlineData(3, BerserkPotion, false)]
    [InlineData(7, BerserkPotion, true)] // Knight
    [InlineData(4060, BerserkPotion, true)] // Rune Knight (trans): the class_base row of the Knight
    public void PotionsAreForTheirJobs(short job, int item, bool expected)
    {
        var env = new Env();
        Assert.Equal(expected, env.Use(env.Player(job, 99, out _), item));
    }

    [Fact]
    public void AYggdrasilBerryCoolsDownForFiveSeconds()
    {
        var env = new Env();
        var p = env.Player(0, 50, out var client);
        Assert.Equal(5000, env.World.Data.Items.Get(YggdrasilBerry)!.DelayMs);
        Assert.True(env.Use(p, YggdrasilBerry));
        env.Clock.Advance(4000);
        client.Clear();
        Assert.True(p.Sc.Has(env.World.Data.StatusChanges.IdOf("SC_REUSE_LIMIT_F"))); // its wait is a status, nothing is said
        Assert.False(env.Use(p, YggdrasilBerry));
        Assert.Empty(client.Of<ZcNpcChat>());
        Assert.True(env.Use(p, RedPotion)); // each item has its own
        env.Clock.Advance(1100); env.Map.Actor.Pump(); // the status runs out
        Assert.True(env.Use(p, YggdrasilBerry));
    }

    [Fact]
    public void AGreenAleSaysHowLongToWait() // pc.cpp:6620-6655: an item without a status of its own
    {
        var env = new Env();
        var p = env.Player(0, 50, out var client);
        Assert.Equal(3000, env.World.Data.Items.Get(12135)!.DelayMs);
        Assert.True(env.Use(p, 12135));
        env.Clock.Advance(200); // past item_use_interval, which refuses in silence
        client.Clear();
        Assert.False(env.Use(p, 12135));
        Assert.Single(client.Of<ZcNpcChat>()); // "Item Failed. [Green Ale] is cooling down. Wait 3 seconds."
        env.Clock.Advance(3000);
        Assert.True(env.Use(p, 12135));
    }

    [Fact]
    public void AWingIsKeptWhereNobodyMayTeleportOrReturn()
    {
        var env = new Env();
        var p = env.Player(0, 50, out var client);
        env.World.MapFlags.Values[("test", MapFlags.NoTeleport)] = 1;
        Assert.False(env.Use(p, FlyWing));
        Assert.Equal(WarpMenu.CantTp, Assert.Single(client.Of<ZcNotifyMapinfo>()).Type);
        Assert.True(env.Use(p, ButterflyWing)); // MF_NORETURN is its own flag
        env.Clock.Advance(1000);
        env.World.MapFlags.Values[("test", MapFlags.NoReturn)] = 1;
        Assert.False(env.Use(p, ButterflyWing));
        env.World.MapFlags.Values.Clear();
        Assert.True(env.Use(p, FlyWing));
        env.Clock.Advance(1000);
        env.World.MapFlags.Values[("test", MapFlags.NoItemConsumption)] = 1;
        Assert.False(env.Use(p, RedPotion));
    }

    [Fact]
    public void NoItemWhileStunnedOrWithTheStorageOpen()
    {
        var env = new Env();
        var p = env.Player(0, 50, out var client);
        StorageState.Of(p).Open = true;
        Assert.False(env.Use(p, RedPotion));
        Assert.Single(client.Of<ZcNpcChat>()); // You cannot use this item while storage is open.
        StorageState.Of(p).Open = false;
        env.Map.Actor.Post(() => Assert.True(StatusChange.Start(env.Map, p, p, env.World.Data.StatusChanges.IdOf("SC_STUN"), 10000, 1, 0, 0, 0, 5000, ScStart.NoAvoid)));
        env.Map.Actor.Pump();
        Assert.False(env.Use(p, RedPotion));
        env.Map.Actor.Post(() => StatusChange.End(env.Map, p, env.World.Data.StatusChanges.IdOf("SC_STUN")));
        env.Map.Actor.Pump();
        Assert.True(env.Use(p, RedPotion));
    }

    // firewall.cpp:25-31 modifyDamageData: no knockback for a fire or undead target
    [Theory]
    [InlineData("PORING", true)]
    [InlineData("ZOMBIE", false)]
    [InlineData("SCORPION", false)] // fire 1
    public void TheFireWallHoldsUndeadAndFireMonsters(string mob, bool knocked)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 2, baseLv: 50, intStat: 50);
        var md = env.AddMob(mob, 12, 10);
        var blow = env.Run(() => MagicAttack.Calc(Combat.Side(p), Combat.Side(md), env.Data, new ZeroRandom(), SkillIds.MG_FIREWALL, 1, 0).Blewcount);
        Assert.Equal(knocked, blow > 0);
    }
}
