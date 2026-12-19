// PvP maps, duels, battleground teams and NPC waiting rooms (Battle/Pvp.cs, Battle/Duels.cs, Battle/Battlegrounds.cs,
// Social/ChatRooms.cs), plus the guardian name packet and random guardians (Social/GuildService.Guardians.cs,
// Data/MobSummonDb.cs). Expected values follow rathena (commit 1c33058): clif.cpp clif_map_property / clif_pvpset,
// pc.cpp pc_calc_pvprank / pc_dead, map.cpp map_setmapflag_sub, duel.cpp, battle.cpp battle_check_target /
// battle_calc_bg_damage, battleground.cpp, chat.cpp, mob.cpp mob_get_random_id.
using System.Text;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

public sealed class PvpTests
{
    private sealed record Env(GameWorld World, ManualClock Clock, MapInstance Map, Player A, Player B)
    {
        public FakeClient Ca => (FakeClient)A.Client;
        public FakeClient Cb => (FakeClient)B.Client;

        public T On<T>(Func<T> f)
        {
            T r = default!;
            Map.Actor.Post(() => r = f());
            Map.Actor.Pump();
            return r;
        }

        public void On(Action f) => On(() => { f(); return 0; });

        public void Advance(long ms)
        {
            Clock.Advance(ms);
            Map.Actor.Pump();
        }
    }

    private static readonly Lazy<MobSummonDb> Summon = new(() => MobSummonDb.Load(TestData.Paths, TestData.Mobs));

    private static Env New(BattleConfig? battle = null)
    {
        var d = TestData.Data(battle);
        var rows = Enumerable.Repeat(new string('.', 40), 40).ToArray();
        var data = new GameData
        {
            Items = d.Items, Maps = new Dictionary<string, MapCells> { ["test"] = TestData.Grid(rows) },
            Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status, AttrFix = d.AttrFix, SizeFix = d.SizeFix,
            StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs, MobSummon = Summon.Value,
        };
        var clock = new ManualClock(10_000);
        var world = new GameWorld(data, clock) { RunActors = false, SpawnMobs = false };
        var map = world.Map("test")!;
        map.Actor.Pump();
        Player Add(int n, int x)
        {
            var row = new CharacterRow
            {
                CharId = 4_100_000 + n, AccountId = 4_200_000 + n, Name = "Fighter" + n, LastMap = "test", LastX = (short)x, LastY = 10,
                SaveMap = "test", SaveX = 20, SaveY = 20, BaseLevel = 50, Zeny = 1000, Hp = 100, MaxHp = 100,
            };
            var p = new Player(new FakeClient(), row.AccountId, 0, row);
            p.Status = data.Status.Calc(p);
            Assert.True(world.TryAddOnline(p));
            map.Actor.Post(() => map.Add(p));
            map.Actor.Pump();
            return p;
        }
        var a = Add(1, 10);
        var b = Add(2, 12);
        ((FakeClient)a.Client).Clear();
        ((FakeClient)b.Client).Clear();
        return new Env(world, clock, map, a, b);
    }

    private static void SetFlag(Env e, int flag, int value)
    {
        var key = ("test", flag);
        if (value == 0) e.World.MapFlags.Values.TryRemove(key, out _); else e.World.MapFlags.Values[key] = value;
        Pvp.FlagChanged(e.World, "test", flag, value != 0);
        e.Map.Actor.Pump();
    }

    // ------------------------------------------------------------------ map property and ranking

    [Fact]
    public void EnteringAPlainMapSendsUseCartAndSunMoonStar()
    {
        var e = New();
        var p = Pvp.EnterPacket(e.A);
        Assert.Equal(0, p.Property);
        Assert.Equal((1u << 9) | (1u << 10), p.Flags);
    }

