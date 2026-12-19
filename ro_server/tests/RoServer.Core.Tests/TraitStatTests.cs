using RoServer.Core.Skills;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>
/// The fourth-job trait stats in StatusCalcPort: the stat totals (rathena src/map/status.cpp:4303-4314), status_calc_misc's
/// P.ATK / S.MATK / RES / MRES / H.PLUS / C.RATE (2664-2688) and the passives (4543-4570), commit 1c33058.
/// </summary>
public sealed class TraitStatTests
{
    private const short JobWindhawk = 4257;

    [Fact]
    public void TraitStatsGiveTheSecondaryValues()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobWindhawk, baseLv: 200);
        p.Character.JobLevel = 1;
        (p.Character.Pow, p.Character.Sta, p.Character.Wis, p.Character.Spl, p.Character.Con, p.Character.Crt) = (30, 20, 12, 9, 10, 7);
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        var s = p.Status;
        Assert.True(s.Pow >= 30 && s.Con >= 10); // plus the job bonus
        Assert.Equal(s.Pow / 3 + s.Con / 5, s.Patk);
        Assert.Equal(s.Spl / 3 + s.Con / 5, s.Smatk);
        Assert.Equal(s.Sta + s.Sta / 3 * 5, s.Res);
        Assert.Equal(s.Wis + s.Wis / 3 * 5, s.Mres);
        Assert.Equal(s.Crt, s.Hplus);
        Assert.Equal(s.Crt / 3, s.Crate);
    }
}
