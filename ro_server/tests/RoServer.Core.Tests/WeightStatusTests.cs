// SC_WEIGHT50 / SC_WEIGHT90 (Status/WeightStatus.cs; rathena pc.cpp:3008-3052 pc_getpercentweight,
// pc_updateweightstatus, clif.cpp:3636-3640, status.cpp:3692-3697, skill.cpp:8312-8315 and 9374-9377): the thresholds,
// the icons before the weight, the regen and skill effects, and the login order of live batch 36 (ploff).
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class WeightStatusTests
{
    private const int RedPotion = 501, OrangePotion = 502; // weight 70 and 100 (db/re/item_db_usable.yml)
    private const short EfstWeight50 = 35, EfstWeight90 = 36; // EFST_WEIGHTOVER50 / EFST_WEIGHTOVER90 (status.hpp efst_type)

    private static InventoryItem Give(SkillEnv env, Player p, int itemId, int amount) => env.Run(() =>
    {
        Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = itemId, Identify = true }, amount));
        return p.Inventory.Last(i => i.NameId == itemId);
    });

    /// <summary>Red Potions to reach at least percent of the max weight.</summary>
    private static int PotionsFor(Player p, int percent) => (p.Status.MaxWeight * percent + 99) / 100 / 70 + 1;

    private static List<(short Index, bool On)> Icons(FakeClient c) => c.Sent
        .Select(x => x switch
        {
            ZcMsgStateChange3 on => ((short Index, bool On)?)(on.Index, true),
            ZcMsgStateChange off => (off.Index, false),
            _ => null,
        })
        .Where(x => x is { Index: EfstWeight50 or EfstWeight90 }).Select(x => x!.Value).ToList();

    [Fact]
    public void ThePercentageIsUint32CutToUint16()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 5, out _);
        p.Status.MaxWeight = 30000;
        p.Status.Weight = 21000;
        Assert.Equal(70, WeightStatus.Percent(p));
        Assert.Equal(10, WeightStatus.Percent(p, 3000)); // a weight of its own (buyingstore_create)
        // sd->weight below 0: (2^32 - 140) * 100 wraps to 2^32 - 14000 before the division
        p.Status.Weight = -140;
        Assert.Equal(unchecked((ushort)(4294953296u / 30000)), WeightStatus.Percent(p)); // 143165 cut to 12093
        Assert.Equal(12093, WeightStatus.Percent(p));
        p.Status.MaxWeight = 0; // max(max_weight, 1)
        Assert.Equal(51536, WeightStatus.Percent(p));
    }

    [Fact]
    public void SeventyAndNinetyPercentStartTheStatusesWithTheIconBeforeTheWeight()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 5, out var client);
        var q = env.AddPlayer(6, 5, out var near);
        Assert.Equal(70, env.Data.Battle.Get("natural_heal_weight_rate", 70)); // RENEWAL default (battle.cpp:8391)
        var below = PotionsFor(p, 70) - 2;
        var potions = Give(env, p, RedPotion, below);
        Assert.InRange(WeightStatus.Percent(p), 60, 69);
        Assert.Equal(0, WeightStatus.State(p));
        Assert.Empty(Icons(client));

        client.Sent.Clear();
        Give(env, p, RedPotion, 2);
        Assert.True(p.Sc.Has(Sc.Weight50));
        Assert.True(RegenState.Of(p).Overweight);
        // clif_updatestatus(SP_WEIGHT): the icon goes out before ZC_PAR_CHANGE
        var sent = client.Sent;
        var icon = sent.FindIndex(x => x is ZcMsgStateChange3 { Index: EfstWeight50 });
        var weight = sent.FindIndex(x => x is ZcParChange { VarId: Sp.Weight });
        Assert.True(sent.FindIndex(x => x is ZcItemPickupAck) < icon && icon < weight);
        Assert.Equal((uint)p.Id, ((ZcMsgStateChange3)sent[icon]).Aid);
        Assert.Equal([(EfstWeight50, true)], Icons(near)); // to the area (clif_status_change AREA)

        client.Sent.Clear();
        near.Sent.Clear();
        Give(env, p, RedPotion, PotionsFor(p, 90) - potions.Amount);
        Assert.Equal(2, WeightStatus.State(p));
        Assert.False(p.Sc.Has(Sc.Weight50)); // EndOnStart
        Assert.Equal([(EfstWeight50, false), (EfstWeight90, true)], Icons(client));
        Assert.Equal([(EfstWeight50, false), (EfstWeight90, true)], Icons(near));

        client.Sent.Clear();
        env.Run(() => InventoryOps.Delete(p, env.Data, potions.Index, potions.Amount - PotionsFor(p, 70))); // back to 70-89 %
        Assert.Equal(1, WeightStatus.State(p));
        Assert.Equal([(EfstWeight90, false), (EfstWeight50, true)], Icons(client));

        client.Sent.Clear();
        env.Run(() => InventoryOps.Delete(p, env.Data, potions.Index, potions.Amount));
        Assert.Equal(0, WeightStatus.State(p));
        Assert.False(RegenState.Of(p).Overweight);
        Assert.Equal([(EfstWeight50, false)], Icons(client)); // only the running one ends with an icon
        _ = q;
    }

    [Fact]
    public void AStrongerCharacterGoesBackUnderWhenTheMaxWeightGrows()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 5, out var client);
        Give(env, p, RedPotion, PotionsFor(p, 70));
        Assert.Equal(1, WeightStatus.State(p));
        client.Sent.Clear();
        p.Character.Str = 99; // status_calc_pc -> status_calc_weight: SP_MAXWEIGHT, then pc_updateweightstatus
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Equal(0, WeightStatus.State(p));
        var max = client.Sent.FindIndex(x => x is ZcParChange { VarId: Sp.MaxWeight });
        var off = client.Sent.FindIndex(x => x is ZcMsgStateChange { Index: EfstWeight50, State: 0 });
        Assert.True(max >= 0 && max < off);
    }

    [Fact]
    public void OverweightStopsNaturalRegenAndNinetyPercentFailsSkills()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 5, out var client, job: 4 /* JOB_ACOLYTE */, baseLv: 50, intStat: 50);
        env.Learn(p, SkillIds.AL_HEAL, 10);
        var heal = env.Data.Skills.Get(SkillIds.AL_HEAL)!;
        Give(env, p, RedPotion, PotionsFor(p, 70));
        p.Character.Hp = 10;
        env.Run(() => NaturalHeal.Timer(env.Map, 100_000));
        env.Run(() => NaturalHeal.Timer(env.Map, 120_000));
        Assert.Equal(10, p.Character.Hp); // regen.state.overweight: no natural HP regen
        Assert.True(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, heal, 1))); // SC_WEIGHT50 does not stop skills
        Assert.Equal(SkillFail.Level, env.Run(() => UnitSkill.StateFail(env.Map, p, 6))); // ST_RECOVER_WEIGHT_RATE

        Give(env, p, RedPotion, PotionsFor(p, 90) - p.Inventory.Single(i => i.NameId == RedPotion).Amount);
        Assert.True(p.Sc.Has(Sc.Weight90));
        client.Sent.Clear();
        Assert.False(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, heal, 1)));
        Assert.False(env.Run(() => UnitSkill.CheckCastEnd(env.Map, p, heal, 1)));
        var fails = client.Of<ZcAckTouseskill>().ToList();
        Assert.Equal(2, fails.Count);
        Assert.All(fails, f => Assert.Equal(((ushort)SkillIds.AL_HEAL, (byte)SkillFail.WeightOver), (f.SkillId, f.Cause)));

        var potions = p.Inventory.Single(i => i.NameId == RedPotion);
        env.Run(() => InventoryOps.Delete(p, env.Data, potions.Index, potions.Amount));
        env.Run(() => NaturalHeal.Timer(env.Map, 140_000));
        Assert.True(p.Character.Hp > 10); // regen again
    }

    [Fact]
    public void NinetyPercentStopsTheRunningAttack()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 5, out _);
        var md = env.AddMob("PORING", 6, 5);
        env.Run(() => RoServer.Core.Battle.Combat.SetTarget(env.Map, p, md.Id));
        Assert.Equal(md.Id, p.Target);
        Give(env, p, RedPotion, PotionsFor(p, 90));
        Assert.True(p.Sc.Has(Sc.Weight90));
        Assert.Equal(0, p.Target); // StopAttacking (unit_stop_attack)
    }

    [Fact]
    public void ADeadPlayerGetsNoStatusButTheRegenFlag()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 5, out var client);
        p.Character.Hp = 0; // status_isdead: hp == 0
        Give(env, p, RedPotion, PotionsFor(p, 90));
        Assert.Equal(0, WeightStatus.State(p));
        Assert.True(RegenState.Of(p).Overweight);
        Assert.Empty(Icons(client));
        p.Character.Hp = 1; // the next weight change starts it (old 0 != new 2)
        Give(env, p, RedPotion, 1);
        Assert.Equal(2, WeightStatus.State(p));
    }

    [Fact]
    public void PartyBoundItemsAtLoginSendTheNinetyIconOnAndOffLikeRathena()
    {
        // live batch 36 ploff: two party-bound stacks deleted at login with no party; rAthena's uint32 weight goes below
        // 0 (pc.cpp:6113), the first status_calc_pc's status_calc_weight sees the new max weight and starts SC_WEIGHT90
        // (status.cpp:3693-3697), the status_calc_weight of intif.cpp:3506 counts the real weight and ends it before
        // sending it (clif.cpp:3638-3640)
        var env = new SkillEnv();
        var q = env.AddPlayer(10, 10, out var near);
        var row = new CharacterRow
        {
            CharId = 1_637_001, AccountId = 2_637_001, Name = "Ploff", LastMap = "test", LastX = 11, LastY = 10, BaseLevel = 10,
            Hp = 100, MaxHp = 100, InventorySlots = 100, Str = 1,
        };
        var client = new FakeClient();
        var p = new Player(client, row.AccountId, 0, row) { PendingMap = env.Map };
        p.Inventory.Add(new InventoryItem { Index = 0, NameId = RedPotion, Amount = 5 });
        p.Inventory.Add(new InventoryItem { Index = 1, NameId = RedPotion, Amount = 2, Bound = 3 });
        p.Inventory.Add(new InventoryItem { Index = 2, NameId = OrangePotion, Amount = 1, Bound = 3 });
        near.Sent.Clear();
        EnterSequence.InventoryReceived(p, env.Data); // off the map queue, as MapServer.OnEnter runs it

        var sent = client.Sent;
        var weights = sent.OfType<ZcParChange>().Where(x => x.VarId == Sp.Weight).Select(x => x.Count).ToList();
        Assert.Equal([-140, -240, 350], weights);
        int At(Func<IPacket, bool> f) => sent.FindIndex(x => f(x));
        var secondDelete = sent.FindLastIndex(x => x is ZcDeleteItemFromBody);
        var maxWeight = At(x => x is ZcParChange { VarId: Sp.MaxWeight });
        var on = At(x => x is ZcMsgStateChange3 { Index: EfstWeight90 });
        var off = At(x => x is ZcMsgStateChange { Index: EfstWeight90, State: 0 });
        var real = At(x => x is ZcParChange { VarId: Sp.Weight, Count: 350 });
        Assert.True(secondDelete < maxWeight && maxWeight < on && on < off && off < real, string.Join(" ", sent.Select(x => x.GetType().Name)));
        Assert.Equal([(EfstWeight90, true), (EfstWeight90, false)], Icons(client)); // nothing at the deletes (hp still 0)
        Assert.Equal(0, WeightStatus.State(p));
        Assert.False(RegenState.Of(p).Overweight);

        env.Run(() => { }); // the area part waits on the map queue
        Assert.Equal([(EfstWeight90, true), (EfstWeight90, false)], Icons(near));
        _ = q;
    }

    /// <summary>
    /// status_calc_regen_rate (status.cpp:5429-5436) decides SC_TENSIONRELAX against the overweight flag when the rates are
    /// calculated, and the end of the status sets the flag back (13810-13812). A second calculation while still at 70%
    /// gives the 3x HP regen, as in rathena.
    /// </summary>
    [Fact]
    public void TensionRelaxIsDecidedWhenTheRegenRatesAreCalculated()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 5, out _);
        var db = env.Data.StatusChanges;
        int RateHp() => NaturalHeal.Rates(p, db, (1, 1, 0, 0)).RateHp;
        void Relax() => env.Run(() => StatusChange.Start(env.Map, p, p, LordKnightSc.TensionRelax, 10000, 1, 0, 0, 0, 0, ScStart.NoAvoid));
        Assert.True(StatusChange.CalcsRegen(db.Get(LordKnightSc.TensionRelax)));
        Assert.False(StatusChange.CalcsRegen(db.Get(Sc.Weight50)));

        // no weight: +200 to the HP rate
        Relax();
        Assert.True(RegenState.Of(p).RelaxHp);
        Assert.Equal(300, RateHp());
        // overweight while relaxing: pc_updateweightstatus sets the flag, SC_WEIGHT50 has no CalcFlags, the rate stays
        var potions = Give(env, p, RedPotion, PotionsFor(p, 70));
        Assert.True(p.Sc.Has(Sc.Weight50));
        Assert.True(RegenState.Of(p).Overweight);
        Assert.Equal(300, RateHp());
        // the next status_calc_pc clears the flag and gives 1x
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.False(RegenState.Of(p).Overweight);
        Assert.Equal(100, RateHp());
        // and the one after that gives 3x although the weight is still over 70%
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.False(RegenState.Of(p).Overweight);
        Assert.Equal(300, RateHp());
        // the end of SC_TENSIONRELAX puts the flag back
        env.Run(() => StatusChange.End(env.Map, p, LordKnightSc.TensionRelax));
        Assert.True(RegenState.Of(p).Overweight);
        Assert.False(RegenState.Of(p).RelaxHp);
        Assert.Equal(100, RateHp());
        // starting it while overweight clears the flag at once (1x)
        Relax();
        Assert.False(RegenState.Of(p).Overweight);
        Assert.Equal(100, RateHp());
        env.Run(() => StatusChange.End(env.Map, p, LordKnightSc.TensionRelax));
        env.Run(() => InventoryOps.Delete(p, env.Data, potions.Index, potions.Amount));
        Assert.False(RegenState.Of(p).Overweight);
    }

    private sealed class FailingStore : IEconomyStore
    {
        public void Commit(IReadOnlyList<Player> players) => throw new InvalidOperationException("db down");
    }

    /// <summary>
    /// A rolled-back economy change (Items/EconomyCommit.cs) puts the old weight back; the SC_WEIGHT50 it started is ended
    /// by WeightStatus.Resync. The icon went to the players around at once (only the subject's own packets are held), so
    /// they need the end; without it the status would stay on with the old weight. rathena has no rollback.
    /// </summary>
    [Fact]
    public void ARolledBackChangeEndsTheStatusItStarted()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(5, 5, out var client);
        env.AddPlayer(6, 5, out var near);
        var potions = PotionsFor(p, 70);
        var ok = env.Run(() => EconomyCommit.Run(new FailingStore(), [p], () =>
            InventoryOps.Add(p, env.Data, new InventoryItem { NameId = RedPotion, Identify = true }, potions) == AddItemResult.Success));
        Assert.False(ok);
        Assert.Equal(0, p.Status.Weight);
        Assert.False(p.Sc.Has(Sc.Weight50));
        Assert.False(RegenState.Of(p).Overweight);
        Assert.Equal([(EfstWeight50, true), (EfstWeight50, false)], Icons(near));
        Assert.Equal([(EfstWeight50, false)], Icons(client)); // the start was held and dropped

        // a rolled-back change that leaves the state as it was sends nothing
        near.Sent.Clear();
        client.Sent.Clear();
        env.Run(() => EconomyCommit.Run(new FailingStore(), [p], () =>
            InventoryOps.Add(p, env.Data, new InventoryItem { NameId = RedPotion, Identify = true }, 1) == AddItemResult.Success));
        Assert.Empty(Icons(near));
        Assert.Empty(Icons(client));
    }
}
