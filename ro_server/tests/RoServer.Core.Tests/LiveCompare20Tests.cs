// Fixes from the 2026-12-16 M4-3 social windows side by side with rAthena (docs/4-status/43-testing/438-ro-server-acceptance.md batch 20).
using RoServer.Core.Achievements;
using RoServer.Core.Data;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class LiveCompare20Tests
{
    private static (GameWorld World, MapInstance Map, GameData Data, SocialHub Hub) NewWorld()
    {
        var d = TestData.Data();
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(Enumerable.Repeat(new string('.', 40), 40).ToArray()) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, Achievements = M5Data.Achievements,
        };
        var world = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false };
        var map = world.Map("test")!;
        var hub = new SocialHub(world);
        map.Social = hub;
        map.Actor.Pump();
        // the conditions of 220000 / 220002 / 220003 (db/re/achievement_db.yml:2078-2101): " ARG0 == 1 ", " ARG0 == 20 ",
        // " ARG0 >= 1 "
        world.Achievements.Scripts = new FakeAchievementScripts((_, script, args) =>
            script.Contains("ARG0 == 1 ", StringComparison.Ordinal) ? args[0] == 1
            : script.Contains("ARG0 == 20 ", StringComparison.Ordinal) ? args[0] == 20
            : script.Contains("ARG0 >= 1 ", StringComparison.Ordinal) && args[0] >= 1);
        return (world, map, data, hub);
    }

    private static Player NewPlayer(GameWorld world, MapInstance map, GameData data, int aid, int x, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow { CharId = aid - 100_000, AccountId = aid, Name = "S" + aid, LastMap = "test", LastX = (short)x, LastY = 10, BaseLevel = 99, JobLevel = 1 };
        var p = new Player(client, aid, 99, row);
        p.Status = data.Status.Calc(p);
        p.Skills[1] = 9; // NV_BASIC 9
        AchievementLog.Of(p).Loaded = true;
        Assert.True(world.TryAddOnline(p));
        map.Actor.Post(() => map.Add(p));
        map.Actor.Pump();
        client.Clear();
        return p;
    }

    // chat.cpp:111-114: chat_createpcchat updates AG_CHATTING_CREATE ("Let's chat", 220000); chat.cpp:177-178:
    // chat_joinchat updates the owner's AG_CHATTING_COUNT with the head count. rAthena sent ZC_ACH_UPDATE for 220000 to
    // the owner when the room opened; ro_server sent none.
    [Fact]
    public void OpeningAChatRoomCountsForTheChattingAchievements()
    {
        var (world, map, data, _) = NewWorld();
        var a = NewPlayer(world, map, data, 3_400_001, 10, out var ca);
        var b = NewPlayer(world, map, data, 3_400_002, 11, out var cb);
        var bc = BattleConfigView.From(data.Battle);
        map.Actor.Post(() => ChatRooms.Create(map, a, 5, true, [], "M43Room"u8, 91, bc));
        map.Actor.Pump();
        Assert.Contains(ca.Of<ZcAchUpdate>(), u => u.Ach.AchId == 220000 && u.Ach.Completed == 1);

        ca.Clear();
        map.Actor.Post(() => ChatRooms.Join(map, b, 91, []));
        map.Actor.Pump();
        // two people is not the 20 of 220002: checked, not completed
        Assert.DoesNotContain(ca.Of<ZcAchUpdate>(), u => u.Ach.AchId == 220002 && u.Ach.Completed == 1);
        Assert.Empty(cb.Of<ZcAchUpdate>());
    }

    // clif.cpp:15527 and 15547: clif_parse_FriendsListReply updates AG_ADD_FRIEND for the one who asked and, with
    // friend_auto_add, for the one who accepted. rAthena completed 220003 on both; ro_server on neither.
    [Fact]
    public void BecomingFriendsCountsForBoth()
    {
        var (world, map, data, hub) = NewWorld();
        var a = NewPlayer(world, map, data, 3_400_011, 10, out var ca);
        var b = NewPlayer(world, map, data, 3_400_012, 11, out var cb);
        Assert.True(hub.Friends.Add(a, b.Character.Name));
        Assert.True(hub.Friends.Reply(b, a.AccountId, 1));
        map.Actor.Pump();
        Assert.Contains(ca.Of<ZcAchUpdate>(), u => u.Ach.AchId == 220003 && u.Ach.Completed == 1);
        Assert.Contains(cb.Of<ZcAchUpdate>(), u => u.Ach.AchId == 220003 && u.Ach.Completed == 1);
    }
}
