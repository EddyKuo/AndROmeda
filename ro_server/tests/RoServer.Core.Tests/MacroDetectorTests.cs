// macro50: the macro detector, as rathena (commit 1c33058) does it: src/map/pc.cpp:15703-15974 (the check, its tries and
// timeout, the punishment), 15671-15701 (pc_jail), src/map/status.cpp:11704-11720, 13769-13772, 14564-14569 (SC_JAILED),
// src/map/clif.cpp:25141-25387 (the packets), src/map/pc.cpp:15976-16097 (captcha_db.yml).
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Tests.Rewards;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class MacroDetectorTests
{
    private static int _nextAid = 5_600_000;

    private sealed class FakeLogin : ILoginRequests
    {
        public List<(int Reporter, string Name, LoginOperation Op, int Seconds)> Calls { get; } = [];
        public void Request(int reporterAid, string targetName, LoginOperation op, int seconds) => Calls.Add((reporterAid, targetName, op, seconds));
    }

    private sealed class FakeVars : Items.ICharVariables
    {
        public Dictionary<(int, string), long> Values { get; } = [];
        public bool IsLoaded(int charId) => true;
        public long GetNum(int charId, string name) => Values.GetValueOrDefault((charId, name));
        public bool SetNum(int charId, string name, long value) { Values[(charId, name)] = value; return true; }
    }

    private sealed class Env
    {
        public GameWorld World { get; }
        public MapInstance Map { get; }
        public ManualClock Clock { get; } = new(10_000);
        public FakeLogin Login { get; } = new();
        public FakeVars Vars { get; } = new();
        public FakeAchievementScripts Scripts { get; } = new((_, _, _) => true);

        public Env(int punishment = 0, int punishmentTime = 0, bool image = true)
        {
            var d = TestData.Data();
            var battle = BattleConfig.FromValues(new Dictionary<string, int>
            {
                ["macro_detection_retry"] = 3, ["macro_detection_timeout"] = 60000,
                ["macro_detection_punishment"] = punishment, ["macro_detection_punishment_time"] = punishmentTime,
            });
            var rows = Enumerable.Repeat(new string('.', 100), 100).ToArray();
            var data = new GameData
            {
                Items = d.Items, Jobs = d.Jobs, Refine = d.Refine, Battle = battle, Status = d.Status, AttrFix = d.AttrFix,
                SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
                StatusChanges = SkillData_.StatusChanges, MapIndex = MapIndexDb.Load(TestData.Paths),
                Maps = new Dictionary<string, MapCells> { ["prontera"] = Named("prontera", rows), [Jail.MapName] = Named(Jail.MapName, rows) },
            };
            if (image) data.Captcha.Add(Enumerable.Range(0, 2500).Select(i => (byte)i).ToArray(), "answer", "bonus;");
            World = new GameWorld(data, Clock) { RunActors = false, SpawnMobs = false, LoginRequests = Login, CharVariables = Vars };
            World.Achievements.Scripts = Scripts;
            Map = World.Map("prontera")!;
            Map.Actor.Pump();
        }

        private static MapCells Named(string name, string[] rows)
        {
            var c = TestData.Grid(rows);
            return new MapCells(name, c.Width, c.Height, c.Gat);
        }

        public void Run(Action a)
        {
            Map.Actor.Post(a);
            Map.Actor.Pump();
        }

        public void Advance(long ms)
        {
            Clock.Advance(ms);
            foreach (var m in World.LoadedMaps.ToList()) m.Actor.Pump();
            foreach (var m in World.LoadedMaps.ToList()) m.Actor.Pump(); // jobs one map posted to another
        }

        public Player Add(out FakeClient client, int x = 50, int y = 50, int group = 0)
        {
            var aid = Interlocked.Increment(ref _nextAid);
            client = new FakeClient();
            var row = new CharacterRow
            {
                CharId = aid - 5_000_000, AccountId = aid, Name = "M" + aid, LastMap = "prontera", LastX = (short)x, LastY = (short)y,
                SaveMap = "prontera", SaveX = 10, SaveY = 10,
            };
            var p = new Player(client, aid, group, row);
            p.Status = World.Data.Status.Calc(p);
            Assert.True(World.TryAddOnline(p));
            Run(() => Map.Add(p));
            client.Clear();
            return p;
        }
    }

    [Fact]
    public void TheCheckSendsTheImageInChunksAndHoldsThePlayer()
    {
        var env = new Env();
        var p = env.Add(out var c);
        env.Run(() => MacroDetector.Process(env.Map, p, 1234));
        Assert.Equal(2500, c.Of<ZcApplyMacroDetector>().Single().ImageSize);
        Assert.Equal(new[] { 1024, 1024, 452 }, c.Of<ZcApplyMacroDetectorCaptcha>().Select(x => x.ImageData.Count).ToArray());
        Assert.Equal(ScriptUnits.PcBlockAll | ScriptUnits.PcBlockImmune, ScriptUnits.BlockOf(p));
        var st = MacroDetectState.Of(p);
        Assert.Equal((3, 1234), (st.Retry, st.ReporterAid));
        // the client got the image: the tries left and the timeout
        env.Run(() => MacroDetector.DownloadAck(env.Map, p));
        var show = c.Of<ZcReqAnswerMacroDetector>().Single();
        Assert.Equal((3, 60000), (show.RetryCount, show.Timeout));
        // a second check while one runs does nothing
        c.Clear();
        env.Run(() => MacroDetector.Process(env.Map, p, 99));
        Assert.Empty(c.Sent);
        Assert.Equal(1234, st.ReporterAid);
    }

    [Fact]
    public void NoImagesNoCheck()
    {
        var env = new Env(image: false);
        var p = env.Add(out var c);
        env.Run(() => MacroDetector.Process(env.Map, p));
        Assert.Empty(c.Sent);
        Assert.Equal(0, ScriptUnits.BlockOf(p));
        env.Run(() => MacroDetector.DownloadAck(env.Map, p)); // retry 0: no answer window
        Assert.Empty(c.Sent);
    }

    [Fact]
    public void TheRightAnswerFreesThePlayerAndRunsTheBonus()
    {
        var env = new Env();
        var p = env.Add(out var c);
        env.Run(() => MacroDetector.Process(env.Map, p));
        env.Run(() => MacroDetector.Answer(env.Map, p, "wrong"));
        c.Clear();
        env.Run(() => MacroDetector.Answer(env.Map, p, "answer"));
        Assert.Equal(MacroDetector.McdGood, c.Of<ZcCloseMacroDetector>().Single().Status);
        Assert.Equal(0, ScriptUnits.BlockOf(p));
        Assert.Equal(["bonus;"], env.Scripts.Rewards);
        // pc_setreg after the data is cleared: always macro_detection_retry, also after a wrong answer
        Assert.Equal(3, env.Vars.GetNum(p.CharId, "@captcha_retries"));
        Assert.False(MacroDetectState.Of(p).TimerRunning);
        env.Advance(120_000); // no timer left
        Assert.Empty(env.Login.Calls);
    }

    [Fact]
    public void ThreeWrongAnswersBlockTheAccount()
    {
        var env = new Env();
        var p = env.Add(out var c);
        env.Run(() => MacroDetector.Process(env.Map, p, 777));
        env.Run(() => MacroDetector.Answer(env.Map, p, "a"));
        env.Run(() => MacroDetector.Answer(env.Map, p, "b"));
        Assert.Equal(new byte[] { 2, 1 }, c.Of<ZcReqAnswerMacroDetector>().Select(x => x.RetryCount).ToArray());
        env.Run(() => MacroDetector.Answer(env.Map, p, "c"));
        Assert.Equal(MacroDetector.McdIncorrect, c.Of<ZcCloseMacroDetector>().Single().Status);
        Assert.Equal((777, p.Character.Name, LoginOperation.Block, 0), env.Login.Calls.Single()); // punishment_time 0: block
        Assert.Equal(0, ScriptUnits.BlockOf(p));
        Assert.Equal(0, MacroDetectState.Of(p).Retry);
    }

    [Fact]
    public void TimeoutsCountDownThenBanForTheConfiguredMinutes()
    {
        var env = new Env(punishmentTime: 5);
        var p = env.Add(out var c);
        env.Run(() => MacroDetector.Process(env.Map, p));
        env.Advance(59_999);
        Assert.Empty(c.Of<ZcReqAnswerMacroDetector>());
        env.Advance(1);
        Assert.Equal((byte)2, c.Of<ZcReqAnswerMacroDetector>().Single().RetryCount);
        env.Advance(60_000);
        Assert.Empty(env.Login.Calls);
        env.Advance(60_000);
        Assert.Equal(MacroDetector.McdTimeout, c.Of<ZcCloseMacroDetector>().Single().Status);
        Assert.Equal((-1, p.Character.Name, LoginOperation.Ban, 300), env.Login.Calls.Single()); // +5nm: 300 seconds
    }

    [Fact]
    public void AWrongAnswerStartsTheTimeoutAgain()
    {
        // On purpose different: rAthena's addtick_timer adds gettick() + timeout to the timer's tick, so the check never
        // times out after a wrong answer; here the timeout starts again from the answer
        var env = new Env();
        var p = env.Add(out var c);
        env.Run(() => MacroDetector.Process(env.Map, p));
        env.Advance(30_000);
        env.Run(() => MacroDetector.Answer(env.Map, p, "nope"));
        c.Clear();
        env.Advance(59_999);
        Assert.Empty(c.Sent);
        env.Advance(1);
        Assert.Equal((byte)1, c.Of<ZcReqAnswerMacroDetector>().Single().RetryCount);
    }

    [Fact]
    public void LeavingDuringACheckIsTheTimeoutPunishment()
    {
        var env = new Env();
        var p = env.Add(out _);
        env.Run(() => MacroDetector.Process(env.Map, p, 5));
        env.Run(() =>
        {
            env.Map.Remove(p, VanishType.Retired);
            MacroDetector.Disconnect(env.Map, p);
        });
        Assert.Equal((5, p.Character.Name, LoginOperation.Block, 0), env.Login.Calls.Single());
        env.Advance(200_000); // the carried timer went with the punishment
        Assert.Single(env.Login.Calls);
    }

    [Fact]
    public void JailPunishmentClosesTheWindowAsGoodAndJails()
    {
        var env = new Env(punishment: 1);
        var p = env.Add(out var c, 40, 41);
        env.Run(() => MacroDetector.Process(env.Map, p));
        env.Run(() => { for (var i = 0; i < 3; i++) MacroDetector.Answer(env.Map, p, "x"); });
        Assert.Equal(MacroDetector.McdGood, c.Of<ZcCloseMacroDetector>().Single().Status);
        Assert.Empty(env.Login.Calls);
        var jail = p.Sc.Get(Sc.Jailed)!;
        var idx = env.World.Data.MapIndex;
        Assert.Equal(int.MaxValue, jail.Val1);
        Assert.Equal(idx.IndexOf(Jail.MapName), jail.Val2);
        Assert.Equal((idx.IndexOf("prontera"), 40 | (41 << 16)), (jail.Val3, jail.Val4)); // the way back
        Assert.Equal(Jail.MapName, p.PendingMap?.Name);
    }

    [Fact]
    public void JailedWhileLeavingTheServerIsSavedInJailWithoutAWarp()
    {
        // map_quit (MapServer.LeaveAsync): the player is off the map but its PendingMap is still the map it stood on, which
        // also describes a player loading that map (jail55). LeavingServer tells them apart: the jail is only the saved
        // position (pc_setpos on a removed player, then chrif_save), no warp is started.
        var env = new Env(punishment: 1);
        var p = env.Add(out _, 40, 41);
        p.PendingMap = env.Map; // as after a login: PendingMap stays the map entered
        env.Run(() => MacroDetector.Process(env.Map, p, 5));
        env.Run(() =>
        {
            p.LeavingServer = true;
            env.Map.Remove(p, VanishType.Retired);
            MacroDetector.Disconnect(env.Map, p);
        });
        Assert.NotNull(p.Sc.Get(Sc.Jailed));
        Assert.Equal("prontera", p.PendingMap?.Name); // no warp
        Assert.False(p.Rewarp);
        Assert.Equal(Jail.MapName, Jail.LastPoint(p)?.Map);
        var row = new CharacterRow { SaveMap = "prontera" };
        p.SaveTo(row, env.Map);
        Assert.Equal(Jail.MapName, row.LastMap);
    }

    [Fact]
    public void JailTicksDownByMinutesAndSavesInJail()
    {
        var env = new Env();
        var p = env.Add(out _);
        env.Run(() => Jail.Start(env.Map, p, 2));
        var e = p.Sc.Get(Sc.Jailed)!;
        // still on prontera in this test (the warp waits for the client): status_change_timer counts the minutes
        env.Advance(60_000);
        Assert.Equal(1, e.Val1);
        env.Advance(60_000);
        Assert.Null(p.Sc.Get(Sc.Jailed));
        // pc_makesavestatus: a jailed character keeps its last point where it is
        var q = env.Add(out _, 33, 34);
        env.Run(() => Jail.Start(env.Map, q, int.MaxValue));
        Assert.Equal(Jail.MapName, q.PendingMap?.Name);
        var row = new CharacterRow { SaveMap = "prontera" };
        q.SaveTo(row, env.Map); // sec_pri is "nosave SavePoint" in rAthena (npc/mapflag/jail.txt); jailed beats it
        Assert.Equal(Jail.MapName, row.LastMap);
        Assert.Contains(((int)row.LastX, (int)row.LastY), new[] { (49, 75), (24, 75) });
    }

    [Fact]
    public void UploadAddsAnImageAndPreviewSendsItBack()
    {
        var env = new Env(image: false);
        var p = env.Add(out var c);
        env.Run(() => MacroDetector.Register(p, 0, "abcd")); // size 0: refused
        Assert.Equal(1, c.Of<ZcAckUploadMacroDetector>().Single().CaptchaFlag);
        c.Clear();
        env.Run(() => MacroDetector.Register(p, 1500, "abcd"));
        Assert.Equal(0, c.Of<ZcAckUploadMacroDetector>().Single().CaptchaFlag);
        var image = Enumerable.Range(0, 1500).Select(i => (byte)(i * 7)).ToArray();
        env.Run(() => MacroDetector.Upload(env.World.Data, p, image.AsSpan(0, 1024)));
        Assert.Empty(c.Of<ZcCompleteUploadMacroDetectorCaptcha>());
        env.Run(() => MacroDetector.Upload(env.World.Data, p, image.AsSpan(1024)));
        Assert.Single(c.Of<ZcCompleteUploadMacroDetectorCaptcha>());
        var cd = env.World.Data.Captcha.Find(0)!;
        Assert.Equal(image, cd.Image);
        Assert.Equal(("abcd", (string?)null), (cd.Answer, cd.Bonus));
        c.Clear();
        env.Run(() => MacroDetector.Preview(env.World.Data, p, 0));
        var ack = c.Of<ZcAckPreviewMacroDetector>().Single();
        Assert.Equal((0, 1500), (ack.CaptchaFlag, (int)ack.ImageSize));
        Assert.Equal(image, c.Of<ZcPreviewMacroDetectorCaptcha>().SelectMany(x => x.ImageData).Select(b => b.Value).ToArray());
        c.Clear();
        env.Run(() => MacroDetector.Preview(env.World.Data, p, 9));
        Assert.Equal((1, 0), (c.Of<ZcAckPreviewMacroDetector>().Single().CaptchaFlag, (int)c.Of<ZcAckPreviewMacroDetector>().Single().ImageSize));
        Assert.Empty(c.Of<ZcPreviewMacroDetectorCaptcha>());
    }

    [Fact]
    public void AreaSelectListsThePlayersInTheSquare()
    {
        var env = new Env();
        var gm = env.Add(out var c, 50, 50, group: 99);
        var near = env.Add(out _, 53, 47);
        env.Add(out _, 54, 50); // outside radius 3
        env.Run(() => MacroDetector.AreaSelect(env.Map, gm, 50, 50, 3));
        var aids = c.Of<ZcAckPlayerAidInRange>().Single().Aids.Select(a => (int)a.Aid).Order().ToArray();
        Assert.Equal(new[] { gm.Id, near.Id }.Order().ToArray(), aids);
    }

    [Fact]
    public void TheTimerFollowsThePlayerToAnotherMap()
    {
        var env = new Env();
        var p = env.Add(out var c);
        env.Run(() => MacroDetector.Process(env.Map, p));
        env.Advance(20_000);
        env.Run(() => env.Map.Remove(p, VanishType.Teleport));
        Assert.True(MacroDetectState.Of(p).TimerRunning);
        env.Advance(100_000); // nothing fires while between maps
        Assert.Empty(c.Of<ZcReqAnswerMacroDetector>());
        env.Run(() => env.Map.Add(p));
        env.Advance(39_999);
        Assert.Empty(c.Of<ZcReqAnswerMacroDetector>());
        env.Advance(1);
        Assert.Single(c.Of<ZcReqAnswerMacroDetector>());
    }

    [Fact]
    public void CaptchaDbReadsTheImportWithItsBmp()
    {
        var root = Path.Combine(Path.GetTempPath(), "ro_captcha_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "db", "captcha"));
        try
        {
            var bmp = new byte[CaptchaDb.BmpSize];
            bmp[0] = (byte)'B';
            bmp[1] = (byte)'M';
            File.WriteAllBytes(Path.Combine(root, "db", "captcha", "ok.bmp"), bmp);
            File.WriteAllBytes(Path.Combine(root, "db", "captcha", "short.bmp"), bmp[..100]);
            File.WriteAllText(Path.Combine(root, "db", "captcha_db.yml"), """
                Header:
                  Type: CAPTCHA_DB
                  Version: 1
                Body:
                  - Id: 1
                    Filename: db/import/captcha/ok.bmp
                    Answer: hello
                  - Id: 2
                    Filename: db/import/captcha/ok.bmp
                    Answer: other
                    Bonus: ~
                  - Id: 3
                    Filename: db/import/captcha/short.bmp
                    Answer: short
                  - Id: 4
                    Filename: db/import/captcha/ok.bmp
                    Answer: ""
                  - Id: 5
                    Answer: lonely
                """);
            var warnings = new List<string>();
            var db = CaptchaDb.Load(new RathenaPaths(TestData.Paths.Root, root), warnings.Add);
            Assert.Equal(2, db.Count);
            var one = db.Find(1)!;
            Assert.Equal(("hello", CaptchaDb.DefaultBonus), (one.Answer, one.Bonus));
            using (var z = new System.IO.Compression.ZLibStream(new MemoryStream(one.Image), System.IO.Compression.CompressionMode.Decompress))
            {
                var back = new MemoryStream();
                z.CopyTo(back);
                Assert.Equal(bmp, back.ToArray());
            }
            Assert.Null(db.Find(2)!.Bonus);
            Assert.Null(db.Find(3));
            Assert.Contains(warnings, w => w.Contains("Failed to read data"));
        }
        finally { Directory.Delete(root, true); }
    }
}
