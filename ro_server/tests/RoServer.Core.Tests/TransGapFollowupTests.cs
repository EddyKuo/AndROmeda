using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Social;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Follow-ups of the transcendent skills: Energy Coat on reflected magic, Hermode and allied guilds, The Lovers on
/// monsters, the Netherworld trap's HP and GvG rule, Ganbantein's effect, ML_SPIRALPIERCE.</summary>
public sealed class TransGapFollowupTests
{
    /// <summary>A map in a GameWorld (map flags, guilds, unit_warp) with the skill data.</summary>
    private sealed class WorldEnv
    {
        private static int _nextAid = 2_750_000;
        private int _nextMobId = 125_000_000;

        public WorldEnv()
        {
            Data = SkillData_.Data(new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) });
            World = new GameWorld(Data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
            Map = World.Map("test")!;
            Map.Random = new SeededRandom(3);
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

        public void Run(Action a) => Run(() => { a(); return 0; });

        public Player AddPlayer(int x, int y, short job, out FakeClient client)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            client = new FakeClient();
            var row = new CharacterRow
            {
                CharId = aid - 2_000_000, AccountId = aid, Name = "W" + aid, Class = job, BaseLevel = 99, JobLevel = 50,
                LastMap = "test", LastX = (short)x, LastY = (short)y, InventorySlots = 100, Str = 1, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1,
            };
            var p = new Player(client, aid, 0, row);
            p.Skills[SkillIds.NV_BASIC] = 9;
            p.Status = Data.Status.Calc(p);
            row.MaxHp = row.Hp = p.Status.MaxHp;
            row.MaxSp = row.Sp = p.Status.MaxSp;
            Assert.True(World.TryAddOnline(p));
            Run(() => Map.Add(p));
            return p;
        }

