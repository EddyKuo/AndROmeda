// tail51: script changebase and sd->vd.look[LOOK_BASE] apart from the class. Expected behaviour follows rathena
// (commit 1c33058), GPL-3.0: script.cpp:12978-13007 (BUILDIN_FUNC(changebase)), status.cpp:9379-9460
// (status_set_viewdata, BL_PC: a rider's class shows the mounted sprite), pc.cpp:3053-3096 (pc_disguise sets the view
// back to the class on undisguise), 10993-10999 (pc_jobchange), intif.cpp:3499 (the login), atcommand.cpp:1131-1135
// (@hide off), clif.cpp:1196-1208 (clif_set_unit_idle: p.job = vd->look[LOOK_BASE]).
using RoServer.Core.Tests.Rewards;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class ChangeBaseTests
{
    private const int JobKnight = 7, JobKnight2 = 13, JobWedding = 22, JobSwordman = 1;

    [Fact]
    public void ChangeBaseShowsAnotherJobAndKeepsTheClass()
    {
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out var ca);
        a.Character.ClothesColor = 2;
        env.AddPlayer(31, 30, out var cb);
        ca.Clear();
        cb.Clear();
        env.Run(() => ViewData.ChangeBase(env.Map, a, env.Data, JobKnight));

        Assert.Equal(0, a.Character.Class);
        Assert.Equal(JobKnight, a.ViewClass);
        // clif_changelook LOOK_BASE, LOOK_WEAPON, LOOK_CLOTHES_COLOR (set), not LOOK_BODY2 (0), to the area
        var looks = cb.Of<ZcSpriteChange2>().Select(x => ((int)x.Type, (int)x.Val)).ToArray();
        Assert.Equal(new[] { (0, JobKnight), (2, (int)a.Character.Weapon), (7, 2) }, looks);
        Assert.Equal(looks, ca.Of<ZcSpriteChange2>().Select(x => ((int)x.Type, (int)x.Val)).ToArray());
        Assert.Single(ca.Of<ZcSkillinfoList>()); // clif_skillinfoblock
        // whoever sees the player later gets the knight
        Assert.Equal((short)JobKnight, Assert.IsType<ZcNotifyStandentry>(a.AppearPacket(env.Map.Now, false)).Job);

        // the same view again: nothing (vclass != sd->vd.look[LOOK_BASE])
        ca.Clear();
        env.Run(() => ViewData.ChangeBase(env.Map, a, env.Data, JobKnight));
        Assert.Empty(ca.Sent);
    }

    [Fact]
    public void ARiderShowsTheMountedSprite()
    {
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out var ca);
        a.Character.Option |= Primitives.UnitOption.OptionRiding;
        ca.Clear();
        env.Run(() => ViewData.ChangeBase(env.Map, a, env.Data, JobKnight));
        Assert.Equal(JobKnight2, a.ViewClass);
        Assert.Equal(JobKnight2, (int)ca.Of<ZcSpriteChange2>().First().Val);
    }

    [Fact]
    public void NothingWhileDisguisedAndTheWeddingLookOnlyWithWeddingModifyDisplay()
    {
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out var ca);
        env.Run(() => Disguise.Set(env.Map, a, 1002, env.Data));
        ca.Clear();
        env.Run(() => ViewData.ChangeBase(env.Map, a, env.Data, JobKnight));
        Assert.Empty(ca.Sent);
        env.Run(() => Disguise.Set(env.Map, a, 0, env.Data));
        ca.Clear();
        env.Run(() => ViewData.ChangeBase(env.Map, a, env.Data, JobWedding)); // wedding_modifydisplay: no (conf/battle/client.conf)
        Assert.Empty(ca.Sent);
        Assert.Equal(0, a.ViewClass);
    }

    [Fact]
    public void UndisguiseAndJobChangeGoBackToTheClass()
    {
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out _);
        env.Run(() => ViewData.ChangeBase(env.Map, a, env.Data, JobKnight));
        env.Run(() => Disguise.Set(env.Map, a, 1002, env.Data));
        env.Run(() => Disguise.Set(env.Map, a, 0, env.Data));
        Assert.Equal(0, a.ViewClass); // status_set_viewdata(sd, sd->status.class_)

        env.Run(() => ViewData.ChangeBase(env.Map, a, env.Data, JobKnight));
        env.Run(() => Skills.SkillTree.JobChange(env.Map, a, env.Data, JobSwordman, 0));
        Assert.Equal(JobSwordman, a.ViewClass);
    }

    [Fact]
    public void AMonsterClassCopiesTheMonstersViewButStaysAPlayer()
    {
        // status_set_viewdata with a mob id: memcpy(&sd->vd, vd); clif_bl_type stays PC_TYPE (not disguised)
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(30, 30, out _);
        env.Run(() => ViewData.ChangeBase(env.Map, a, env.Data, 1002));
        var idle = Assert.IsType<ZcNotifyStandentry>(a.AppearPacket(env.Map.Now, false));
        Assert.Equal(((byte)0, (short)1002), (idle.Objecttype, idle.Job));
    }
}