    [Fact]
    public void PvpOnSendsTheFreePvpZoneAndStartsTheRanking()
    {
        var e = New();
        SetFlag(e, MapFlags.Pvp, 1);
        var prop = e.Ca.Of<ZcMappropertyR2>().Last();
        Assert.Equal(Pvp.PropertyFreePvpZone, prop.Property);
        Assert.Equal(1u, prop.Flags & 1u); // PARTY
        Assert.Equal(1u << 5, prop.Flags & (1u << 5)); // COUNT_PK
        Assert.Equal(1u << 4, prop.Flags & (1u << 4)); // DISABLE_LOCKON (versus map)
        Assert.Equal(5, PvpState.Of(e.A).Point);
        Assert.Empty(e.Ca.Of<ZcNotifyRanking>());
        e.Advance(200); // pc_calc_pvprank_timer after 200 ms
        var rank = e.Ca.Of<ZcNotifyRanking>().First(r => r.Aid == (uint)e.A.Id);
        Assert.Equal((1u, 2u), (rank.Ranking, rank.Total));
    }

    [Fact]
    public void HideStopsTheRankingTimerAndShowingRegistersItAgain()
    {
        // macro50: ACMD_FUNC(hide) (atcommand.cpp:1137-1159): hiding on a PvP map deletes pvp_timer, showing again adds
        // it at 200 ms; the hidden GM is not counted in users_pvp
        var e = New();
        SetFlag(e, MapFlags.Pvp, 1);
        e.Advance(200);
        Assert.True(PvpState.Of(e.A).TimerRunning);
        e.On(() => Units.GmHide.Toggle(e.Map, e.A, null));
        Assert.False(PvpState.Of(e.A).TimerRunning);
        Assert.Equal(1, e.On(() => Pvp.UsersPvp(e.Map)));
        e.Ca.Clear();
        e.Advance(Pvp.CalcRankInterval * 2);
        Assert.DoesNotContain(e.Ca.Of<ZcNotifyRanking>(), r => r.Aid == (uint)e.A.Id);
        e.On(() => Units.GmHide.Toggle(e.Map, e.A, null));
        Assert.True(PvpState.Of(e.A).TimerRunning);
        e.Advance(200); // pc_calc_pvprank_timer ran (same rank: no packet) and set the next one
        Assert.True(PvpState.Of(e.A).TimerRunning);
    }

    [Fact]
    public void PvpOnClearsGvgAndBattleground()
    {
        var e = New();
        e.World.MapFlags.Values[("test", MapFlags.Gvg)] = 1;
        e.World.MapFlags.Values[("test", MapFlags.Battleground)] = 1;
        SetFlag(e, MapFlags.Pvp, 1);
        Assert.False(e.World.MapFlags.On("test", MapFlags.Gvg));
        Assert.False(e.World.MapFlags.On("test", MapFlags.Battleground));
    }

    [Fact]
    public void PvpOffRemovesTheCounter()
    {
        var e = New();
        SetFlag(e, MapFlags.Pvp, 1);
        e.Advance(200);
        e.Ca.Clear();
        SetFlag(e, MapFlags.Pvp, 0);
        var stop = Assert.Single(e.Ca.Of<ZcNotifyRanking>(), r => r.Aid == (uint)e.A.Id);
        Assert.Equal((0u, 0u), (stop.Ranking, stop.Total)); // clif_pvpset(sd, 0, 0, 2)
        Assert.Equal(Pvp.PropertyNothing, e.Ca.Of<ZcMappropertyR2>().Last().Property);
    }

