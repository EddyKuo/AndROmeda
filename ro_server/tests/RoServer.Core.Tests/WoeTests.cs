// Guardians, the Emperium and the WoE battle rules (Social/GuildService.Guardians.cs, Social/GuildCastle.cs
// GuardianData, Battle/WoeBattle.cs), the castle part of the guild window (Social/GuildService.CastlePackets.cs) and
// job_noenter_map (Data/JobNoEnterMap.cs, GameApiFacade.JobCanEnterMap). Expected values follow rathena (commit 1c33058):
// status.cpp status_calc_mob flag&4, mob.cpp mob_spawn_guardian / mob_dead / mob_guardian_guildchange,
// battle.cpp battle_check_target / battle_calc_gvg_damage, clif.cpp clif_parse_guild_castle_*.
using RoServer.Core.Api;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class WoeTests
{
    private const int SoldierGuardian = 1287, Emperium = 1288;
    private static readonly CastleInfo Castle = new(1, "test", "Kriemhild", "Agit#test", WoeType.FirstEdition, 3, true, 20, 25, 100, 100000);

    private sealed record Env(GameWorld World, MapInstance Map, Player P, FakeClient Client, int GuildId)
    {
        public GuildService Gs => World.Guilds;

        public T On<T>(Func<T> f)
        {
            T r = default!;
            Map.Actor.Post(() => r = f());
            Map.Actor.Pump();
            return r;
        }

        public void Pump() => Map.Actor.Pump();
    }

    private static readonly Lazy<SkillDb> Skills = new(() => SkillDb.Load(TestData.Paths, TestData.Items));
    private static readonly Lazy<JobNoEnterMap> NoEnter = new(() => JobNoEnterMap.Load(TestData.Paths, TestData.Jobs, RathenaConstants.Jobs(TestData.Paths)));

    private static async Task<Env> New()
    {
        var d = TestData.Data();
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, Skills = Skills.Value, Castles = CastleDb.With(Castle), NoEnterMap = NoEnter.Value,
        };
        var world = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        var map = world.Map("test")!;
        map.Actor.Pump();
        world.Guilds.NpcEvent = _ => 1;
        world.Guilds.CastleStore = new MemoryCastleStore();
        var client = new FakeClient();
        var row = new CharacterRow { CharId = 3_100_001, AccountId = 3_200_001, Name = "Lord", LastMap = "test", LastX = 10, LastY = 10, Zeny = 150 };
        var p = new Player(client, row.AccountId, 0, row);
        p.Status = data.Status.Calc(p);
        Assert.True(world.TryAddOnline(p));
        map.Actor.Post(() => map.Add(p));
        map.Actor.Pump();
        var guilds = new MemoryGuildStore { CharLookup = cid => cid == p.CharId ? new GuildLoad.MemberChar(cid, "Lord", 0, 0, 0, 0, 50, 0) : null };
        world.Guilds.Store = guilds;
        var g = new Guild { Name = "Lords", Master = "Lord" };
        g.Members[0].AccountId = p.AccountId; g.Members[0].CharId = p.CharId;
        g.Positions[0].Name = "Master";
        var id = await guilds.CreateAsync(GuildSnapshot.Of(g));
        p.Character.GuildId = id;
        await world.Guilds.MemberJoinedAsync(p);
        map.Actor.Pump();
        client.Clear();
        return new Env(world, map, p, client, id);
    }

    private static void GuildSkill(Env e, int skillId, int lv) =>
        e.Gs.Read(() => e.Gs.Find(e.GuildId)!.SkillLv[skillId - GuildDb.SkillBase] = lv);

    private static Mob Own(Env e, int defense, int guardup)
    {
        GuildSkill(e, GuildService.GdGuardup, guardup);
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.GuildId, e.GuildId));
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.CurrentDefense, defense));
        var id = e.On(() => e.Gs.SpawnGuardian(e.Map, 10, 12, "Guard", SoldierGuardian, "", 0, true));
        Assert.NotEqual(0, id);
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.EnabledGuardian00, 1));
        e.Pump();
        return e.On(() => (Mob)e.Map.Find(id)!);
    }

    private static Mob SpawnEmperium(Env e)
    {
        return e.On(() =>
        {
            var mob = e.World.Data.Mobs.Get(Emperium)!;
            var md = new Mob(e.World.NewUnitId(), mob, null, mob.Name, 0, 20, 20);
            e.Gs.EmperiumSpawned(e.Map, md);
            Assert.Equal(0, Spawner.Spawn(e.Map, md));
            return md;
        });
    }

    private static int BaseMaxHp(Env e, int mobId)
    {
        var mob = e.World.Data.Mobs.Get(mobId)!;
        return e.On(() =>
        {
            var md = new Mob(e.World.NewUnitId(), mob, null, mob.Name, 0, 5, 5);
            Assert.Equal(0, Spawner.Spawn(e.Map, md)); // status_calc_mob without guardian data
            var hp = md.MaxHp;
            e.Map.Remove(md, VanishType.OutOfSight);
            return hp;
        });
    }

    // ------------------------------------------------------------------ guardians

    [Fact]
    public async Task GuardianGetsTheCastleDefenseAndGuardUp()
    {
        var e = await New();
        var baseHp = BaseMaxHp(e, SoldierGuardian);
        var md = Own(e, defense: 30, guardup: 2);
        Assert.Equal((e.GuildId, 0, 2), (md.Guardian!.GuildId, md.Guardian.Number, md.Guardian.GuardupLv));
        Assert.Equal(baseHp + 50 * (30 / 5) + 1000 * 30, md.MaxHp); // castle_id < 24, then the guardian part
        Assert.Equal(md.MaxHp, md.Hp);
        Assert.Equal(md.Id, e.Gs.GuardianUnitId(1, 0));
        Assert.Equal(1, e.On(() => e.Gs.GuardianInfo(e.Map, 0, 0)));
        Assert.Equal(md.MaxHp, e.On(() => e.Gs.GuardianInfo(e.Map, 0, 1)));
        Assert.Equal(-1, e.On(() => e.Gs.GuardianInfo(e.Map, 1, 1)));
        Assert.Equal(-1, e.On(() => e.Gs.GuardianInfo(e.Map, 9, 0)));
        // an index that already has a living guardian is refused
        Assert.Equal(0, e.On(() => e.Gs.SpawnGuardian(e.Map, 10, 12, "Guard", SoldierGuardian, "", 0, true)));
    }

    [Fact]
    public async Task GuardianWithoutGuardUpKeepsItsDatabaseStatus()
    {
        var e = await New();
        var md = Own(e, defense: 30, guardup: 0);
        Assert.Equal(BaseMaxHp(e, SoldierGuardian), md.MaxHp); // flag&4 needs guardup_lv
    }

    [Fact]
    public async Task DefenseInvestmentRecalculatesGuardians()
    {
        var e = await New();
        var md = Own(e, defense: 10, guardup: 1);
        var before = md.MaxHp;
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.CurrentDefense, 20));
        e.Pump();
        Assert.Equal(before + 50 * 2 + 1000 * 10, md.MaxHp);
        Assert.Equal(md.MaxHp, md.Hp);
    }

    [Fact]
    public async Task DeadGuardianIsNoLongerVisible()
    {
        var e = await New();
        var md = Own(e, defense: 0, guardup: 1);
        e.On(() => Combat.StatusDamage(e.Map, null, md, md.Hp, 0));
        Assert.Equal((true, 0), e.Gs.GetCastleData("test", (int)CastleData.EnabledGuardian00));
        Assert.Equal(0, e.Gs.GuardianUnitId(1, 0)); // unit_free: the castle forgets it
        Assert.NotEqual(0, e.On(() => e.Gs.SpawnGuardian(e.Map, 10, 12, "Guard", SoldierGuardian, "", 0, true)));
    }

    [Fact]
    public async Task LosingTheCastleRemovesGuardiansButKeepsTheEmperium()
    {
        var e = await New();
        var md = Own(e, defense: 0, guardup: 1);
        var emp = SpawnEmperium(e);
        Assert.Equal((e.GuildId, CastleDb.MaxGuardians), (emp.Guardian!.GuildId, emp.Guardian.Number));
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.GuildId, 0));
        e.Pump();
        Assert.Null(e.On(() => e.Map.Find(md.Id)));
        Assert.Equal((true, 0), e.Gs.GetCastleData("test", (int)CastleData.EnabledGuardian00));
        Assert.Same(emp, e.On(() => e.Map.Find(emp.Id))); // only visible permanent guardians are visited; the Emperium is spawned separately
    }

    [Fact]
    public async Task EmperiumTakesTheCastleDefense()
    {
        var e = await New();
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.GuildId, e.GuildId));
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.CurrentDefense, 25));
        var emp = SpawnEmperium(e);
        Assert.Equal(BaseMaxHp(e, Emperium) + 50 * 5, emp.MaxHp); // no 1000 * defense for the Emperium
        Assert.Equal(e.GuildId, emp.Guardian!.GuildId);
    }

    // ------------------------------------------------------------------ battle rules

    [Fact]
    public async Task MapPredicatesFollowTheAgitFlags()
    {
        var e = await New();
        var w = e.World;
        Assert.False(WoeBattle.FlagVs2(w, "test"));
        w.MapFlags.Values[("test", MapFlags.GvgCastle)] = 1;
        Assert.True(WoeBattle.FlagVs2(w, "test"));
        Assert.True(WoeBattle.FlagGvg2(w, "test"));
        Assert.True(WoeBattle.FlagGvg2NoTe(w, "test"));
        Assert.False(WoeBattle.FlagGvg2Te(w, "test"));
        Assert.False(WoeBattle.FlagGvg(w, "test"));
        Assert.False(WoeBattle.FlagVs(w, "test"));
        e.Gs.AgitStart(WoeType.FirstEdition);
        Assert.True(WoeBattle.FlagGvg(w, "test"));
        Assert.True(WoeBattle.FlagVs(w, "test"));
        e.Gs.AgitEnd(WoeType.FirstEdition);
        e.Gs.AgitStart(WoeType.ThirdEdition); // a castle is not a WoE:TE castle
        Assert.False(WoeBattle.FlagGvg(w, "test"));
    }

    [Fact]
    public async Task GuildGuardiansFightOnlyDuringWoe()
    {
        var e = await New();
        var md = Own(e, defense: 0, guardup: 1);
        e.World.MapFlags.Values[("test", MapFlags.GvgCastle)] = 1;
        Assert.False(Combat.IsEnemy(e.P, md)); // not siege time: guardians of a guild are no targets
        Assert.False(Combat.IsEnemy(md, e.P));
        e.Gs.AgitStart(WoeType.FirstEdition);
        Assert.False(Combat.IsEnemy(e.P, md)); // own guild
        Assert.False(Combat.IsEnemy(md, e.P));
        e.On(() => { e.P.Character.GuildId = null; return 0; });
        Assert.True(Combat.IsEnemy(e.P, md)); // outsiders are enemies
        Assert.True(Combat.IsEnemy(md, e.P));
    }

    [Fact]
    public async Task EmperiumNeedsAGuildAndOnlyTakesWeaponHits()
    {
        var e = await New();
        e.World.MapFlags.Values[("test", MapFlags.GvgCastle)] = 1;
        e.Gs.AgitStart(WoeType.FirstEdition);
        var emp = SpawnEmperium(e); // castle without owner
        Assert.True(Combat.IsEnemy(e.P, emp));
        var data = e.World.Data;
        const int bfWeapon = 0x1, bfShort = 0x10, bfSkill = 0x100, bfMagic = 0x2;
        Assert.Equal(0, WoeBattle.GvgDamage(e.P, emp, 100, 0, bfWeapon | bfShort, data)); // no GD_APPROVAL
        GuildSkill(e, WoeBattle.GdApproval, 1);
        Assert.Equal(80, WoeBattle.GvgDamage(e.P, emp, 100, 0, bfWeapon | bfShort, data));
        Assert.Equal(0, WoeBattle.GvgDamage(e.P, emp, 100, 19, bfMagic | bfSkill, data)); // MG_FIREBOLT: no TargetEmperium
        e.On(() => { e.P.Character.GuildId = null; return 0; });
        Assert.False(Combat.IsEnemy(e.P, emp)); // no guild, no Emperium
    }

    [Fact]
    public async Task NormalHitsTakeOneHpFromTheEmperium()
    {
        // battle_calc_attack_plant (battle.cpp:4951-4997): a hit is 1 damage, then the GvG rules; seen live in batch 11,
        // where a level 41 Thief (hit 222 against flee 207, renewal base hitrate 0) needed many swings per point
        var e = await New();
        e.World.MapFlags.Values[("test", MapFlags.GvgCastle)] = 1;
        e.Gs.AgitStart(WoeType.FirstEdition);
        var emp = SpawnEmperium(e);
        e.On(() => { e.P.Status.Hit = 1000; return 0; });
        var clock = (ManualClock)e.World.Clock;
        DamageLevel Swing() { var r = e.On(() => Combat.BattleWeaponAttack(e.Map, e.P, emp, clock.NowMs)); clock.Advance(2000); e.Pump(); return r; }
        Assert.NotEqual(DamageLevel.Flee, Swing());
        Assert.Equal(emp.MaxHp, emp.Hp); // no GD_APPROVAL: the hit lands for 0
        GuildSkill(e, WoeBattle.GdApproval, 1);
        Swing(); Swing();
        Assert.Equal(emp.MaxHp - 2, emp.Hp);
    }

    [Fact]
    public async Task GvgReductionsApplyOnlyOnSiegeMaps()
    {
        var e = await New();
        var data = e.World.Data;
        var mob = data.Mobs.Get(1002)!;
        var poring = e.On(() =>
        {
            var md = new Mob(e.World.NewUnitId(), mob, null, mob.Name, 0, 15, 15);
            Assert.Equal(0, Spawner.Spawn(e.Map, md));
            return md;
        });
        const int bfWeapon = 0x1, bfShort = 0x10, bfLong = 0x40, bfSkill = 0x100, bfMagic = 0x2, bfMisc = 0x4;
        Assert.Equal(100, WoeBattle.GvgDamage(e.P, poring, 100, 0, bfWeapon | bfShort, data));
        e.World.MapFlags.Values[("test", MapFlags.Gvg)] = 1;
        Assert.Equal(80, WoeBattle.GvgDamage(e.P, poring, 100, 0, bfWeapon | bfShort, data)); // gvg_short_attack_damage_rate
        Assert.Equal(80, WoeBattle.GvgDamage(e.P, poring, 100, 0, bfWeapon | bfLong, data));
        Assert.Equal(60, WoeBattle.GvgDamage(e.P, poring, 100, 5, bfWeapon | bfShort | bfSkill, data)); // gvg_weapon_attack_damage_rate
        Assert.Equal(60, WoeBattle.GvgDamage(e.P, poring, 100, 19, bfMagic | bfSkill, data));
        Assert.Equal(60, WoeBattle.GvgDamage(e.P, poring, 100, 0, bfMisc | bfSkill, data));
        Assert.Equal(1, WoeBattle.GvgDamage(e.P, poring, 1, 0, bfWeapon | bfShort, data)); // at least 1
        Assert.Equal(0, WoeBattle.GvgDamage(e.P, poring, 0, 0, bfWeapon | bfShort, data));
    }

    [Fact]
    public async Task VersusMapsMakeOutsidersEnemiesAndKeepAllies()
    {
        var e = await New();
        var d = e.World.Data;
        var other = new Player(new FakeClient(), 3_200_002, 0, new CharacterRow { CharId = 3_100_002, AccountId = 3_200_002, Name = "Other", LastMap = "test", LastX = 12, LastY = 10 });
        other.Status = d.Status.Calc(other);
        Assert.True(e.World.TryAddOnline(other));
        e.On(() => { e.Map.Add(other); return 0; });
        Assert.False(Combat.IsEnemy(e.P, other)); // a normal map
        e.World.MapFlags.Values[("test", MapFlags.Pvp)] = 1;
        Assert.True(Combat.IsEnemy(e.P, other));
        other.Character.GuildId = e.GuildId;
        Assert.False(Combat.IsEnemy(e.P, other)); // same guild
        e.World.MapFlags.Values[("test", MapFlags.PvpNoGuild)] = 1;
        Assert.True(Combat.IsEnemy(e.P, other)); // pvp_noguild
    }

    /// <summary>
    /// battle.cpp:8014-8017: a killable player is everybody's enemy and strip_enemy = 0 keeps it so even for a party
    /// or guild mate on a versus map (the sweep's #killable ally for SP_SOULDIVISION / SP_SOULEXPLOSION).
    /// </summary>
    [Fact]
    public async Task AKillablePartyMateIsAnEnemyOnVersusMaps()
    {
        var e = await New();
        var d = e.World.Data;
        var ally = new Player(new FakeClient(), 3_200_003, 0, new CharacterRow { CharId = 3_100_003, AccountId = 3_200_003, Name = "Ally", LastMap = "test", LastX = 12, LastY = 10 });
        ally.Status = d.Status.Calc(ally);
        Assert.True(e.World.TryAddOnline(ally));
        e.On(() => { e.Map.Add(ally); return 0; });
        e.P.Character.PartyId = 77;
        ally.Character.PartyId = 77;
        e.World.MapFlags.Values[("test", MapFlags.Pvp)] = 1;
        Assert.False(Combat.IsEnemy(e.P, ally)); // the party wins over the versus rivalry
        ally.Killable = true;
        Assert.True(Combat.IsEnemy(e.P, ally)); // killable: the alliance does not take the enemy state back
        Assert.False(Combat.IsEnemy(ally, ally)); // but never one's own enemy
        ally.Killable = false;
        e.World.MapFlags.Values.Clear();
        ally.Killable = true;
        Assert.True(Combat.IsEnemy(e.P, ally)); // the same off versus maps (Combat's base rule)
    }

    // ------------------------------------------------------------------ castle packets

    [Fact]
    public async Task GuildWindowListsOwnedCastlesAndTheirInvestment()
    {
        var e = await New();
        e.Gs.RequestInfo(e.P, 0);
        Assert.Empty(e.Client.Of<ZcGuildAgitInfo>());
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.GuildId, e.GuildId));
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.CurrentEconomy, 12));
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.CurrentDefense, 7));
        e.Client.Clear();
        e.Gs.RequestInfo(e.P, 0);
        var list = Assert.Single(e.Client.Of<ZcGuildAgitInfo>());
        Assert.Equal([(byte)3], list.CastleList.Select(c => c.Value));
        e.Gs.CastleInfoRequest(e.P, 3);
        var inv = Assert.Single(e.Client.Of<ZcReqAckAgitInvestment>());
        Assert.Equal((3, 12, 7), ((int)inv.CastleId, inv.Economy, inv.Defense));
        e.Client.Clear();
        e.Gs.CastleInfoRequest(e.P, 4); // no such castle
        Assert.Empty(e.Client.Of<ZcReqAckAgitInvestment>());
    }

    [Fact]
    public async Task CastleTeleportCostsZenyAndIsRefusedFromCastles()
    {
        var e = await New();
        e.Gs.CastleTeleportRequest(e.P, 3); // not the owner: nothing
        Assert.Empty(e.Client.Of<ZcReqAckMoveGuildAgit>());
        Assert.True(e.Gs.SetCastleData("test", (int)CastleData.GuildId, e.GuildId));
        e.Gs.AgitStart(WoeType.FirstEdition); // siege price 100000
        e.On(() => { e.Gs.CastleTeleportRequest(e.P, 3); return 0; });
        Assert.Equal(GuildService.SiegeTpNotEnoughZeny, Assert.Single(e.Client.Of<ZcReqAckMoveGuildAgit>()).Result);
        Assert.Equal(150, e.P.Character.Zeny);
        e.Gs.AgitEnd(WoeType.FirstEdition);
        e.World.MapFlags.Values[("test", MapFlags.GvgCastle)] = 1;
        e.On(() => { e.Gs.CastleTeleportRequest(e.P, 3); return 0; });
        Assert.Equal(150, e.P.Character.Zeny); // not from a castle
        e.World.MapFlags.Values.Clear();
        e.On(() => { e.Gs.CastleTeleportRequest(e.P, 3); return 0; });
        Assert.Equal(50, e.P.Character.Zeny); // WarpCost 100, then pc_setpos to (20, 25)
    }

    // ------------------------------------------------------------------ job_noenter_map

    [Fact]
    public void JobNoEnterMapReadsTheZonesOfJobs()
    {
        var db = NoEnter.Value;
        Assert.Equal((4112, 100), db.Get(4054)); // JOB_RUNE_KNIGHT: WoE:TE and zone 8
        Assert.Equal((0, 0), db.Get(0));
    }

    [Fact]
    public async Task JobCanEnterMapChecksTheMapType()
    {
        var e = await New();
        var withDb = e.World;
        Assert.True(GameApiFacade.JobCanEnterMap(withDb, "test", 4054, 0));
        withDb.MapFlags.Values[("test", MapFlags.GvgTe)] = 1;
        Assert.False(GameApiFacade.JobCanEnterMap(withDb, "test", 4054, 0));
        Assert.True(GameApiFacade.JobCanEnterMap(withDb, "test", 4054, 101)); // group level above the limit
        Assert.True(GameApiFacade.JobCanEnterMap(withDb, "test", 0, 0)); // novices are not listed
        withDb.MapFlags.Values.Clear();
        withDb.MapFlags.Values[("test", MapFlags.Restricted)] = 8;
        Assert.False(GameApiFacade.JobCanEnterMap(withDb, "test", 4054, 0)); // zone 8
        Assert.False(GameApiFacade.JobCanEnterMap(withDb, "test", 99999, 0)); // pcdb_checkid
    }
}
