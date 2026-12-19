// pc_readparam's SP_BASESECOND / SP_BASEFIRST (script parameters BaseJob and BaseClass), pc.cpp:10218-10220
// (commit 1c33058). Found in the acceptance run: the thief skill quest (npc/quests/skills/thief_skills.txt:20) checks
// BaseClass == Job_Thief, which read "not adapted" (0), so a thief was told to become a thief first.
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

public sealed class PlayerParamsTests
{
    private static long Read(int cls, string sex, int type)
    {
        var p = new Player(new FakeClient(), 1, 0, new CharacterRow { CharId = 1, AccountId = 1, Name = "P", Class = (short)cls, Sex = sex });
        return Status.PlayerParams.Read(p, TestData.Jobs, type);
    }

    [Theory]
    [InlineData(6, "M", 6, 6)]        // Thief
    [InlineData(12, "M", 12, 6)]      // Assassin
    [InlineData(4013, "M", 12, 6)]    // Assassin Cross: the upper bit goes, BaseJob is Assassin
    [InlineData(4054, "M", 7, 1)]     // Rune Knight: Knight, Swordman
    [InlineData(19, "M", 19, 3)]      // Bard
    [InlineData(20, "F", 20, 3)]      // Dancer (female)
    [InlineData(0, "M", 0, 0)]        // Novice
    public void BaseJobAndBaseClassFollowTheJobTree(int cls, string sex, int baseJob, int baseClass)
    {
        Assert.Equal(baseJob, Read(cls, sex, Status.PlayerParams.SpBaseSecond));
        Assert.Equal(baseClass, Read(cls, sex, Status.PlayerParams.SpBaseFirst));
    }
}