    [Fact]
    public void AKillOnAPvpMapMovesPointsAndTheLoserComesBack()
    {
        var e = New();
        SetFlag(e, MapFlags.Pvp, 1);
        e.Advance(200);
        e.On(() => Combat.StatusDamage(e.Map, e.A, e.B, e.B.Character.Hp, 0));
        Assert.Equal((6, 1), (PvpState.Of(e.A).Point, PvpState.Of(e.A).Won));
        Assert.Equal((0, 1), (PvpState.Of(e.B).Point, PvpState.Of(e.B).Lost));
        Assert.False(PvpState.Of(e.B).RespawnPending); // 0 points: not below zero
        e.Advance(1000);
        Assert.Equal(2u, e.Ca.Of<ZcNotifyRanking>().Last(r => r.Aid == (uint)e.B.Id).Ranking); // B is now second
        e.On(() => Status.PlayerCommands.Revive(e.Map, e.B, 100, 100));
        e.On(() => Combat.StatusDamage(e.Map, e.A, e.B, e.B.Character.Hp, 0));
        Assert.Equal(-5, PvpState.Of(e.B).Point);
        Assert.True(PvpState.Of(e.B).RespawnPending); // pc_respawn_timer after 1 s
    }

    [Fact]
    public void NightmareDropLinesAreParsedLikeNpcParseMapflag()
    {
        var e = New();
        var f = e.World.MapFlags;
        Assert.Null(Pvp.AddNightmareDrop(f, e.World.Data.Items, "test", "random,equip,300", true));
        Assert.Null(Pvp.AddNightmareDrop(f, e.World.Data.Items, "test", "501,inventory,10000", true));
        Assert.NotNull(Pvp.AddNightmareDrop(f, e.World.Data.Items, "test", "999999,all,100", true)); // invalid item id
        var drops = Pvp.NightmareDrops(f, "test");
        Assert.Equal([new NightmareDrop(-1, NightmareDropType.Equip, 300), new NightmareDrop(501, NightmareDropType.Inventory, 10000)], drops);
        Assert.True(f.On("test", Pvp.MfPvpNightmareDrop));
    }

    // ------------------------------------------------------------------ duels

    [Fact]
    public void ADuelMakesItsMembersEnemiesAndNothingElse()
    {
        var e = New();
        var d = e.World.Duels;
        Assert.Equal((true, e.World.Data.Msg(354)), Lines(d.CommandDuel(e.A, "Fighter2", "@duel")));
        Assert.Equal(PvpState.Of(e.A).DuelGroup, PvpState.Of(e.B).DuelInvite);
        Assert.False(Combat.IsEnemy(e.A, e.B)); // B only invited
        Assert.Equal([e.World.Data.Msg(361)], d.CommandAccept(e.B));
        Assert.True(Combat.IsEnemy(e.A, e.B));
        Assert.True(Combat.IsEnemy(e.B, e.A));
        var mob = e.World.Data.Mobs.Get(1002)!;
        var md = e.On(() =>
        {
            var m = new Mob(e.World.NewUnitId(), mob, null, mob.Name, 0, 11, 11);
            Spawner.Spawn(e.Map, m);
            return m;
        });
        Assert.False(Combat.IsEnemy(e.A, md)); // You can't target anything out of your duel
        Assert.Equal([e.World.Data.Msg(359)], d.CommandLeave(e.A));
        Assert.True(Combat.IsEnemy(e.A, md));
        Assert.Equal(1, d.CountTotal()); // the duel stays with B in it
    }

    private static (bool, string) Lines((bool Ok, List<string> Lines) r) => (r.Ok, string.Join("\n", r.Lines));

    [Fact]
    public void DuelCommandsAnswerWithTheAtcommandMessages()
    {
        var e = New();
        var d = e.World.Duels;
        var msg = e.World.Data;
        Assert.Equal([msg.Msg(358)], d.CommandLeave(e.A)); // @leave without @duel
        Assert.Equal([msg.Msg(362)], d.CommandReject(e.A)); // @reject without invitation
        Assert.Equal([msg.Msg(360)], d.CommandAccept(e.A)); // @accept without invitation
        Assert.Equal((true, msg.Msg(357)), Lines(d.CommandDuel(e.A, "1", "@duel"))); // Invalid value.
        Assert.Equal((true, msg.Msg(352)), Lines(d.CommandDuel(e.A, "Nobody", "@duel"))); // Player not found.
        var (ok, lines) = d.CommandInvite(e.A, "", "@invite");
        Assert.False(ok); // return -1: "%s failed." follows
        Assert.Equal([msg.Messages.Format(435, "@invite")], lines);
        Assert.Equal((true, ""), Lines(d.CommandDuel(e.A, "3", "@duel"))); // a duel for 3
        Assert.Equal(3, d.Get(PvpState.Of(e.A).DuelGroup)!.MaxPlayersLimit);
        Assert.Contains(e.Ca.Of<ZcNpcChat>(), c => c.Color == GameConstants.ColorLightGreen); // " -- Duel has been created (@invite/@leave) --"
    }

