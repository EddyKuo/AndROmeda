// db/re/attr_fix.yml and db/size_fix.yml (+ db/re/size_fix.yml) as loaded, and
// battle_attr_fix's Renewal rounding (upstream/rathena/src/map/battle.cpp:709-711).
using RoServer.Core.Battle;
using RoServer.Core.World;

namespace RoServer.Core.Tests.Battle;

public sealed class AttrSizeFixTests
{
    private const int Neutral = 0, Water = 1, Fire = 3, Poison = 5, Holy = 6, Dark = 7, Ghost = 8, Undead = 9;

    [Theory]
    [InlineData(1, Neutral, Ghost, 90)]
    [InlineData(1, Water, Fire, 150)]
    [InlineData(1, Neutral, Water, 100)]
    [InlineData(2, Fire, Water, 80)]
    [InlineData(2, Dark, Holy, 150)]
    [InlineData(3, Holy, Undead, 175)]
    [InlineData(4, Neutral, Ghost, 0)]
    [InlineData(4, Poison, Undead, 0)]
    [InlineData(4, Holy, Holy, 0)]
    [InlineData(4, Ghost, Ghost, 200)]
    [InlineData(4, Undead, Holy, 200)]
    public void AttrFixTableFromYaml(int level, int atk, int def, int expected) =>
        Assert.Equal(expected, TestData.AttrFix.Get(level, atk, def));

    [Fact]
    public void AttrFixOutOfRangeIs100()
    {
        Assert.Equal(100, TestData.AttrFix.Get(0, Neutral, Neutral));
        Assert.Equal(100, TestData.AttrFix.Get(5, Neutral, Neutral));
        Assert.Equal(100, TestData.AttrFix.Get(1, 10, Neutral)); // ELE_ALL row is never set
    }

    private static readonly Lazy<GameData> _data = new(() => TestData.Data());

    [Theory]
    // Renewal: damage - damage * (100 - ratio) / 100, so reductions round down only in the reduction
    [InlineData(7, Neutral, Ghost, 1, 7)]     // 7 - 7*10/100 = 7 - 0 (pre-renewal 7*90/100 = 6)
    [InlineData(9, Fire, Water, 2, 8)]        // 9 - 9*20/100 = 8 (pre-renewal 7)
    [InlineData(15, Holy, Undead, 3, 26)]     // 15 - 15*(-75)/100 = 15 + 11 = 26
    [InlineData(100, Neutral, Ghost, 4, 0)]   // ratio 0
    [InlineData(100, Water, Fire, 1, 150)]
    public void AttrFixRenewalRounding(long damage, int atk, int def, int level, long expected)
    {
        var rnd = new ScriptedRandom();
        Assert.Equal(expected, WeaponAttack.AttrFix(_data.Value, rnd, damage, atk, def, level));
        Assert.Empty(rnd.Asked);
    }

    [Fact]
    public void AttrFixUnknownAttackElementIsRandom()
    {
        // !CHK_ELEMENT(atk_elem): atk_elem = rnd() % ELE_ALL; 3 = Fire vs Water 1 = 90%
        var rnd = new ScriptedRandom(3);
        Assert.Equal(90, WeaponAttack.AttrFix(_data.Value, rnd, 100, -1, Water, 1));
        Assert.Equal([10], rnd.Asked);
    }

    [Fact]
    public void SizeFixFromYaml()
    {
        var types = Data.RathenaConstants.WeaponTypes(TestData.Paths);
        var db = TestData.SizeFix;
        Assert.Equal(new Data.SizeFix(100, 100, 100), db.Find(types["W_FIST"]));
        Assert.Equal(new Data.SizeFix(100, 75, 50), db.Find(types["W_DAGGER"]));
        Assert.Equal(new Data.SizeFix(50, 75, 100), db.Find(types["W_1HAXE"]));
        // Whip: Small 75 in db/size_fix.yml, Large 75 added by db/re/size_fix.yml
        Assert.Equal(new Data.SizeFix(75, 100, 75), db.Find(types["W_WHIP"]));
        // Knuckle: only in db/re/size_fix.yml, missing sizes default to 100
        Assert.Equal(new Data.SizeFix(100, 100, 75), db.Find(types["W_KNUCKLE"]));
        Assert.Equal(75, db.Find(types["W_DAGGER"])![1]);
    }
}
