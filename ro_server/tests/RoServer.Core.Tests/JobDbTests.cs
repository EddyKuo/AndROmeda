// Job tables and the constants they are keyed by, checked against rAthena's
// own headers and a few values worked out by hand from the YAML.
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed class JobDbTests
{
    private static readonly Lazy<JobDb> Db = new(() => JobDb.Load(TestData.Paths));

    [Fact]
    public void ConstantsMatchTheHeaders()
    {
        var jobs = RathenaConstants.Jobs(TestData.Paths);
        Assert.Equal(0, jobs["JOB_NOVICE"]);
        Assert.Equal(13, jobs["JOB_KNIGHT2"]);
        Assert.Equal(4001, jobs["JOB_NOVICE_HIGH"]);
        Assert.Equal(4002, jobs["JOB_SWORDMAN_HIGH"]);
        var w = RathenaConstants.WeaponTypes(TestData.Paths);
        Assert.Equal(1, w["W_DAGGER"]);
        Assert.Equal(JobInfo.MaxWeaponType, w["MAX_WEAPON_TYPE"]);
        Assert.Equal(JobInfo.MaxWeaponType, w["W_SHIELD"]);
        var mapHpp = Path.Combine(TestData.Paths.Root, "src", "map", "map.hpp");
        var defines = RathenaConstants.ReadDefines(mapHpp);
        Assert.Equal(JobDb.FirstMask, defines["MAPID_FIRSTMASK"]);
        Assert.Equal(JobDb.SecondMask, defines["MAPID_SECONDMASK"]);
        Assert.Equal(JobDb.JoblUpper, defines["JOBL_UPPER"]);
        var mapIds = RathenaConstants.ReadEnum(mapHpp, "enum e_mapid : uint64{", defines);
        Assert.Equal(JobDb.MapIdGunslinger, mapIds["MAPID_GUNSLINGER"]);
        Assert.Equal(JobDb.MapIdNinja, mapIds["MAPID_NINJA"]);
        Assert.Equal(JobDb.MapIdTaekwon, mapIds["MAPID_TAEKWON"]);
        Assert.Equal(JobDb.MapIdSummoner, mapIds["MAPID_SUMMONER"]);
        Assert.Equal(JobDb.MapIdSuperNovice, mapIds["MAPID_SUPER_NOVICE"]);
        Assert.Equal(0x100000L | 0x100, mapIds["MAPID_SUPER_NOVICE"] | JobDb.JoblUpper); // expression evaluation
        var jm = RathenaConstants.JobMapIds(TestData.Paths, jobs);
        Assert.Equal(mapIds["MAPID_SWORDMAN_HIGH"], jm[jobs["JOB_SWORDMAN_HIGH"]]);
        Assert.Equal(mapIds["MAPID_SUPER_BABY_E"], jm[jobs["JOB_SUPER_BABY_E"]]);
    }

    [Fact]
    public void NoviceAndSwordmanValues()
    {
        var novice = Db.Value.Get(0)!;
        Assert.Equal(20000, novice.MaxWeight);         // default (pc.cpp:13864); job_stats.yml sets none for Novice
        Assert.Equal(40, novice.BaseHp[0]);            // job_basepoints.yml Novice level 1
        Assert.Equal(45, novice.BaseHp[1]);
        Assert.Equal(1, novice.Bonus(2, Param.Luk));   // BonusStats Level 2 Luk 1
        Assert.Equal(0, novice.Bonus(1, Param.Luk));
        Assert.Equal(1, novice.Bonus(10, Param.Str));  // Level 8 Str 1
        var sword = Db.Value.Get(1)!;
        Assert.Equal(28000, sword.MaxWeight);
        Assert.Equal(2, sword.Bonus(14, Param.Str));   // levels 2 and 14
        Assert.True(Db.Value.Count > 100);
        Assert.True(novice.BaseExp[0] > 0 && novice.JobExp[0] > 0);
        Assert.NotEqual(200, novice.AspdBase[1]);      // job_aspd.yml sets Novice Dagger
    }
}

public sealed class StatPointTests
{
    private sealed class NoClient : IClient { public List<RoServer.Protocol.IPacket> Sent { get; } = []; public void Send(RoServer.Protocol.IPacket p) => Sent.Add(p); public void Disconnect() { } }

    private static (Units.Player, NoClient, World.GameData) Novice(int points, short str = 1)
    {
        var data = new World.GameData { Maps = new Dictionary<string, MapCells>(), Items = TestData.Items, Jobs = TestData.Jobs, Refine = TestData.Refine, Battle = TestData.Battle, Status = TestData.Status };
        var c = new NoClient();
        var p = new Units.Player(c, 1, 0, new Units.CharacterRow { Str = str, StatusPoint = points });
        p.Status = data.Status.Calc(p);
        return (p, c, data);
    }

    [Fact]
    public void MaxParametersFollowBattleConfig()
    {
        var jobs = TestData.Jobs;
        int Max(string job) => jobs.MaxParameter(jobs.Get(jobs.JobIds["JOB_" + job])!, Param.Str, TestData.Battle);
        Assert.Equal(99, Max("NOVICE"));
        Assert.Equal(99, Max("LORD_KNIGHT"));
        Assert.Equal(80, Max("BABY"));
        Assert.Equal(130, Max("RUNE_KNIGHT"));
        Assert.Equal(117, Max("BABY_RUNE_KNIGHT"));
        Assert.Equal(130, Max("DRAGON_KNIGHT"));
        Assert.Equal(110, jobs.MaxParameter(jobs.Get(jobs.JobIds["JOB_DRAGON_KNIGHT"])!, Param.Pow, TestData.Battle));
        Assert.Equal(0, jobs.MaxParameter(jobs.Get(jobs.JobIds["JOB_RUNE_KNIGHT"])!, Param.Pow, TestData.Battle));
    }