    [Fact]
    public void DyingLeavesTheDuel()
    {
        var e = New();
        var d = e.World.Duels;
        d.CommandDuel(e.A, "Fighter2", "@duel");
        d.CommandAccept(e.B);
        e.On(() => Combat.StatusDamage(e.Map, e.A, e.B, e.B.Character.Hp, 0));
        Assert.Equal(0, PvpState.Of(e.B).DuelGroup); // duel_autoleave_when_die
        Assert.NotEqual(0, PvpState.Of(e.A).DuelGroup);
    }

    // ------------------------------------------------------------------ battlegrounds

    [Fact]
    public void BattlegroundTeamsDecideWhoIsAnEnemy()
    {
        var e = New();
        e.World.MapFlags.Values[("test", MapFlags.Battleground)] = 1;
        var bgs = e.World.Battlegrounds;
        var t1 = bgs.Create("test", new BattlegroundTeamInfo(5, 5, "", "", "", ""));
        var t2 = bgs.Create("test", new BattlegroundTeamInfo(30, 30, "", "", "", ""));
        Assert.Equal((1, 2), (t1, t2));
        Assert.True(e.On(() => bgs.Join(t1, e.A, false)));
        Assert.True(e.On(() => bgs.Join(t2, e.B, false)));
        Assert.False(e.On(() => bgs.Join(t2, e.A, false))); // already in a team
        Assert.True(Combat.IsEnemy(e.A, e.B));
        Assert.Equal((1, 1), (bgs.AreaUsers(t1, "test", 0, 0, 39, 39), bgs.AreaUsers(t2, "test", 0, 0, 39, 39)));
        Assert.Equal(0, bgs.AreaUsers(t1, "test", 0, 0, 5, 5));
        e.On(() => { bgs.Leave(e.B, false, false); bgs.Join(t1, e.B, false); }); // leaving warps B to the save point
        Assert.False(Combat.IsEnemy(e.A, e.B)); // same team
        Assert.Equal([e.A.Id, e.B.Id], bgs.MemberIds(t1));
    }

    [Fact]
    public void LoadingABattlegroundMapShowsTheOwnCampBeforeTheMapProperty()
    {
        // clif_parse_LoadEndAck -> clif_spawn -> clif_sendbgemblem_area goes to AREA, the player included
        // (clif.cpp:1721-1722, 10816, 18558-18567), before clif_map_property. Live batch 41: rAthena sent the player's own
        // ZC_BATTLEFIELD_NOTIFY_CAMPINFO on entering bat_a01; ro_server only sent it to the others.
        var e = New();
        e.World.MapFlags.Values[("test", MapFlags.Battleground)] = 1;
        var bgs = e.World.Battlegrounds;
        var t = bgs.Create("test", new BattlegroundTeamInfo(5, 5, "", "", "", ""));
        Assert.True(e.On(() => bgs.Join(t, e.A, false)));
        e.Ca.Clear();
        e.Map.Actor.Post(() => EnterSequence.LoadEnd(e.A, e.World.Data, connectNew: false));
        e.Map.Actor.Pump();
        var sent = e.Ca.Sent.ToList();
        var camp = sent.FindIndex(x => x is ZcBattlefieldNotifyCampinfo c && c.Aid == (uint)e.A.Id && c.Camp == t);
        Assert.True(camp >= 0);
        Assert.True(camp < sent.FindIndex(x => x is ZcMappropertyR2));
    }