        public Mob AddMob(string aegis, int x, int y)
        {
            var data = Data.Mobs.Get(aegis)!;
            var md = new Mob(_nextMobId++, data, null, data.Name, -1, x, y);
            Assert.Equal(0, Run(() => Spawner.Spawn(Map, md)));
            return md;
        }
    }

    private static int Ratio(Unit src, Unit target, int skillId, int lv)
    {
        var r = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(src), Combat.Side(target), lv, ref r, 0);
        return r;
    }

    [Fact]
    public void EnergyCoatCutsReflectedMagic()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(10, 10, out _, job: 2, baseLv: 99, intStat: 99);
        var reflector = env.AddPlayer(12, 10, out _, job: 2, baseLv: 99);
        var dmg = new SkillDamage(1000, 0, DamageType.Normal, DamageLevel.None, 1, 0, 0, 0x02);
        var plain = env.Run(() => MagicReflect.Damage(env.Map, reflector, caster, dmg, SkillIds.MG_FIREBOLT, 1, 1)).Damage1;
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, caster, caster, ElementalMasterSc.EnergyCoat, 100, 1, 60_000)));
        caster.Character.Sp = caster.Character.MaxSp; // full SP: the 80-99% band, 30% less
        var spBefore = caster.Character.Sp;
        var coated = env.Run(() => MagicReflect.Damage(env.Map, reflector, caster, dmg, SkillIds.MG_FIREBOLT, 1, 1)).Damage1;
        Assert.Equal(plain - plain * 30 / 100, coated);
        Assert.True(caster.Character.Sp < spBefore); // each hit costs SP
    }

    [Fact]
    public async Task HermodeReachesAlliedGuilds()
    {
        var env = new WorldEnv();
        var clown = env.AddPlayer(10, 10, 4020, out _);
        var ally = env.AddPlayer(12, 10, 0, out _);
        var other = env.AddPlayer(11, 11, 0, out _);
        var names = new Dictionary<int, Player> { [clown.CharId] = clown, [ally.CharId] = ally, [other.CharId] = other };
        var store = new MemoryGuildStore
        {
            CharLookup = cid => names.TryGetValue(cid, out var x) ? new GuildLoad.MemberChar(cid, x.Character.Name, 0, 0, 0, 5, 50, 0) : null,
        };
        env.World.Guilds.Store = store;
        async Task<int> Make(string name, Player master, int allyId)
        {
            var g = new Guild { Name = name, Master = master.Character.Name };
            g.Members[0].AccountId = master.AccountId; g.Members[0].CharId = master.CharId; g.Members[0].Position = 0;
            g.Positions[0].Name = "Master";
            if (allyId != 0) { g.Alliances[0].GuildId = allyId; g.Alliances[0].Opposition = 0; g.Alliances[0].Name = "Ally"; }
            var id = await store.CreateAsync(GuildSnapshot.Of(g));
            master.Character.GuildId = id;
            await env.World.Guilds.MemberJoinedAsync(master);
            return id;
        }
        var allyGuild = await Make("Friends", ally, 0);
        var clownGuild = await Make("Jesters", clown, allyGuild);
        await Make("Others", other, 0);
        env.Map.Actor.Pump();
        Assert.True(env.World.Guilds.IsAllied(clownGuild, allyGuild));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, clown, clown, ClownSkills.CG_HERMODE, 5, env.Map.Now, 0));
        Assert.True(clown.Sc.Has(ClownSc.Hermode));
        Assert.True(ally.Sc.Has(ClownSc.Hermode));
        Assert.False(other.Sc.Has(ClownSc.Hermode));
    }

    [Fact]
    public void TheLoversTeleportsAMonsterOnItsMap()
    {
        var env = new WorldEnv();
        var mob = env.AddMob("PORING", 20, 20);
        var moved = false;
        for (var i = 0; i < 5 && !moved; i++)
        {
            var (x, y) = (mob.X, mob.Y);
            env.Run(() =>
            {
                if (ScriptUnits.PlanWarp(env.World, mob, env.Map, env.Map, -1, -1, env.Map.Random) is { Code: 0 } plan)
                    ScriptUnits.WarpOnMap(env.Map, mob, plan.X, plan.Y);
            });
            moved = (mob.X, mob.Y) != (x, y);
        }
        Assert.True(moved);
        Assert.Same(mob, env.Run(() => env.Map.Find(mob.Id)));
    }

    [Fact]
    public void NetherworldTrapHasLevelPlusOneHpAndOnlyTakesOneAHit()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4068 /* JOB_MINSTREL */, baseLv: 99);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 15, ThirdJobGapSkills.WM_POEMOFNETHERWORLD, 3, env.Clock.NowMs, 0));
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == ThirdJobGapSkills.WM_POEMOFNETHERWORLD);
        Assert.Equal(ThirdJobGapSkills.UntNetherworld, g.UnitId);
        var cell = g.Units.Single();
        Assert.Equal(4, cell.Val1);
        var su = env.Run(() => SkillUnitBlocks.Find(env.Map, cell.Id))!;
        Assert.True(ThirdJobGapSkills.InfiniteDefenseUnit(su));
        Assert.True(SkillUnitBlocks.CheckTarget(p, su, SkillFlag.BctEnemy, SkillIds.MG_FIREBOLT)); // any skill may hit it
        env.Run(() => SkillUnitBlocks.Damage(env.Map, p, su, 4));
        Assert.Equal(0, cell.Val1);
        env.Advance(200); // skill_unit_timer: broken, a used trap for 1 s
        Assert.Equal(SkillUnits.UntUsedTraps, g.UnitId);
    }

    [Fact]
    public void NetherworldHitsTheCastersPartyOnGvgMaps()
    {
        var env = new WorldEnv();
        var p = env.AddPlayer(10, 10, 4068, out _);
        var friend = env.AddPlayer(15, 15, 0, out _);
        p.Character.PartyId = friend.Character.PartyId = 9;
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 15, ThirdJobGapSkills.WM_POEMOFNETHERWORLD, 3, env.Map.Now, 0));
        var g = SkillUnits.Groups(env.Map).Single(x => x.SkillId == ThirdJobGapSkills.WM_POEMOFNETHERWORLD);
        env.Run(() => ThirdJobGapSkills.OnPlace(env.Map, g, p, friend, env.Map.Now));
        Assert.False(friend.Sc.Has(ThirdJobGapSc.Netherworld));
        env.World.MapFlags.Values[("test", MapFlags.Gvg)] = 1;
        env.Run(() => ThirdJobGapSkills.OnPlace(env.Map, g, p, friend, env.Map.Now));
        Assert.True(friend.Sc.Has(ThirdJobGapSc.Netherworld));
    }

    [Fact]
    public void GanbanteinShowsItsEffectOnlyWhenItWorks()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4010 /* JOB_HIGH_WIZARD */, baseLv: 99);
        for (var i = 0; i < 30; i++)
            env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 12, 12, HighWizardSkills.HW_GANBANTEIN, 1, env.Clock.NowMs, 0));
        var shown = client.Of<ZcNotifyGroundskill>().Count(e => e.SkillId == HighWizardSkills.HW_GANBANTEIN);
        var failed = client.Of<ZcAckTouseskill>().Count(e => e.SkillId == HighWizardSkills.HW_GANBANTEIN);
        Assert.True(shown > 0 && failed > 0);
        Assert.Equal(30, shown + failed);
    }

    [Fact]
    public void MercenarySpiralPierceUsesTheLordKnightRatio()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4008, baseLv: 99);
        var mob = env.AddMob("PORING", 11, 10);
        Assert.NotNull(SkillImpls.Get(LordKnightSkills.ML_SPIRALPIERCE));
        var ml = env.Run(() => Ratio(p, mob, LordKnightSkills.ML_SPIRALPIERCE, 5));
        Assert.True(ml > 100);
        Assert.Equal(env.Run(() => Ratio(p, mob, LordKnightSkills.LK_SPIRALPIERCE, 5)), ml);
    }

    [Fact]
    public void TwilightAlchemyThreeNeedsAllThreeRecipesAndTwoHundredBottles()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 4019 /* JOB_CREATOR */, baseLv: 99);
        Assert.NotNull(SkillImpls.Get(SkillIds.AM_TWILIGHT2));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SkillIds.AM_TWILIGHT3, 1, env.Clock.NowMs, 0));
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == SkillIds.AM_TWILIGHT3); // clif_skill_fail
    }
}
