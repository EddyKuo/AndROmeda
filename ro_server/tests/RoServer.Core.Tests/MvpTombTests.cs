// MvP tombs (Units/MvpTomb.cs): the tomb a monster of a boss_monster spawn line leaves where it died, shown after
// mvp_tomb_delay, the killer's name and the time of death in its dialog, gone when the monster respawns.
// rathena src/map/mob.cpp:147-257 (mvptomb_setdelayspawn, mvptomb_delayspawn, mvptomb_create, mvptomb_destroy),
// 1213-1215 (mob_spawn), 3647-3649 (mob_dead), src/map/npc.cpp:2182-2210, 2272-2273 (run_tomb), src/map/unit.cpp:4130-4131,
// conf/battle/monster.conf:274-280, conf/msg_conf/map_msg.conf 656-661 (commit 1c33058).
using System.Text;
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class MvpTombTests
{
    private const int TombClass = 565;

    private sealed class Clock21 : TimeProvider
    {
        // 2026-12-21 13:05 UTC, 21:05 in the test zone
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 21, 13, 5, 30, TimeSpan.Zero);
        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("test+8", TimeSpan.FromHours(8), "test+8", "test+8");
    }

    private static readonly Lazy<MsgTable> Messages = new(() => MsgTable.Load(TestData.Paths));

    private sealed class Setup
    {
        public MobWarpTests.Env Env { get; }
        public Mob Md { get; }
        public Player Killer { get; }

        public Setup(bool boss = true, string aegis = "MOONLIGHT", Action<MobWarpTests.Env>? before = null)
        {
            var mob = TestData.Mobs.Get(aegis)!;
            // a fixed-cell line: boss_monster with xs = ys = 1 keeps the cell (mob.cpp:1142)
            var line = new SpawnData("src", 20, 20, 1, 1, "--en--", mob.Id, 1, 3_600_000, 0, "", -1, 0, -1, boss, "test.txt", 1);
            Env = new MobWarpTests.Env(mobWarp: 0, spawns: [line], messages: Messages.Value);
            Env.World.WallClock = new Clock21();
            before?.Invoke(Env);
            Env.Run(Env.Src, () => Spawner.SpawnAll(Env.Src, Env.Data, Env.World.NewUnitId));
            Md = Assert.Single(Env.Src.LineMobs);
            Killer = MobWarpTests.AddPlayer(Env, Env.Src, 24, 22);
            Client(Killer).Clear();
        }

        public void Kill(Player? by = null) => Env.Run(Env.Src, () => Combat.MobDead(Env.Src, Md, by ?? Killer));

        public Npc? Tomb() => Env.Run(Env.Src, () => Env.Src.Npcs.SingleOrDefault(n => n.Class == TombClass));
    }

    private static FakeClient Client(Player p) => (FakeClient)p.Client;

    private static ZcNotifyStandentry? TombSeen(Player p) =>
        Client(p).Of<ZcNotifyStandentry>().LastOrDefault(e => e.Job == TombClass);

    private static List<string> Dialog(Player p) =>
        [.. Client(p).Of<ZcSayDialog>().Select(d => Encoding.Latin1.GetString(d.Message).TrimEnd('\0'))];

    [Fact]
    public void ABossLineLeavesATombAtItsDeathCellAfterTheDelayWithTheKillerAndTheTime()
    {
        var s = new Setup();
        s.Kill();
        // mvptomb_create: in the map's blocks at once, clif_spawn only from mvptomb_delayspawn (mvp_tomb_delay 9000 ms)
        var tomb = s.Tomb();
        Assert.NotNull(tomb);
        Assert.Equal((20, 20), (tomb!.X, tomb.Y));
        Assert.Equal("Tomb", Encoding.Latin1.GetString(tomb.Name)); // msg_txt 656
        s.Env.Advance(8_800);
        Assert.Null(TombSeen(s.Killer));
        s.Env.Advance(300);
        var seen = TombSeen(s.Killer);
        Assert.NotNull(seen);
        Assert.Equal((uint)tomb.Id, seen!.Aid);
        Assert.Equal((20, 20), (seen.PosDir.X, seen.PosDir.Y));

        // run_tomb: five clif_scriptmes lines, then clif_scriptclose
        Client(s.Killer).Clear();
        s.Env.Run(s.Env.Src, () => NpcClick.Contact(s.Env.Src, s.Killer, tomb.Id));
        Assert.Equal(
            ["[ ^EE0000Moonlight Flower^000000 ]", "Has met its demise", "Time of death : ^EE000021:05^000000", "Defeated by", "[^EE0000T24^000000]"],
            Dialog(s.Killer));
        var close = Assert.Single(Client(s.Killer).Of<ZcCloseDialog>());
        Assert.Equal((uint)tomb.Id, close.NpcId);
        Assert.True(Client(s.Killer).Of<ZcSayDialog>().All(d => d.NpcId == (uint)tomb.Id));
    }

    [Fact]
    public void TheMvpPlayerNamesTheTombBeforeTheLastHitter()
    {
        // mvptomb_create(md, mvp_sd ? mvp_sd->status.name : first_sd->status.name): the MVP is the top damage dealer
        var s = new Setup();
        var mvp = MobWarpTests.AddPlayer(s.Env, s.Env.Src, 22, 24);
        s.Md.DamageLog.Add(new MobDamageLogEntry(mvp.CharId, 50_000));
        s.Md.DamageLog.Add(new MobDamageLogEntry(s.Killer.CharId, 10));
        s.Kill();
        s.Env.Advance(9_100);
        var tomb = s.Tomb()!;
        Client(s.Killer).Clear();
        s.Env.Run(s.Env.Src, () => NpcClick.Contact(s.Env.Src, s.Killer, tomb.Id));
        Assert.Equal("[^EE0000T22^000000]", Dialog(s.Killer)[^1]);
    }

    [Fact]
    public void APlayerWhoComesLaterSeesTheTomb()
    {
        var s = new Setup();
        s.Kill();
        s.Env.Advance(9_100);
        var tomb = s.Tomb()!;
        var late = MobWarpTests.AddPlayer(s.Env, s.Env.Src, 18, 18); // clif_getareachar_unit on entering the map
        Assert.Equal((uint)tomb.Id, TombSeen(late)?.Aid);
    }

    [Fact]
    public void TheTombGoesWhenTheMonsterRespawns()
    {
        var s = new Setup();
        s.Kill();
        s.Env.Advance(9_100);
        var tomb = s.Tomb()!;
        Client(s.Killer).Clear();
        // mob_spawn: mvptomb_destroy -> clif_clearunit_area(CLR_OUTSIGHT), off the map's NPC list
        s.Env.Run(s.Env.Src, () => Spawner.Spawn(s.Env.Src, s.Md));
        Assert.Null(s.Tomb());
        Assert.Contains(Client(s.Killer).Of<ZcNotifyVanish>(), v => v.Gid == (uint)tomb.Id && v.Type == (byte)VanishType.OutOfSight);
        Assert.Null(s.Env.Run(s.Env.Src, () => s.Env.Src.Find(tomb.Id)));

        // the next death makes a new one
        s.Kill();
        s.Env.Advance(9_100);
        Assert.NotNull(s.Tomb());
    }

    [Fact]
    public void ATombNotYetShownIsDroppedWithoutEverShowing()
    {
        var s = new Setup();
        s.Kill();
        s.Env.Run(s.Env.Src, () => Spawner.Spawn(s.Env.Src, s.Md));
        s.Env.Advance(9_100);
        Assert.Null(s.Tomb());
        Assert.Null(TombSeen(s.Killer));
    }

    [Fact]
    public void ANormalSpawnLineLeavesNoTomb()
    {
        // md->spawn->state.boss: only boss_monster lines, even for an MVP
        var s = new Setup(boss: false);
        s.Kill();
        s.Env.Advance(9_100);
        Assert.Null(s.Tomb());
    }

    [Fact]
    public void ASummonedBossLeavesNoTomb()
    {
        // @monster / script monsters have no md->spawn: mob_dead returns before the tomb (mob.cpp:3640-3645)
        var s = new Setup();
        var summoned = s.Env.AddMob(s.Env.Src, "PHREEONI", 10, 10);
        s.Env.Run(s.Env.Src, () => Combat.MobDead(s.Env.Src, summoned, s.Killer));
        s.Env.Advance(9_100);
        Assert.Null(s.Tomb());
        Assert.Null(TombSeen(s.Killer));
    }

    [Fact]
    public void NoTombOnANotombMap()
    {
        var s = new Setup(before: env => env.World.MapFlags.Values[("src", MapFlags.NoTomb)] = 1);
        s.Kill();
        s.Env.Advance(9_100);
        Assert.Null(s.Tomb());
    }

    [Fact]
    public void NoTombWhenMvpTombEnabledIsOff()
    {
        var s = new Setup(before: env => Assert.True(env.Data.Battle.Set("mvp_tomb_enabled", "no")));
        s.Kill();
        s.Env.Advance(9_100);
        Assert.Null(s.Tomb());
    }

    [Fact]
    public void MvpTombDelayComesFromTheBattleConfig()
    {
        var s = new Setup(before: env => Assert.True(env.Data.Battle.Set("mvp_tomb_delay", "2000")));
        s.Kill();
        s.Env.Advance(1_800);
        Assert.Null(TombSeen(s.Killer));
        s.Env.Advance(300);
        Assert.NotNull(TombSeen(s.Killer));
    }
}