    [Fact]
    public void JoiningSendsTheHpAndTheMinimapDot()
    {
        var e = New();
        var bgs = e.World.Battlegrounds;
        var t = bgs.Create("test", new BattlegroundTeamInfo(5, 5, "", "", "", ""));
        e.On(() => bgs.Join(t, e.A, false));
        e.On(() => bgs.Join(t, e.B, false));
        var hp = Assert.Single(e.Ca.Of<ZcBattlefieldNotifyHp2>(), h => h.Aid == (uint)e.B.AccountId);
        Assert.Equal((e.B.Character.Hp, e.B.Character.MaxHp), (hp.Hp, hp.MaxHp));
        var dot = Assert.Single(e.Ca.Of<ZcBattlefieldNotifyPosition>(), p => p.Aid == (uint)e.B.AccountId);
        Assert.Equal((12, 10), ((int)dot.X, (int)dot.Y));
        Assert.Contains(e.Cb.Of<ZcNotifyHpToGroupm>(), h => h.Aid == (uint)e.A.AccountId); // clif_hpmeter_single of the others
        e.Ca.Clear();
        Assert.Equal(1, e.On(() => bgs.Leave(e.B, false, false)));
        var chat = Assert.Single(e.Ca.Of<ZcBattlefieldChat>());
        Assert.Equal("Server: Fighter2 is leaving the battlefield...", Encoding.Latin1.GetString(chat.Message));
        Assert.Contains(e.Ca.Of<ZcBattlefieldNotifyPosition>(), p => p.Aid == (uint)e.B.AccountId && p.X == -1 && p.Y == -1);
    }

    [Fact]
    public void AMemberStillLoadingTheMapGetsTheTeamsDots()
    {
        // clif_send BG_SAMEMAP compares sd->m (clif.cpp:701-702), which pc_setpos sets before the client loads the map:
        // live batch 41 bg1 showed the dots of the others to a player who had not sent LoadEnd yet.
        var e = New();
        var bgs = e.World.Battlegrounds;
        var t = bgs.Create("test", new BattlegroundTeamInfo(5, 5, "", "", "", ""));
        e.On(() => bgs.Join(t, e.A, false));
        e.On(() => bgs.Join(t, e.B, false));
        e.On(() => e.Map.Remove(e.A, VanishType.Teleport));
        e.A.PendingMap = e.Map; // warped here, not loaded yet
        e.Ca.Clear();
        e.On(() => bgs.SendXy(e.B));
        Assert.Single(e.Ca.Of<ZcBattlefieldNotifyPosition>(), p => p.Aid == (uint)e.B.AccountId);
    }

    [Fact]
    public void BattlegroundDamageFollowsTheBgRates()
    {
        var e = New();
        var data = e.World.Data;
        const int bfShort = 0x10, bfLong = 0x40, bfSkill = 0x100, bfWeapon = 0x1, bfMagic = 0x2;
        Assert.Equal(80, Battlegrounds.CalcBgDamage(e.A, e.B, 100, 0, bfWeapon | bfShort, data)); // bg_short_attack_damage_rate
        Assert.Equal(80, Battlegrounds.CalcBgDamage(e.A, e.B, 100, 0, bfWeapon | bfLong, data));
        Assert.Equal(60, Battlegrounds.CalcBgDamage(e.A, e.B, 100, 5, bfSkill | bfWeapon, data)); // bg_weapon_attack_damage_rate
        Assert.Equal(60, Battlegrounds.CalcBgDamage(e.A, e.B, 100, 19, bfSkill | bfMagic, data));
        Assert.Equal(1, Battlegrounds.CalcBgDamage(e.A, e.B, 1, 0, bfWeapon | bfShort, data)); // min 1 damage
        Assert.Equal(0, Battlegrounds.CalcBgDamage(e.A, e.B, 0, 0, bfWeapon | bfShort, data));
        // WoeBattle.GvgDamage applies it on battleground maps only
        Assert.Equal(100, WoeBattle.GvgDamage(e.A, e.B, 100, 0, bfWeapon | bfShort, data));
        e.World.MapFlags.Values[("test", MapFlags.Battleground)] = 1;
        Assert.Equal(80, WoeBattle.GvgDamage(e.A, e.B, 100, 0, bfWeapon | bfShort, data));
    }

