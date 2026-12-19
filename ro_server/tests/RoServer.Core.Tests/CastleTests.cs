// Guild castles and the WoE switches (Data/CastleDb.cs, Social/GuildService.Castles.cs): castle_db.yml as rathena
// reads it, getcastledata / setcastledata with their save, the loading with OnAgitInit, agitstart / agitend,
// castle_guild_broken_sub and flagemblem's emblem on an NPC.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class CastleTests
{
    private static readonly CastleInfo Kriemhild = new(1, "test", "Kriemhild", "Agit#test", WoeType.FirstEdition, 1, false, 0, 0, 100, 100000);

    private sealed record Env(GameWorld World, MapInstance Map, Player P, FakeClient Client, int GuildId, MemoryCastleStore Store, List<string> Events);

    private static async Task<Env> New(IEnumerable<CastleRow>? rows = null)
    {
        var d = TestData.Data();
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, Castles = CastleDb.With(Kriemhild),
        };
        var world = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        var map = world.Map("test")!;
        map.Actor.Pump();
        var events = new List<string>();
        world.Guilds.NpcEvent = name => { lock (events) events.Add(name); return 1; };
        var castles = new MemoryCastleStore();
        foreach (var r in rows ?? []) await castles.SaveAsync(r);
        world.Guilds.CastleStore = castles;

        var client = new FakeClient();
        var row = new CharacterRow { CharId = 3_100_001, AccountId = 3_200_001, Name = "Lord", LastMap = "test", LastX = 10, LastY = 10 };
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
        return new Env(world, map, p, client, id, castles, events);
    }

    [Fact]
    public void CastleDbReadsTheRenewalCastles()
    {
        var db = CastleDb.Load(TestData.Paths);
        var c = db.ByMap("prtg_cas01")!;
        Assert.Equal((15, 1, "Kriemhild", "Agit#prtg_cas01", WoeType.FirstEdition), (c.Id, c.ClientId, c.Name, c.Event, c.Type));
        Assert.Same(c, db.ByMap("prtg_cas01.gat"));
        Assert.Contains(db.All, x => x.Type == WoeType.SecondEdition);
        Assert.Contains(db.All, x => x.Type == WoeType.ThirdEdition);
        Assert.Null(db.ByMap("prontera"));
    }

    [Fact]
    public async Task CastleDataIsReadWrittenAndSaved()
    {
        var e = await New();
        var gs = e.World.Guilds;
        Assert.Equal((true, 0), gs.GetCastleData("test", (int)CastleData.GuildId));
        Assert.True(gs.SetCastleData("test", (int)CastleData.GuildId, e.GuildId));
        Assert.True(gs.SetCastleData("test", (int)CastleData.CurrentEconomy, 12));
        Assert.True(gs.SetCastleData("test", (int)CastleData.EnabledGuardian00 + 2, 5));
        Assert.Equal((true, 1), gs.GetCastleData("test", (int)CastleData.EnabledGuardian00 + 2)); // visible : 1
        Assert.False(gs.SetCastleData("test", (int)CastleData.Max, 1)!.Value);
        Assert.Equal((false, 0), gs.GetCastleData("test", 0)!.Value);
        Assert.Null(gs.GetCastleData("prontera", 1));
        Assert.Equal("Kriemhild", gs.CastleName("test"));
        Assert.Equal("", gs.CastleName("prontera"));
        Assert.Equal(1, gs.CheckCastles(e.GuildId));
        await gs.FlushAsync();
        var saved = Assert.Single(e.Store.Rows);
        Assert.Equal((e.GuildId, 12, 1), (saved.GuildId, saved.Economy, saved.VisibleG[2]));
    }

    [Fact]
    public async Task LoadingAppliesTheRowsThenRunsOnAgitInit()
    {
        var e = await New([new CastleRow(1, 0, 40, 30, 1, 2, 0, 0, 0, 1, [1, 0, 0, 0, 0, 0, 0, 0]), new CastleRow(99, 0, 0, 0, 0, 0, 0, 0, 0, 0, [])]);
        var errors = new List<string>();
        e.World.Guilds.OnError = x => errors.Add(x.Message);
        await e.World.Guilds.InitCastlesAsync();
        var gc = e.World.Guilds.FindCastle(1)!;
        Assert.Equal((40, 30, 1, true), (gc.Economy, gc.Defense, gc.VisibleC, gc.GuardianVisible[0]));
        Assert.Equal(["::OnAgitInit", "::OnAgitInit2", "::OnAgitInit3"], e.Events);
        Assert.Contains(errors, m => m.Contains("castle id=99 not found"));
        Assert.True(e.World.Guilds.CastlesLoaded);
    }

    [Fact]
    public async Task AgitStartAndEndRunTheirEventsOnce()
    {
        var e = await New();
        var gs = e.World.Guilds;
        Assert.True(gs.AgitStart(WoeType.FirstEdition));
        Assert.False(gs.AgitStart(WoeType.FirstEdition));
        Assert.True(gs.AgitActive(WoeType.FirstEdition));
        Assert.False(gs.AgitActive(WoeType.SecondEdition));
        Assert.True(gs.AgitStart(WoeType.ThirdEdition));
        Assert.True(gs.AgitEnd(WoeType.FirstEdition));
        Assert.False(gs.AgitEnd(WoeType.FirstEdition));
        Assert.Equal(["::OnAgitStart", "::OnAgitStart3", "::OnAgitEnd"], e.Events);
    }

    [Fact]
    public async Task BreakingTheGuildFreesItsCastles()
    {
        var e = await New();
        var gs = e.World.Guilds;
        gs.SetCastleData("test", (int)CastleData.GuildId, e.GuildId);
        Assert.True(gs.Break(e.P, "Lords"));
        Assert.Contains("Agit#test::OnGuildBreak", e.Events);
        Assert.Equal((true, 0), gs.GetCastleData("test", (int)CastleData.GuildId));
        await gs.FlushAsync();
        Assert.Equal(0, Assert.Single(e.Store.Rows).GuildId);
    }

    [Fact]
    public async Task FlagemblemShowsTheGuildsEmblem()
    {
        var e = await New();
        var nd = e.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "test", X = 12, Y = 10, Name = Encoding.Latin1.GetBytes("Flag"), ExName = "flag1", Class = 722,
        });
        e.Map.Actor.Pump();
        e.Client.Clear();
        e.World.Guilds.FlagEmblem(nd, e.GuildId);
        e.Map.Actor.Pump();
        Assert.Equal(e.GuildId, nd.GuildId);
        var change = Assert.Single(e.Client.Of<ZcChangeGuild>());
        Assert.Equal(((uint)nd.Id, e.GuildId), (change.Aid, change.GuildId));
        var appear = (ZcNotifyStandentry)nd.AppearPacket(0, false);
        Assert.Equal((uint)e.GuildId, appear.Guid);
    }

    [Fact]
    public async Task FlagsKeepFacing8()
    {
        // gefg_cas03.txt places Yesnelph#15 at "geffen,120,132,8"; rAthena keeps 8 (npc.cpp:4230), which the live
        // placement comparison of 2026-12-15 showed in ZC_NOTIFY_STANDENTRY.
        var e = await New();
        var nd = e.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "test", X = 12, Y = 10, Dir = 8, Name = Encoding.Latin1.GetBytes("Flag"), ExName = "flag8", Class = 722,
        });
        e.Map.Actor.Pump();
        var appear = (ZcNotifyStandentry)nd.AppearPacket(0, false);
        Assert.Equal(8, appear.PosDir.Dir);
    }
}