    [Fact]
    public void RaiseSpendsRenewalCostAndRefusesPastPoints()
    {
        var (p, c, data) = Novice(points: 48, str: 9);
        // 9->10 costs 2, 10->11 costs 2 (2 + (10-1)/10 = 2), 11->12 costs 3
        Assert.True(Status.StatPoints.Raise(p, data, World.Sp.Str, 2));
        Assert.Equal(11, p.Character.Str);
        Assert.Equal(44, p.Character.StatusPoint);
        Assert.Contains(c.Sent, x => x is RoServer.Protocol.ZcStatusChangeAck { Ok: 1, Value: 11 });
        Assert.Contains(c.Sent, x => x is RoServer.Protocol.ZcStatusChange { StatusId: 32, Value: 3 });
        Assert.Equal(11, p.Status.Str);
        // more than affordable is capped, not refused (pc_maxparameterincrease)
        Assert.True(Status.StatPoints.Raise(p, data, World.Sp.Str, 200));
        Assert.True(p.Character.StatusPoint < Status.StatusCalcPort.RaiseCost(p.Character.Str));
        Assert.False(Status.StatPoints.Raise(p, data, World.Sp.Str, 1));
        Assert.False(Status.StatPoints.Raise(p, data, 42, 1)); // not a base stat
    }

    // review M7: pc_maxaspd (pc.cpp:15251-15258) gives Kagerou/Oboro and Rebellion max_extended_aspd
    [Fact]
    public void ExtendedJobsUseMaxExtendedAspd()
    {
        var jobs = TestData.Jobs;
        var bc = TestData.Battle;
        int Max(string job) => Status.StatusCalcPort.PcMaxAspd(jobs.Get(jobs.JobIds["JOB_" + job]), jobs, bc);
        Assert.Equal(bc.Get("max_extended_aspd", -1), Max("KAGEROU"));
        Assert.Equal(bc.Get("max_extended_aspd", -1), Max("REBELLION"));
        Assert.Equal(bc.Get("max_aspd", -1), Max("NINJA"));
        Assert.Equal(bc.Get("max_third_aspd", -1), Max("RUNE_KNIGHT"));
        Assert.Equal(bc.Get("max_summoner_aspd", -1), Max("SUMMONER"));
        Assert.NotEqual(Max("NINJA"), Max("KAGEROU")); // 190 and 193 in conf/battle/player.conf
    }

    [Fact]
    public void CostPast99IsNotFreeForThirdJobs()
    {
        // review C1: PC_STATUS_POINT_COST has no 99 cap (pc.cpp:8800); only the job max returns 0 (pc.cpp:8818-8819)
        var (p, c, data) = Novice(points: 5, str: 99);
        p.Character.Class = (short)TestData.Jobs.JobIds["JOB_RUNE_KNIGHT"];
        Assert.Equal(11, Status.StatusCalcPort.RaiseCost(99));
        Assert.Equal(16, Status.StatusCalcPort.RaiseCost(100));
        Assert.Equal(791, Status.StatPoints.NeedPoints(p, data, World.Sp.Str, 31));
        Assert.Equal(0, Status.StatPoints.MaxIncrease(p, data, World.Sp.Str));
        Assert.False(Status.StatPoints.Raise(p, data, World.Sp.Str, 31));
        Assert.Equal(99, p.Character.Str);
        Assert.Equal(5, p.Character.StatusPoint);
        // ZC_STATUS standardStr = pc_need_status_point(sd, SP_STR, 1) (clif.cpp:4129)
        World.EnterSequence.SendStatus(p, p.Status, data);
        Assert.Contains(c.Sent, x => x is RoServer.Protocol.ZcStatus { StandardStr: 11 });
        p.Character.Str = 130;
        Assert.Equal(0, Status.StatPoints.NeedPoints(p, data, World.Sp.Str, 1));
    }

    // clif.cpp:4191-4196: clif_initialstatus tells the cost of the next trait point; 0 means full to the client, and it
    // was always 0 at login: a Dragon Knight with 7 points could spend none of them (live, 2026-12-26).
    [Fact]
    public void AtLoginAFourthJobIsToldWhatATraitPointCosts()
    {
        var (p, c, data) = Novice(points: 0, str: 9);
        World.EnterSequence.SendStatus(p, p.Status, data);
        Assert.Equal(6, c.Sent.Count(x => x is RoServer.Protocol.ZcStatusChange { StatusId: >= 247 and <= 252, Value: 0 }));
        c.Sent.Clear();
        p.Character.Class = (short)TestData.Jobs.JobIds["JOB_DRAGON_KNIGHT"];
        p.Character.Pow = 110; // full
        World.EnterSequence.SendStatus(p, p.Status, data);
        Assert.Contains(c.Sent, x => x is RoServer.Protocol.ZcStatusChange { StatusId: 247, Value: 0 });
        Assert.Equal(5, c.Sent.Count(x => x is RoServer.Protocol.ZcStatusChange { StatusId: >= 248 and <= 252, Value: 1 }));
    }
}