    [Fact]
    public void TeamMonstersIgnoreTheirOwnTeam()
    {
        var e = New();
        var bgs = e.World.Battlegrounds;
        var t = bgs.Create("-", BattlegroundTeamInfo.Empty);
        e.On(() => bgs.Join(t, e.A, false));
        var id = e.On(() => bgs.SpawnMob(e.Map, 20, 20, "Barricade", 1002, "", t));
        var md = e.On(() => (Mob)e.Map.Find(id)!);
        Assert.Equal(t, Battlegrounds.BgIdOf(md));
        Assert.False(Battlegrounds.CanHitBgTarget(e.A, md, 0)); // same team
        Assert.True(Battlegrounds.CanHitBgTarget(e.B, md, 0));
        Assert.Equal(0, Battlegrounds.CalcBgDamage(e.A, md, 100, 0, 0x11, e.World.Data));
        Assert.Equal("test", bgs.MobMap(id));
        e.On(() => Combat.StatusDamage(e.Map, e.A, md, md.Hp, 0)); // dies: off the map
        Assert.Null(bgs.MobMap(id));
    }

    [Fact]
    public void ACemeteryTeamRevivesItsDeadThere()
    {
        var e = New();
        e.World.MapFlags.Values[("test", MapFlags.Battleground)] = 1;
        var bgs = e.World.Battlegrounds;
        var t = bgs.Create("test", new BattlegroundTeamInfo(30, 30, "", "", "", ""));
        e.On(() => bgs.Join(t, e.B, false));
        Assert.True(bgs.HasCemetery(e.B));
        e.On(() => Combat.StatusDamage(e.Map, e.A, e.B, e.B.Character.Hp, 0));
        Assert.True(PvpState.Of(e.B).RespawnPending);
        e.Advance(1000);
        Assert.False(e.B.IsDead); // status_revive(sd, 1, 100)
        Assert.Equal(Math.Max(1, e.B.Character.MaxHp / 100), e.B.Character.Hp);
    }

    [Fact]
    public void DeletingATeamClearsItsMembers()
    {
        var e = New();
        var bgs = e.World.Battlegrounds;
        var t = bgs.Create("-", BattlegroundTeamInfo.Empty);
        e.On(() => { bgs.Join(t, e.A, false); bgs.Join(t, e.B, false); });
        Assert.True(bgs.Delete(t));
        Assert.Equal((0, 0), (Battlegrounds.BgIdOf(e.A), Battlegrounds.BgIdOf(e.B)));
        Assert.False(bgs.Delete(t));
        Assert.Equal(1, bgs.Create("-", BattlegroundTeamInfo.Empty)); // the lowest free id again
    }

