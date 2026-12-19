// The map enter packets checked against rathena (commit 1c33058) and the G5 recording of the docker rathena:
// pc_authok's login messages, the first status_calc_pc before CZ_NOTIFY_ACTORINIT, clif_weight_limit, the
// changemap configs and ZC_REPUTE_INFO, spawn_direction, prevent_logout, DelayConsume as IT_USABLE and the
// monster names of clif_spawn / clif_getareachar_unit.
using RoServer.Core.Data;
using RoServer.Core.Tests.ItemUi;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class EnterSequenceTests
{
    private static readonly Lazy<GameData> _data = new(() => new GameData
    {
        Items = TestData.Items, Maps = new Dictionary<string, MapCells>(), Jobs = TestData.Jobs, Refine = TestData.Refine,
        Battle = TestData.Battle, Status = TestData.Status, AttrFix = TestData.AttrFix, SizeFix = TestData.SizeFix,
        StatPoints = TestData.StatPoints, LevelPenalty = TestData.LevelPenalty, Mobs = TestData.Mobs,
        Messages = MsgTable.Load(TestData.Paths), Reputation = ReputationDb.Load(TestData.Paths),
    });

    private static GameData Data => _data.Value;

    private static GameData With(params (string Key, int Value)[] values) => new()
    {
        Items = Data.Items, Maps = Data.Maps, Jobs = Data.Jobs, Refine = Data.Refine, Status = Data.Status, AttrFix = Data.AttrFix,
        SizeFix = Data.SizeFix, StatPoints = Data.StatPoints, LevelPenalty = Data.LevelPenalty, Mobs = Data.Mobs,
        Messages = Data.Messages, Reputation = Data.Reputation,
        Battle = BattleConfig.FromValues(values.ToDictionary(v => v.Key, v => v.Value)),
    };

    private static int _aid = 2_600_000;

    private static Player NewPlayer(out FakeClient client, short bodyDir = 0)
    {
        var aid = Interlocked.Increment(ref _aid);
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = aid - 2_000_000, AccountId = aid, Name = "E" + aid, LastMap = "test", LastX = 10, LastY = 10,
            Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5, BaseLevel = 1, JobLevel = 1, Hp = 40, MaxHp = 40, Sp = 11, MaxSp = 11,
            BodyDirection = bodyDir,
        };
        return new Player(client, aid, 0, row);
    }

    [Fact]
    public void ReputationTypesLoadInTheOrderRathenaSends()
    {
        // db/re/reputation.yml: Ids 1-4; the docker rathena sent ZC_REPUTE_INFO types 4, 3, 2, 1 (G5 recording)
        Assert.Equal([4, 3, 2, 1], Data.Reputation.Entries.Select(e => e.Id));
        Assert.Equal("RepPointsOrc", Data.Reputation.Entries.Single(e => e.Id == 1).Variable);
    }

    [Fact]
    public void AuthokSendsTheVersionAndTheMotdBeforeTheMapMove()
    {
        var p = NewPlayer(out var client, bodyDir: 4);
        EnterSequence.Authok(p, 0, Data);
        var sent = client.Sent.Select(x => x.GetType().Name).ToList();
        var chats = client.Of<ZcNotifyPlayerchat>().Select(c => System.Text.Encoding.Latin1.GetString(c.Message).TrimEnd('\0')).ToList();
        // pc_show_version without a build stamp: msg 1296; conf/motd.txt: one line
        Assert.Equal(["Cannot determine SVN/Git version.", "Welcome to rAthena! Enjoy! Please report any bugs you find."], chats);
        Assert.True(sent.LastIndexOf(nameof(ZcNotifyPlayerchat)) < sent.IndexOf(nameof(ZcNpcackMapmove)));
        // clif_authok sends ud->dir, 0 at login; body_direction waits for spawn_direction (clif.cpp:10985)
        Assert.Equal(0, client.Of<ZcAcceptEnter>().Single().PosDir.Dir);
    }

    [Fact]
    public void NoVersionWhenDisplayVersionIsOff()
    {
        var p = NewPlayer(out var client);
        EnterSequence.LoginMessages(p, With(("display_version", 0)));
        Assert.DoesNotContain(client.Of<ZcNotifyPlayerchat>(), c => System.Text.Encoding.Latin1.GetString(c.Message).StartsWith("Cannot"));
    }

    [Fact]
    public void InventoryReceivedSendsTheFirstStatusCalculation()
    {
        var p = NewPlayer(out var client);
        EnterSequence.InventoryReceived(p, Data);
        EnterSequence.WeightLimit(p, Data);
        var pars = client.Of<ZcParChange>().Select(x => (int)x.VarId).ToList();
        // the docker rathena (Novice, nothing equipped): 25, then 49 50 53 41 45 46 42 46 45 51 52 44 43 48 47,
        // 6 8 5 7 (ATTACKRANGE between); weight 0 sends no SP_WEIGHT; speed is already DEFAULT_WALK_SPEED.
        Assert.Equal(Sp.MaxWeight, pars[0]);
        // (SP_ATK2 42 only with weapon ATK: the recorded Tester4 had one, this character has nothing equipped)
        foreach (var id in new[] { 41, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, Sp.MaxHp, Sp.MaxSp, Sp.Hp, Sp.Sp_ })
            Assert.Contains(id, pars);
        Assert.DoesNotContain((int)Sp.Speed, pars);
        Assert.Equal([13u, 14u, 15u, 16u, 17u, 18u], client.Of<ZcCouplestatus>().Select(c => c.StatusType));
        Assert.Single(client.Of<ZcAttackRange>());
        Assert.Equal(70u, client.Of<ZcOverweightPercent>().Single().Percent); // natural_heal_weight_rate, renewal 70
    }

    [Fact]
    public void ChangeMapSendsTheConfigsAndTheReputation()
    {
        var p = NewPlayer(out var client);
        var vars = new MemoryCharVariables();
        vars.Values[(p.CharId, "RepPointsGoblin")] = 7;
        EnterSequence.ChangeMapConfig(p, Data, vars);
        // clif.cpp:11014-11041: clif_partyinvitationstate, clif_equipcheckbox, clif_pet_autofeed_status (CONFIG_PET_AUTOFEED
        // 2, pet_autofeed_always), CONFIG_CALL, the homunculus autofeed, CONFIG_DISABLE_SHOWCOSTUMES, the reputation.
        // order46 moved the first three here (they went with EnterSequence.LoadEnd and PetPort.LoadEnd before).
        Assert.IsType<ZcPartyConfig>(client.Sent[0]);
        Assert.IsType<ZcConfigNotify>(client.Sent[1]);
        Assert.Equal([2u, 1u, 3u, 5u], client.Of<ZcConfig>().Select(c => c.ConfigType));
        Assert.All(client.Of<ZcConfig>(), c => Assert.Equal(0u, c.Enabled));
        var rep = client.Of<ZcReputeInfo>().Single();
        Assert.Equal(1, rep.Success);
        Assert.Equal([4ul, 3ul, 2ul, 1ul], rep.Reputes.Select(r => r.Type));
        Assert.Equal(7, rep.Reputes.Single(r => r.Type == 2).Points);
    }

    [Fact]
    public void SpawnDirectionTurnsToTheSavedDirection()
    {
        var p = NewPlayer(out var client, bodyDir: 4);
        EnterSequence.Authok(p, 0);
        EnterSequence.LoadEndDirection(p, Data, connectNew: true); // spawn_direction default 0: nothing
        Assert.Equal(Dir.North, p.Dir);
        Assert.Empty(client.Of<ZcChangeDirection>());
        EnterSequence.LoadEndDirection(p, With(("spawn_direction", 1)), connectNew: true);
        Assert.Equal(Dir.South, p.Dir);
        Assert.Equal(4, client.Of<ZcChangeDirection>().Single().Dir);
    }

    [Fact]
    public void PreventLogoutBlocksForTenSecondsAfterAnAttack()
    {
        var bc = BattleConfig.FromValues(new Dictionary<string, int>());
        var p = NewPlayer(out _);
        Assert.True(PreventLogout.CanLog(p, bc, 1_000)); // canlog_tick 0
        PreventLogout.Touch(p, PreventLogout.Trigger.Login, bc, 1_000); // 0xE has no PLT_LOGIN
        Assert.True(PreventLogout.CanLog(p, bc, 1_000));
        PreventLogout.Touch(p, PreventLogout.Trigger.Attack, bc, 5_000);
        Assert.False(PreventLogout.CanLog(p, bc, 15_000)); // DIFF_TICK 10000 is not > prevent_logout
        Assert.True(PreventLogout.CanLog(p, bc, 15_001));
        PreventLogout.Touch(p, PreventLogout.Trigger.Damage, bc, 20_000);
        PreventLogout.Died(p, bc, 20_500); // pc_dead: canlog_tick = now - prevent_logout
        Assert.True(PreventLogout.CanLog(p, bc, 20_501));
        Assert.True(PreventLogout.CanLog(p, BattleConfig.FromValues(new Dictionary<string, int> { ["prevent_logout"] = 0 }), 0));
    }

    [Fact]
    public void DelayConsumeItemsAreSentAsUsable()
    {
        var magnifier = Data.Items.Get(611)!; // Spectacles: Type DelayConsume (itemdb.cpp:1121-1124 -> IT_USABLE)
        Assert.Equal(ItemType.DelayConsume, magnifier.Type);
        Assert.Equal(ItemType.Usable, magnifier.ClientType);
        Assert.Equal(ItemType.Usable, magnifier.LoadedType);
    }

    [Fact]
    public void MonsterNamesFollowTheSpawnAndTheSight()
    {
        var map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 60), 60).ToArray()), new ManualClock(10_000));
        var p = NewPlayer(out var client);
        var poring = Data.Mobs.Get("PORING")!;
        map.Actor.Post(() => map.Add(p));
        map.Actor.Pump();
        map.Actor.Post(() => map.Add(new Mob(110_000_100, poring, null, poring.Name, 1, 12, 12)));
        map.Actor.Pump();
        var name = client.Of<ZcAckReqnameallNpc>().Single(); // clif_spawn: clif_name_area
        Assert.Equal(110_000_100, (int)name.Gid);
        Assert.Equal("Poring", System.Text.Encoding.Latin1.GetString(name.UnitName).TrimEnd('\0'));

        var info = MobName.Packet(new Mob(110_000_101, poring, null, poring.Name, 1), With(("show_mob_info", 3)));
        var all = Assert.IsType<ZcAckReqnameall2>(info);
        Assert.Equal("HP: 55/55 | HP: 100%", System.Text.Encoding.Latin1.GetString(all.PartyName).TrimEnd('\0'));
    }

    [Fact]
    public void AUnitWalkingIntoSightIsShownWalking()
    {
        // unit_walktoxy_timer sets CLIF_WALK_TIMER around clif_insight (unit.cpp:630-632): MOVEENTRY, not STANDENTRY
        var clock = new ManualClock(10_000);
        var map = new MapInstance(TestData.Grid(Enumerable.Repeat(new string('.', 60), 60).ToArray()), clock);
        var p = NewPlayer(out var client);
        var poring = Data.Mobs.Get("PORING")!;
        var mob = new Mob(110_000_200, poring, null, poring.Name, 1, 40, 10); // 30 cells away, out of sight
        map.Actor.Post(() => { map.Add(p); map.Add(mob); map.WalkTo(mob, 20, 10); });
        map.Actor.Pump();
        client.Clear();
        for (var i = 0; i < 40 && !client.Sent.Any(x => x is ZcNotifyMoveentry or ZcNotifyStandentry); i++)
        {
            clock.Advance(mob.Speed);
            map.Actor.Pump();
        }
        var entry = Assert.IsType<ZcNotifyMoveentry>(client.Sent.First(x => x is ZcNotifyMoveentry or ZcNotifyStandentry));
        Assert.Equal((20, 10), ((int)entry.MoveData.X1, (int)entry.MoveData.Y1));
        Assert.Empty(client.Of<ZcNotifyStandentry>());
    }
}
