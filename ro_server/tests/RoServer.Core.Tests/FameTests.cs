using System.Reflection;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Social;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// Fame points and the fame lists (Social/FameLists.cs, Social/Fame.cs) and what a place on a list does. Expected
/// values follow rathena 1c33058: char_mapif.cpp:1112-1162, pc.cpp:1079-1131, skill.cpp:13291-13332,
/// status.cpp:3529, 3580, 4004-4011, pc.cpp:2753-2780, 9440-9441, 10700-10729, clif.cpp:20095-20302.
/// </summary>
public sealed class FameTests
{
    private const short JobBlacksmith = 10, JobAlchemist = 18, JobTaekwon = 4046, JobStarGladiator = 4047, JobKnight = 7;
    private const int StarCrumb = 1000, RedSlimPotion = 545, RedPotion = 501;
    private static int _nextAid = 2_700_000;

    private sealed class Env
    {
        public GameWorld World { get; }
        public MapInstance Map { get; }
        public GameData Data => World.Data;

        public Env()
        {
            var data = SkillData_.Data(new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) });
            World = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
            Map = World.Map("test")!;
            Map.Random = new SeededRandom(1);
            Map.Actor.Pump();
        }

        public void Run(Action a) { Map.Actor.Post(a); Map.Actor.Pump(); }

        public T Run<T>(Func<T> f) { T r = default!; Run(() => { r = f(); }); return r; }

        /// <summary>Ten others with more points take the whole list (chmapif_parse_updfamelist).</summary>
        public void PushOut(FameRank type)
        {
            for (var i = 0; i < FameLists.MaxFameList; i++) World.Fame.Update(900_000 + i, 1_000_000 + i, type, "top" + i);
        }

        public Player Add(short job, int baseLv = 99, int fame = 0)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "F" + aid, Class = job, BaseLevel = (short)baseLv, JobLevel = 50,
                LastMap = "test", LastX = 10, LastY = 10, Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1, Fame = fame,
            };
            var client = new FakeClient();
            var p = new Player(client, aid, 0, row);
            if (job != 0) p.Skills[SkillIds.NV_BASIC] = 9;
            Assert.True(World.TryAddOnline(p));
            Run(() => Map.Add(p));
            p.Status = Data.Status.Calc(p);
            return p;
        }
    }

    private static FakeClient Client(Player p) => (FakeClient)p.Client;

    private static FameLists Lists(GameData data)
    {
        var l = new FameLists();
        l.Configure(data.Jobs);
        return l;
    }

    // ---- the lists (char.cpp:2008-2064, char_mapif.cpp:1112-1162) ----

    [Fact]
    public void LoadKeepsTheTenBestOfTheListedClassesWithPoints()
    {
        var data = SkillData_.Data();
        var lists = Lists(data);
        var rows = new List<FameRow>();
        for (var i = 1; i <= 12; i++) rows.Add(new FameRow(100 + i, i * 10, "smith" + i, i % 2 == 0 ? JobBlacksmith : 4011)); // Whitesmith counts too
        rows.Add(new FameRow(200, 999, "zero-fame-taekwon", JobTaekwon) with { Fame = 0 }); // fame > 0 only
        rows.Add(new FameRow(201, 5000, "knight", JobKnight)); // not a listed class
        rows.Add(new FameRow(202, 7, "tk", JobTaekwon));
        rows.Add(new FameRow(203, 7, "tk2", 4239 /* not JOB_BABY_TAEKWON: unknown class */));
        lists.Load(rows);

        var smiths = lists.Snapshot(FameRank.Blacksmith);
        Assert.Equal(Enumerable.Range(3, 10).Reverse().Select(i => 100 + i), smiths.Select(e => e.CharId)); // 120 .. 30 points
        Assert.Equal(120, smiths[0].Fame);
        Assert.Equal("smith12", smiths[0].Name);
        Assert.All(lists.Snapshot(FameRank.Alchemist), e => Assert.Equal(0, e.CharId));
        Assert.Equal([202, 0], lists.Snapshot(FameRank.Taekwon).Take(2).Select(e => e.CharId));
        Assert.Equal(1, lists.Rank(112, FameRank.Blacksmith));
        Assert.Equal(10, lists.Rank(103, FameRank.Blacksmith));
        Assert.Equal(0, lists.Rank(102, FameRank.Blacksmith)); // 11th
        Assert.Equal(0, lists.Rank(112, FameRank.Alchemist)); // pc_famerank looks at one list only
        Assert.All(lists.Snapshot(FameRank.Killer), e => Assert.Equal(0, e.CharId)); // RANK_KILLER: no list
    }

    [Fact]
    public void UpdateMovesAPlayerTheWayCharMapifDoes()
    {
        var lists = Lists(SkillData_.Data());
        lists.Load(Enumerable.Range(1, 10).Select(i => new FameRow(i, 100 - i * 5, "c" + i, JobAlchemist))); // 95, 90, ... 50
        // not on the list and not enough to get on it
        lists.Update(50, 10, FameRank.Alchemist, "low");
        Assert.Equal(0, lists.Rank(50, FameRank.Alchemist));
        // a new ranker goes in before the first place with <= points; the last one drops out
        lists.Update(51, 92, FameRank.Alchemist, "new");
        Assert.Equal(2, lists.Rank(51, FameRank.Alchemist));
        Assert.Equal(0, lists.Rank(10, FameRank.Alchemist));
        Assert.Equal("new", lists.Snapshot(FameRank.Alchemist)[1].Name);
        // same place: only the points change
        lists.Update(51, 93, FameRank.Alchemist, "new");
        Assert.Equal((2, 93), (lists.Rank(51, FameRank.Alchemist), lists.Snapshot(FameRank.Alchemist)[1].Fame));
        // a ranker moving up
        lists.Update(9, 200, FameRank.Alchemist, "c9");
        Assert.Equal(1, lists.Rank(9, FameRank.Alchemist));
        Assert.Equal(2, lists.Rank(1, FameRank.Alchemist));
        // rathena's quirk when points drop: ARR_MOVE to the first place with <= points leaves that one above
        var before = lists.Snapshot(FameRank.Alchemist).Select(e => (e.CharId, e.Fame)).ToList(); // 9:200 1:95 51:93 2:90 3:85 ...
        lists.Update(1, 86, FameRank.Alchemist, "c1");
        var after = lists.Snapshot(FameRank.Alchemist);
        Assert.Equal([9, 51, 2, 3, 1], after.Take(5).Select(e => e.CharId)); // 3 (85) moved up past 1 (86)
        Assert.Equal(86, after[4].Fame);
        _ = before;
        // dropping to 0 keeps the ranker until the next rebuild; RANK_KILLER is ignored
        lists.Update(9, 0, FameRank.Alchemist, "c9");
        Assert.Equal(10, lists.Rank(9, FameRank.Alchemist));
        lists.Update(77, 1000, FameRank.Killer, "pk");
        Assert.Equal(0, lists.Rank(77, FameRank.Killer));
    }

    private sealed class FakeStore(List<FameRow> rows) : IFameStore
    {
        public Task<IReadOnlyList<FameRow>> ReadAsync() => Task.FromResult<IReadOnlyList<FameRow>>(rows.ToList());
    }

    [Fact]
    public async Task RebuildReadsTheTableAndLaysTheUnsavedChangesOver()
    {
        var data = SkillData_.Data();
        var rows = new List<FameRow> { new(1, 50, "tk1", JobTaekwon), new(2, 40, "tk2", JobTaekwon) };
        var lists = Lists(data);
        lists.Store = new FakeStore(rows);
        lists.Load(rows);
        rows.Add(new FameRow(3, 45, "tk3", JobTaekwon)); // saved by someone in the meantime
        lists.Note(1, 50, JobStarGladiator, "tk1"); // a job change not saved yet: off the Taekwon list
        await lists.Rebuild();
        Assert.Equal([3, 2, 0], lists.Snapshot(FameRank.Taekwon).Take(3).Select(e => e.CharId));
    }

    // ---- pc_addfame (pc.cpp:1079-1097) and clif_update_rankingpoint (clif.cpp:20288-20302) ----

    [Fact]
    public void AddFameCapsTellsTheClientAndUpdatesTheList()
    {
        var env = new Env();
        var smith = env.Add(JobBlacksmith);
        Assert.True(Fame.AddFame(smith, env.Data, 25));
        Assert.Equal(25, smith.Character.Fame);
        var pkt = Client(smith).Of<ZcUpdateRankingPoint>().Single();
        Assert.Equal((0, 25u, 25u), (pkt.Type, pkt.Points, pkt.PointsTotal));
        Assert.Equal(1, env.World.Fame.Rank(smith.CharId, FameRank.Blacksmith));
        Assert.True(Fame.AddFame(smith, env.Data, -100)); // capped at 0
        Assert.Equal(0, smith.Character.Fame);
        Assert.Equal(unchecked((uint)-100), Client(smith).Of<ZcUpdateRankingPoint>().Last().Points);
        var knight = env.Add(JobKnight);
        Assert.False(Fame.AddFame(knight, env.Data, 10)); // "Trying to add fame to class"
        Assert.Equal(0, knight.Character.Fame);
        var tk = env.Add(JobTaekwon);
        Assert.True(Fame.AddFame(tk, env.Data, FameLists.MaxFame));
        Assert.True(Fame.AddFame(tk, env.Data, 5));
        Assert.Equal(FameLists.MaxFame, tk.Character.Fame);
        Assert.Equal(2, Client(tk).Of<ZcUpdateRankingPoint>().Last().Type);
    }

    [Fact]
    public async Task JobChangeOfARankerRebuildsTheLists()
    {
        var env = new Env();
        var tk = env.Add(JobTaekwon, fame: 0);
        Fame.AddFame(tk, env.Data, 30);
        Assert.Equal(1, env.World.Fame.Rank(tk.CharId, FameRank.Taekwon));
        env.Run(() => SkillTree.JobChange(env.Map, tk, env.Data, JobStarGladiator, -1));
        await env.World.Fame.LastRebuild;
        Assert.Equal(0, env.World.Fame.Rank(tk.CharId, FameRank.Taekwon)); // chrif_buildfamelist: not a Taekwon any more
        Assert.Equal(30, tk.Character.Fame); // the points stay
    }

    // ---- where points come from ----

    private static InventoryItem Give(Env env, Player p, int nameId, int amount = 1)
    {
        var it = new InventoryItem { Index = p.Inventory.Count == 0 ? 0 : p.Inventory.Max(i => i.Index) + 1, NameId = nameId, Amount = amount, Identify = true };
        p.Inventory.Add(it);
        return it;
    }

    private static ProduceEntry Recipe(GameData data, Func<ProduceEntry, bool> pick) => data.Produce.All.First(pick);

    [Fact]
    public void ForgingALevel3WeaponWithThreeIngredientsGivesFame()
    {
        var env = new Env();
        var smith = env.Add(JobBlacksmith);
        bool IsWeapon(ProduceEntry r, int lv) => env.Data.Items.Get(r.NameId) is { Type: ItemType.Weapon } d && d.WeaponLevel == lv
            && r.ReqSkill is SkillIds.BS_DAGGER or SkillIds.BS_SWORD or SkillIds.BS_TWOHANDSWORD or SkillIds.BS_AXE or SkillIds.BS_MACE
                or SkillIds.BS_KNUCKLE or SkillIds.BS_SPEAR;
        foreach (var (lv, expected) in new[] { (1, 0), (3, 10) })
        {
            var r = Recipe(env.Data, x => IsWeapon(x, lv));
            smith.Character.Fame = 0;
            foreach (var (id, amount) in r.Materials) Give(env, smith, id, amount);
            Give(env, smith, StarCrumb, 3);
            smith.Status = env.Data.Status.Calc(smith);
            smith.Status.Dex = 5000; // make_per far above 10000: always forged
            var ok = false;
            env.Run(() => ok = ProduceMix.Produce(env.Map, smith, 0, r.NameId, StarCrumb, StarCrumb, StarCrumb, 1, r.Id));
            Assert.True(ok);
            Assert.Equal(expected, smith.Character.Fame); // fame_forge 10 only for weapon level 3 (skill.cpp:13291)
            var made = smith.Inventory.Last(i => i.NameId == r.NameId); // whose it is, and three Star Crumbs (skill.cpp:13242-13246)
            Assert.Equal((0x00FF, 3 * 5 << 8), (made.Cards[0], made.Cards[1]));
            Assert.Equal((smith.CharId & 0xFFFF, smith.CharId >> 16), (made.Cards[2], made.Cards[3]));
        }
    }

    [Fact]
    public void CondensedPotionsInARowGiveFameAt3_5_7_And10()
    {
        var env = new Env();
        var chemist = env.Add(JobAlchemist);
        var r = Recipe(env.Data, x => x.NameId == RedSlimPotion);
        foreach (var (id, amount) in r.Materials) Give(env, chemist, id, amount * 10);
        chemist.Status = env.Data.Status.Calc(chemist);
        chemist.Status.Int = chemist.Status.Dex = chemist.Status.Luk = 5000;
        // AM_TWILIGHT1 makes several at once: 10 in a row = 1 + 3 + 10 + 50 points, and the counter starts again
        env.Run(() => ProduceMix.Produce(env.Map, chemist, SkillIds.AM_TWILIGHT1, RedSlimPotion, 0, 0, 0, 10, r.Id));
        Assert.Equal(new[] { 0x00FE, 0, chemist.CharId & 0xFFFF, chemist.CharId >> 16 }, chemist.Inventory.Single(i => i.NameId == RedSlimPotion).Cards);
        Assert.Equal(64, chemist.Character.Fame);
        Assert.Equal(0, chemist.SkillState.PotionSuccessCounter);
        Assert.Equal(64u, Client(chemist).Of<ZcUpdateRankingPoint>().Single().Points); // one pc_addfame for the batch
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 25)]
    [InlineData(3, 1000)]
    public void RefiningOnesOwnForgedWeaponGivesFameByWeaponLevel(int wlv, int expected)
    {
        var env = new Env();
        var smith = env.Add(JobBlacksmith);
        int[] Cards(int charId) => [0x00FF, 0, charId & 0xFFFF, (charId >> 16) & 0xFFFF];
        Fame.RefinedOwnForge(smith, env.Data, Cards(smith.CharId + 1), wlv); // someone else's weapon
        Assert.Equal(0, smith.Character.Fame);
        Fame.RefinedOwnForge(smith, env.Data, Cards(smith.CharId), wlv);
        Assert.Equal(expected, smith.Character.Fame);
    }

    // ---- what a place on the list does ----

    [Fact]
    public void ATaekwonRankerOfLevel90HasTripleHpAndSp()
    {
        var env = new Env();
        var tk = env.Add(JobTaekwon);
        var low = env.Add(JobTaekwon, baseLv: 89);
        var before = (tk.Status.MaxHp, tk.Status.MaxSp);
        Fame.AddFame(tk, env.Data, 10);
        Fame.AddFame(low, env.Data, 10);
        Assert.True(Fame.IsTaekwonRanker(tk, env.Data));
        Assert.False(Fame.IsTaekwonRanker(low, env.Data)); // taekwon_ranker_min_lv 90
        var after = env.Data.Status.Calc(tk);
        Assert.InRange(after.MaxHp, before.MaxHp * 3 - 3, before.MaxHp * 3 + 3); // dmax *= 3 before the fixed bonuses
        Assert.InRange(after.MaxSp, before.MaxSp * 3 - 3, before.MaxSp * 3 + 3);
    }

    [Fact]
    public void ATaekwonRankerWithNoPointsLeftHasTheWholeTreeAtItsMaximum()
    {
        var env = new Env();
        var tk = env.Add(JobTaekwon);
        tk.Skills[TaekwonSkills.TK_RUN] = 1;
        tk.Character.SkillPoint = 1;
        Fame.AddFame(tk, env.Data, 10);
        env.Run(() => SkillTree.Calc(tk, env.Data));
        Assert.Equal(1, SkillTree.Check(tk, TaekwonSkills.TK_RUN)); // skill points left: no bonus tree
        tk.Character.SkillPoint = 0;
        env.Run(() => SkillTree.Calc(tk, env.Data));
        var max = env.Data.SkillTree.MaxLevel(TaekwonSkills.TK_RUN, JobTaekwon, env.Data.Skills);
        Assert.Equal(max, SkillTree.Check(tk, TaekwonSkills.TK_RUN)); // SKILL_FLAG_REPLACED_LV_0 + 1
        Assert.Equal(1, tk.Skills[TaekwonSkills.TK_RUN]); // the saved level stays
        Assert.Equal(env.Data.SkillTree.MaxLevel(TaekwonSkills.TK_STORMKICK, JobTaekwon, env.Data.Skills),
            SkillTree.Check(tk, TaekwonSkills.TK_STORMKICK)); // never learned: SKILL_FLAG_TEMPORARY
        Assert.False(tk.Skills.ContainsKey(TaekwonSkills.TK_STORMKICK));
        Assert.Equal(0, env.Run(() => SkillTree.ResetSkill(env.Map, tk, env.Data))); // pc.cpp:9440-9441
        // off the list: back to the learned levels
        env.PushOut(FameRank.Taekwon);
        env.Run(() => SkillTree.Calc(tk, env.Data));
        Assert.Equal(1, SkillTree.Check(tk, TaekwonSkills.TK_RUN));
        Assert.Equal(0, SkillTree.Check(tk, TaekwonSkills.TK_STORMKICK));
    }

    [Fact]
    public void ARankedSmithsForgedWeaponHits10Harder()
    {
        var env = new Env();
        var smith = env.Add(JobBlacksmith);
        var knight = env.Add(JobKnight);
        var cid = smith.CharId;
        var weapon = Give(env, knight, 1201); // Knife
        weapon.Cards = [0x00FF, (3 * 5 << 8), cid & 0xFFFF, (cid >> 16) & 0xFFFF]; // three Star Crumbs: star 15 -> 40
        Assert.True(env.Run(() => InventoryOps.Equip(knight, env.Data, weapon.Index, (uint)EquipPos.HandR)));
        Assert.Equal(40, env.Data.Status.Calc(knight).Rhw.Star);
        Fame.AddFame(smith, env.Data, 10);
        Assert.Equal(50, env.Data.Status.Calc(knight).Rhw.Star); // status.cpp:4007-4008
    }

    [Fact]
    public void ARankedAlchemistsPotionHealsHalfAgainAndSoulLinkedRoguesTwiceThat()
    {
        var env = new Env();
        var p = env.Add(17); // Rogue
        var flag = typeof(ItemUse).GetField("_potionFlag", BindingFlags.NonPublic | BindingFlags.Static)!;
        int Heal(int potionFlag) => env.Run(() =>
        {
            p.Character.Hp = 1;
            flag.SetValue(null, potionFlag);
            try { return ItemUse.ItemHeal(env.Map, p, RedPotion, 100, 0); }
            finally { flag.SetValue(null, 0); }
        });
        var bonus = Heal(0); // 100 HP at bonus% (100 + VIT * 2 ...)
        var ranked = bonus + bonus * 50 / 100;
        Assert.Equal(ranked, Heal(2)); // pc.cpp:10700-10702
        Assert.True(env.Run(() => StatusChange.Start(env.Map, p, p, TaekwonSc.Spirit, 10000, 1, SoulLinkerSkills.SL_ROGUE, 0, 0, 60_000, ScStart.NoAvoid)));
        Assert.Equal(ranked * 2, Heal(2)); // SL_ROGUE: +100% more to HP (pc.cpp:10703-10704)
    }

    [Fact]
    public void ARankedTaekwonKeepsTheKickWindowOpen()
    {
        var env = new Env();
        var tk = env.Add(JobTaekwon);
        env.Run(() => TaekwonSkills.StartKickWindow(env.Map, tk, TaekwonSkills.TK_STORMKICK, 0, 2, 3000));
        Fame.AddFame(tk, env.Data, 10);
        Assert.True(env.Run(() => TaekwonSkills.EndsKickWindow(env.Map, tk, TaekwonSkills.TK_STORMKICK)));
        var combo = tk.Sc.Get(MonkSc.Combo);
        Assert.NotNull(combo); // extended, not cancelled (skill.cpp:2416-2422)
        Assert.Equal((TaekwonSkills.TK_STORMKICK, TaekwonSkills.TK_STORMKICK), (combo!.Val1, combo.Val3));
        env.PushOut(FameRank.Taekwon);
        Assert.True(env.Run(() => TaekwonSkills.EndsKickWindow(env.Map, tk, TaekwonSkills.TK_STORMKICK)));
        Assert.Null(tk.Sc.Get(MonkSc.Combo)); // unit_cancel_combo
    }

    // ---- packets (clif.cpp:20095-20302) ----

    [Fact]
    public void RankingPacketsHaveRathenasLayout()
    {
        var env = new Env();
        var smith = env.Add(JobBlacksmith);
        Fame.AddFame(smith, env.Data, 0x01020304);
        var knight = env.Add(JobKnight);
        knight.Character.Fame = 77; // not a fame class: mypoints 0
        var bytes = Fame.RankList(smith, env.Data, env.World.Fame, FameRank.Blacksmith).Encode();
        Assert.Equal(88, bytes.Length);
        Assert.Equal(new byte[] { 0xf6, 0x0a, 0, 0 }, bytes[..4]); // 0x0af6, type 0
        Assert.Equal(smith.CharId, BitConverter.ToInt32(bytes, 4)); // CIDs[0]
        Assert.Equal(0, BitConverter.ToInt32(bytes, 8)); // CIDs[1]: empty
        Assert.Equal(0x01020304, BitConverter.ToInt32(bytes, 44)); // points[0]
        Assert.Equal(0x01020304, BitConverter.ToInt32(bytes, 84)); // mypoints
        Assert.Equal(0u, Fame.RankList(knight, env.Data, env.World.Fame, FameRank.Blacksmith).Mypoints);
        var killer = Fame.RankList(smith, env.Data, env.World.Fame, FameRank.Killer);
        Assert.Equal(3, killer.Type);
        Assert.All(killer.Cids, c => Assert.Equal(0u, c.Value));

        var point = new ZcUpdateRankingPoint { Type = 2, Points = 1, PointsTotal = 0x0a0b0c0d }.Encode();
        Assert.Equal(new byte[] { 0x7e, 0x09, 2, 0, 1, 0, 0, 0, 0x0d, 0x0c, 0x0b, 0x0a }, point);
        var req = CzReqRanking.Decode([0x7c, 0x09, 1, 0]);
        Assert.Equal(1, req.Type);
        var name = new ZcAckReqnameBygid2 { Flag = 3, Cid = 5, Name = "abc"u8.ToArray() }.Encode();
        Assert.Equal(32, name.Length);
        Assert.Equal(new byte[] { 0xf7, 0x0a, 3, 0, 5, 0, 0, 0, (byte)'a' }, name[..9]);
        Assert.Equal(6, new CzReqnameBygid2 { Cid = 9 }.Encode().Length);
        Assert.Equal(0x0369, CzReqnameBygid2.PacketId);
    }

    [Fact]
    public void RequestRankingAnswersTypes0To3Only()
    {
        var env = new Env();
        var tk = env.Add(JobTaekwon);
        Fame.RequestRanking(tk, env.Data, env.World.Fame, 2);
        Fame.RequestRanking(tk, env.Data, env.World.Fame, 4);
        Assert.Equal(2, Client(tk).Of<ZcAckRanking2>().Single().Type);
    }
}