    [Fact]
    public void GvgAndBattlegroundMapsCutThePlayersFlee()
    {
        // status_calc_flee (status.cpp:7614-7621): gvg_flee_penalty on a GvG map, else bg_flee_penalty, both 20
        var e = New();
        var flee = e.World.Data.Status.Calc(e.A).Flee;
        e.World.MapFlags.Values[("test", MapFlags.Battleground)] = 1;
        Assert.Equal(flee - flee * 20 / 100, e.World.Data.Status.Calc(e.A).Flee);
        e.A.FleeMap = "prontera"; // LoadEnd did not refresh FLEE for this map yet: a recalculation keeps the old map's
        Assert.Equal(flee, e.World.Data.Status.Calc(e.A).Flee);
        e.A.FleeMap = null;
        var low = New(BattleConfig.FromValues(new Dictionary<string, int> { ["bg_flee_penalty"] = 50, ["gvg_flee_penalty"] = 10 }));
        var lowFlee = low.World.Data.Status.Calc(low.A).Flee;
        low.World.MapFlags.Values[("test", MapFlags.Battleground)] = 1;
        Assert.Equal(lowFlee - lowFlee * 50 / 100, low.World.Data.Status.Calc(low.A).Flee);
        low.World.MapFlags.Values[("test", MapFlags.Gvg)] = 1; // the GvG penalty wins
        Assert.Equal(lowFlee - lowFlee * 10 / 100, low.World.Data.Status.Calc(low.A).Flee);
    }

    [Fact]
    public void ScoresGoToTheMapAndToPlayersEnteringItWithFlagTwo()
    {
        var e = New();
        var bgs = e.World.Battlegrounds;
        bgs.UpdateScore("test", 3, 7);
        e.Map.Actor.Pump();
        var point = e.Ca.Of<ZcBattlefieldNotifyPoint>().Last();
        Assert.Equal((3, 7), ((int)point.PointCampA, (int)point.PointCampB));
        e.World.MapFlags.Values[("test", MapFlags.Battleground)] = 2;
        e.Ca.Clear();
        e.On(() => bgs.ChangeMap(e.Map, e.A));
        Assert.Equal(Battlegrounds.MapTypeBattlefield, Assert.Single(e.Ca.Of<ZcNotifyMapproperty2>()).Type);
        Assert.Single(e.Ca.Of<ZcBattlefieldNotifyPoint>());
    }

    // ------------------------------------------------------------------ NPC waiting rooms

    private static Npc AddNpc(Env e)
    {
        var nd = e.World.AddNpc(new NpcSpawn
        {
            Subtype = NpcSubtype.Script, Map = "test", X = 14, Y = 10, Name = Encoding.Latin1.GetBytes("Arena Guide"), ExName = "guide", Class = 111,
        });
        e.Map.Actor.Pump();
        return nd;
    }

    [Fact]
    public void AnNpcWaitingRoomChecksLevelAndZenyAndRunsItsEvent()
    {
        var e = New();
        var nd = AddNpc(e);
        var events = new List<RoServer.GameApi.GameEvent>();
        e.Map.RaiseEvent = events.Add;
        Assert.Null(e.On(() => ChatRooms.CreateNpc(e.Map, nd, "Arena"u8, 3, true, 2, "guide::OnStart", 500, 40, 60, e.World.NewUnitId(), "guide")));
        Assert.NotNull(e.On(() => ChatRooms.CreateNpc(e.Map, nd, "Again"u8, 3, true, 2, "", 0, 1, 99, e.World.NewUnitId(), "guide"))); // already has one
        var cd = e.On(() => ChatRooms.OfNpc(e.Map, nd))!;
        var entry = e.Ca.Of<ZcRoomNewentry>().Last();
        Assert.Equal((nd.Id, 1, 2), (entry.Owner, (int)entry.Users, (int)entry.Type)); // the NPC counts; STATUSROOM_ARENA
        e.A.Character.BaseLevel = 30;
        Assert.False(e.On(() => ChatRooms.Join(e.Map, e.A, cd.Id, [])));
        Assert.Equal((byte)EnterRoomResult.TooLowLevel, e.Ca.Of<ZcRefuseEnterRoom>().Last().Result);
        e.A.Character.BaseLevel = 50;
        e.A.Character.Zeny = 100;
        Assert.False(e.On(() => ChatRooms.Join(e.Map, e.A, cd.Id, [])));
        Assert.Equal((byte)EnterRoomResult.NoZeny, e.Ca.Of<ZcRefuseEnterRoom>().Last().Result);
        e.A.Character.Zeny = 1000;
        Assert.True(e.On(() => ChatRooms.Join(e.Map, e.A, cd.Id, [])));
        var enter = e.Ca.Of<ZcEnterRoom>().Last();
        Assert.Equal(["Arena Guide", "Fighter1"], enter.Members.Select(m => Encoding.Latin1.GetString(m.Name)));
        Assert.Equal([0u, 1u], enter.Members.Select(m => m.Flag));
        Assert.Empty(events);
        Assert.True(e.On(() => ChatRooms.Join(e.Map, e.B, cd.Id, [])));
        var ev = Assert.IsType<RoServer.GameApi.PlayerNpcEvent>(Assert.Single(events)); // chat_triggerevent: 2 users
        Assert.Equal(("guide::OnStart", 0), (ev.Event, ev.CharId));
        // the room is full at limit - 1 users (the NPC takes a place)
        e.On(() => ChatRooms.DisableEvent(cd));
        Assert.Equal(0x82, cd.Trigger);
        e.On(() => ChatRooms.EnableEvent(cd));
        Assert.Equal(2, events.Count);
        // the room stays when everyone leaves
        e.On(() => ChatRooms.NpcKickAll(cd));
        Assert.Equal(0, cd.UserCount);
        Assert.Same(cd, e.On(() => ChatRooms.OfNpc(e.Map, nd)));
        Assert.True(e.On(() => ChatRooms.DeleteNpc(e.Map, nd)));
        Assert.Null(e.On(() => ChatRooms.OfNpc(e.Map, nd)));
    }

