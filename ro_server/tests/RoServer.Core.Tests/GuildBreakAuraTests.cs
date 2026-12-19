// guild_break clears the guild master's aura cells itself, before intif_guild_break (rathena src/map/guild.cpp:2335-2353,
// commit 1c33058: "Regardless of char server allowing it, we clear the guild master's auras"), so the cells'
// ZC_SKILL_DISAPPEAR come before ZC_ACK_DISORGANIZE_GUILD_RESULT, which waits for the char server (guild_broken,
// guild.cpp:2149-2170). Live batch 46 (ga, item 210): ro_server sent the result first and the cells after it.
// guild_skillupack (guild.cpp:1753-1784) refreshes the aura before telling the members (clif_guild_skillinfo); ro_server
// posted the refresh, so the last ZC_GUILD_SKILLINFO came before the aura's status packets (item 211).
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Social;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class GuildBreakAuraTests
{
    private static (GameWorld World, MapInstance Map, Player Master, FakeClient Client) World()
    {
        var maps = new Dictionary<string, MapCells> { ["prt"] = new("prt", 30, 30, new byte[30 * 30]) };
        var d = TestData.Data();
        var world = new GameWorld(new GameData
        {
            Items = d.Items, Maps = maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, Mobs = d.Mobs,
            Messages = d.Messages, Guilds = GuildDb.Load(TestData.Paths, d.Battle), Skills = SkillData_.Skills, SkillTree = SkillData_.Tree, StatusChanges = SkillData_.StatusChanges,
        }, new ManualClock(1_000_000)) { RunActors = false, SpawnMobs = false };
        world.Guilds.Store = new MemoryGuildStore();
        var client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = 160211, AccountId = 2_160_211, Name = "G160211", LastMap = "prt", LastX = 5, LastY = 5,
            SaveMap = "prt", SaveX = 3, SaveY = 3, BaseLevel = 10, Hp = 100, MaxHp = 100,
        };
        var a = new Player(client, row.AccountId, 0, row);
        Assert.True(world.TryAddOnline(a));
        var map = world.Map("prt")!;
        map.Actor.Post(() => map.Add(a));
        map.Actor.Pump();
        return (world, map, a, client);
    }

    [Fact]
    public async Task LearningAnAuraStartsItBeforeTheMembersGetTheSkillList()
    {
        var (world, map, a, client) = World();
        void Pump() { for (var i = 0; i < 10 && map.Actor.Pump() > 0; i++) { } }
        Assert.True(world.Guilds.Create(a, "Learn46", emperiumCheck: false));
        await TestWait.Until(() => (a.Character.GuildId ?? 0) != 0, between: Pump);
        Pump();
        Assert.Equal(1, world.Guilds.ChangeLevel(a, 1));
        Pump();
        client.Clear();
        map.Actor.Post(() => world.Guilds.SkillUp(a, GuildActiveSkills.GD_LEADERSHIP));
        Pump();
        var sent = client.Sent.ToList();
        Assert.Contains(sent, p => p is ZcSkillinfoUpdate);
        Assert.NotNull(a.Sc.Get(GuildActiveSkills.ScLeadership));
        var update = sent.FindIndex(p => p is ZcSkillinfoUpdate);
        var last = sent.FindLastIndex(p => p is ZcGuildSkillinfo);
        var status = sent.FindIndex(p => p is ZcCouplestatus);
        Assert.True(update >= 0 && status > update, "the aura's stats after ZC_SKILLINFO_UPDATE");
        Assert.True(last > status, "the members' ZC_GUILD_SKILLINFO after the aura");
    }

    [Fact]
    public async Task TheMastersAuraCellsGoBeforeTheBreakResult()
    {
        var maps = new Dictionary<string, MapCells> { ["prt"] = new("prt", 30, 30, new byte[30 * 30]) };
        var d = TestData.Data();
        var world = new GameWorld(new GameData
        {
            Items = d.Items, Maps = maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, Mobs = d.Mobs,
            Messages = d.Messages, Guilds = GuildDb.Load(TestData.Paths, d.Battle), Skills = SkillData_.Skills, SkillTree = SkillData_.Tree, StatusChanges = SkillData_.StatusChanges,
        }, new ManualClock(1_000_000)) { RunActors = false, SpawnMobs = false };
        world.Guilds.Store = new MemoryGuildStore();
        var client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = 160201, AccountId = 2_160_201, Name = "G160201", LastMap = "prt", LastX = 5, LastY = 5,
            SaveMap = "prt", SaveX = 3, SaveY = 3, BaseLevel = 10, Hp = 100, MaxHp = 100,
        };
        var a = new Player(client, row.AccountId, 0, row);
        Assert.True(world.TryAddOnline(a));
        var map = world.Map("prt")!;
        void Pump() { for (var i = 0; i < 10 && map.Actor.Pump() > 0; i++) { } }
        map.Actor.Post(() => map.Add(a));
        Pump();
        Assert.True(world.Guilds.Create(a, "Aura46", emperiumCheck: false));
        await TestWait.Until(() => (a.Character.GuildId ?? 0) != 0, between: Pump);
        Pump();
        map.Actor.Post(() =>
        {
            var g = SkillUnits.Place(map, a, GuildActiveSkills.GD_LEADERSHIP, 1, 5, 5, map.Now)!;
            StatusChange.Start(map, null, a, GuildActiveSkills.ScLeadership, 10000, 1, 0, 0, g.GroupId, StatusChange.Infinite);
        });
        Pump();
        Assert.Contains(SkillUnits.Groups(map), g => g.SkillId == GuildActiveSkills.GD_LEADERSHIP);
        client.Clear();
        map.Actor.Post(() => Assert.True(world.Guilds.Break(a, "Aura46")));
        Pump();
        var seq = client.Sent.Where(p => p is ZcSkillDisappear or ZcAckDisorganizeGuildResult).ToList();
        Assert.Equal(25, seq.Count(p => p is ZcSkillDisappear)); // Layout 2: 5x5
        Assert.IsType<ZcAckDisorganizeGuildResult>(seq[^1]);
        Assert.DoesNotContain(SkillUnits.Groups(map), g => g.SkillId == GuildActiveSkills.GD_LEADERSHIP);
    }
}
