// The rAthena numbers RoServer.GameApi publishes for its callers (GameApi/Constants.cs) are the numbers Core uses for
// the same enums (World/MapFlags.cs, Data/SkillDamageDb, Data/PlayerGroupDb.cs PcPermission), so a script that
// passes MapFlagIds.SkillDamage reaches the code that reads MapFlags.SkillDamage.
using RoServer.Core.Data;
using RoServer.Core.World;

namespace RoServer.GameApi.Tests;

public sealed class ConstantsTests
{
    [Fact]
    public void MapFlagNumbersMatchCore()
    {
        Assert.Equal(MapFlags.Max, MapFlagIds.Max);
        Assert.Equal(MapFlags.NoCommand, MapFlagIds.NoCommand);
        Assert.Equal(MapFlags.SkillDamage, MapFlagIds.SkillDamage);
        Assert.Equal(SkillDamageEntry.Types, MapFlagIds.SkillDamageTypeMax);
        Assert.Equal(0, MapFlagIds.Min);
    }

    [Fact]
    public void PermissionCountMatchesCore()
    {
        Assert.Equal(PermissionIds.Max, Enum.GetValues<PcPermission>().Length);
        Assert.Equal(PermissionIds.Max - 1, (int)PcPermission.TradeUnconditional); // PC_PERM_TRADE_UNCONDITIONAL is the last one
    }
}