    [Fact]
    public void ANpcRoomIsFullOneUserEarlier()
    {
        var e = New();
        var nd = AddNpc(e);
        e.On(() => ChatRooms.CreateNpc(e.Map, nd, "Duo"u8, 2, true, 2, "", 0, 1, 275, e.World.NewUnitId(), "guide"));
        var cd = e.On(() => ChatRooms.OfNpc(e.Map, nd))!;
        Assert.True(e.On(() => ChatRooms.Join(e.Map, e.A, cd.Id, [])));
        Assert.False(e.On(() => ChatRooms.Join(e.Map, e.B, cd.Id, []))); // users + 1 >= limit
        Assert.Equal((byte)EnterRoomResult.Full, e.Cb.Of<ZcRefuseEnterRoom>().Last().Result);
    }

    [Fact]
    public void WaitingRoomTeamsComeFromTheRoom()
    {
        var e = New();
        var nd = AddNpc(e);
        e.On(() => ChatRooms.CreateNpc(e.Map, nd, "BG"u8, 10, true, 10, "", 0, 1, 275, e.World.NewUnitId(), "guide"));
        var cd = e.On(() => ChatRooms.OfNpc(e.Map, nd))!;
        e.On(() => { ChatRooms.Join(e.Map, e.A, cd.Id, []); ChatRooms.Join(e.Map, e.B, cd.Id, []); });
        var bgs = e.World.Battlegrounds;
        var t = bgs.Create("test", BattlegroundTeamInfo.Empty);
        foreach (var p in cd.Members.ToList()) e.On(() => bgs.Join(t, p, false));
        Assert.Equal([e.A.Id, e.B.Id], bgs.MemberIds(t));
    }

    // ------------------------------------------------------------------ guardians

    [Fact]
    public void RandomIdPicksFromTheSummonGroup()
    {
        var db = Summon.Value;
        var rnd = new SeededRandom(7);
        for (var i = 0; i < 20; i++)
        {
            var id = db.RandomId(MobSummonDb.PoringBox, MobSummonDb.Rmf.DbRate, 0, rnd);
            Assert.NotEqual(0, id);
            Assert.NotNull(TestData.Mobs.Get(id));
        }
        string? error = null;
        Assert.Equal(0, db.RandomId(99, MobSummonDb.Rmf.DbRate, 0, rnd, error: m => error = m)); // no such group
        Assert.NotNull(error);
    }
}
