// Wave 0 (918-code-review-and-refactor-plan.md §2): guards for P0-8 (every GameEvent is a JSON derived type) and
// P0-9 ② (Admin.Kick compares group levels, not group ids).
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using RoServer.Core;
using RoServer.Core.Api;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class Wave0GuardTests
{
    [Fact]
    public void EveryGameEventSubclassIsADerivedType()
    {
        var declared = typeof(GameEvent).GetCustomAttributes<JsonDerivedTypeAttribute>().Select(a => a.DerivedType).ToHashSet();
        var subclasses = AppDomain.CurrentDomain.GetAssemblies().Append(typeof(GameEvent).Assembly).Distinct()
            .SelectMany(a => { try { return a.GetTypes(); } catch (ReflectionTypeLoadException e) { return e.Types.OfType<Type>(); } })
            .Where(t => !t.IsAbstract && typeof(GameEvent).IsAssignableFrom(t)).ToList();
        Assert.Contains(typeof(UnitWalkDone), subclasses);
        Assert.Empty(subclasses.Where(t => !declared.Contains(t)).Select(t => t.FullName));
        // and each one goes through MCP wait_event's serialisation (declared type GameEvent) and back
        foreach (var t in subclasses)
        {
            var e = (GameEvent)RuntimeHelpers.GetUninitializedObject(t);
            var json = JsonSerializer.Serialize(e, JsonRoundTripTransport.Options);
            Assert.Equal(t, JsonSerializer.Deserialize<GameEvent>(json, JsonRoundTripTransport.Options)!.GetType());
        }
    }

    /// <summary>Groups whose id order differs from their level order: Law (id 10) is level 2, Helper (id 20) level 1.</summary>
    private static PlayerGroupDb SwappedGroups()
    {
        var root = Path.Combine(Path.GetTempPath(), "ro-groups-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "conf"));
        File.WriteAllText(Path.Combine(root, "conf", "groups.yml"), """
            Header:
              Type: PLAYER_GROUP_DB
              Version: 1
            Body:
              - Id: 0
                Name: Player
                Level: 0
              - Id: 10
                Name: Law
                Level: 2
                Commands:
                  kick: true
              - Id: 20
                Name: Helper
                Level: 1
                Commands:
                  kick: true
            """);
        try { return PlayerGroupDb.Load(new RathenaPaths(root, Path.Combine(root, "import"))); }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void KickComparesGroupLevelsNotGroupIds()
    {
        var s = Shared.Data;
        var data = new GameData { Groups = SwappedGroups(), Items = s.Items, Battle = s.Battle, Maps = s.Maps, Jobs = s.Jobs, Refine = s.Refine, Status = s.Status };
        var world = new GameWorld(data, new SystemClock());
        try
        {
            var api = new GameApiFacade(world, new RecordingDialog(), new SeededRandom(1));
            Player Add(int aid, int group, string name)
            {
                var row = new CharacterRow { Str = 1, BaseLevel = 1, JobLevel = 1, CharId = aid, AccountId = aid, Name = name, LastMap = "prontera", LastX = 156, LastY = 191, SaveMap = "prontera", SaveX = 156, SaveY = 191, Sex = "M" };
                var p = new Player(new FakeClient(), aid, group, row) { };
                p.Status = data.Status.Calc(p);
                Assert.True(world.TryAddOnline(p));
                var m = world.Map("prontera")!;
                m.Actor.Ask(() => { m.Add(p); return 0; }).Wait();
                return p;
            }
            var law = Add(2_100_001, 10, "Law");
            var helper = Add(2_100_002, 20, "Helper");
            // MapServer.OnChat passes Math.Max(GroupId, 10) as the GM level
            var asHelper = new CallContext(Caller.Gm(helper.AccountId, Math.Max(helper.GroupId, 10)), helper.CharId);
            var asLaw = new CallContext(Caller.Gm(law.AccountId, Math.Max(law.GroupId, 10)), law.CharId);
            // level 1 cannot kick level 2 (atcommand.cpp:3767), although its group id 20 is the larger
            Assert.Equal(ResultCode.NotPermitted, api.Admin.Kick(asHelper, law.CharId).Code);
            Assert.False(((FakeClient)law.Client).Disconnected);
            // level 2 kicks level 1, although group id 10 is the smaller
            Assert.Equal(ResultCode.Ok, api.Admin.Kick(asLaw, helper.CharId).Code);
            Assert.True(((FakeClient)helper.Client).Disconnected);
        }
        finally { world.Stop(); }
    }
}
