// AM_TWILIGHT1-3 (Twilight Alchemy): many potions in one cast, while the Soul Linker's Alchemist Spirit lasts. Expected
// behaviour from rathena (commit 1c33058): skills/merchant/twilightalchemy1-3.cpp, skill.cpp:8613-8619 (the party of the
// second and the third), party.cpp:228-266 and 1122-1141 (whose company counts), db/re/skill_db.yml, produce_db.txt.
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class TwilightAlchemyTests
{
    private const int WhiteHerb = 509, WhitePotion = 504, SlimWhite = 547, Starsand = 1061, EmptyPotion = 1093, EmptyTube = 1092;
    private const int Bowl = 7134, Guide = 7144, SlimGuide = 7133;
    private const int Alcohol = 970, FireBottle = 7135, AcidBottle = 7136, EmptyBottle = 713;
    private const short Alchemist = 18, SuperNovice = 23, Taekwon = 4046, StarGladiator = 4047, HyperNovice = 4307;

    private static Player Chemist(LeftoverGapTests.WorldEnv env, out FakeClient client, params (int Item, int Amount)[] bag)
    {
        var p = env.AddPlayer(10, 10, Alchemist, out client, "MC_"); // without a Merchant's skills the tree stops at Merchant
        p.Skills[SkillIds.AM_PHARMACY] = p.Skills[SkillIds.AM_LEARNINGPOTION] = 10;
        p.Character.Str = 99;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        p.Character.Sp = p.Status.MaxSp = 2000;
        foreach (var (item, amount) in bag) Assert.Equal(AddItemResult.Success, env.Run(() => InventoryOps.Add(p, env.Data, new InventoryItem { NameId = item, Identify = true }, amount)));
        return p;
    }

    private static void Link(LeftoverGapTests.WorldEnv env, Player p)
    {
        env.Run(() => StatusChange.ScStart2(env.Map, p, p, TaekwonSc.Spirit, 100, 5, SoulLinkerSkills.SL_ALCHEMIST, 350_000));
        env.Run(() => SkillTree.Calc(p, env.Data));
        Assert.Equal(1, SkillTree.Check(p, SkillIds.AM_TWILIGHT1));
    }

    private static async Task<Player> Befriend(LeftoverGapTests.WorldEnv env, Player p, short job)
    {
        var friend = env.AddPlayer(30, 30, job, out _);
        var party = await env.World.Social.Parties.CreateAsync(p, "Brewers", 0, 0);
        Assert.True(env.World.Social.Parties.Invite(p, friend.Character.Name));
        Assert.True(env.World.Social.Parties.ReplyInvite(friend, party, 1));
        env.Map.Actor.Pump();
        return friend;
    }

    /// <summary>The way a client asks for it: true when nothing refused it.</summary>
    private static bool Cast(LeftoverGapTests.WorldEnv env, Player p, FakeClient client, int skill)
    {
        client.Clear();
        env.Run(() => UnitSkill.RequestId(env.Map, p, skill, 1, p.Id));
        env.Advance(4000); // 3 seconds that DEX does not shorten
        return !client.Of<ZcAckTouseskill>().Any(a => a.SkillId == skill);
    }

    private static int Has(Player p, int item) => p.Inventory.Where(i => i.NameId == item).Sum(i => i.Amount);

    [Fact]
    public void TheFirstMakesUpToTwoHundredWhitePotionsWhileLinked()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var p = Chemist(env, out var client, (WhiteHerb, 200), (EmptyPotion, 200), (Bowl, 200), (Guide, 1));
        Cast(env, p, client, SkillIds.AM_TWILIGHT1);
        Assert.Equal((0, 200), (Has(p, WhitePotion), Has(p, WhiteHerb))); // without the spirit there is no such skill
        Link(env, p);
        Assert.True(Cast(env, p, client, SkillIds.AM_TWILIGHT1));
        Assert.InRange(Has(p, WhitePotion), 120, 199); // each potion has its own luck
        Assert.Equal((0, 0, 0, 1), (Has(p, WhiteHerb), Has(p, EmptyPotion), Has(p, Bowl), Has(p, Guide)));
        Assert.All(p.Inventory.Where(i => i.NameId == WhitePotion), i => Assert.Equal(p.CharId & 0xffff, i.Cards[2])); // signed
    }

    [Theory]
    [InlineData(SuperNovice, true)]
    [InlineData(HyperNovice, true)]
    [InlineData(Taekwon, false)]
    public async Task TheSecondNeedsASuperNoviceInTheParty(short friend, bool works)
    {
        var env = new LeftoverGapTests.WorldEnv();
        var p = Chemist(env, out var client, (WhitePotion, 200), (Starsand, 200), (EmptyTube, 200), (Bowl, 200), (SlimGuide, 1));
        Link(env, p);
        Assert.False(Cast(env, p, client, SkillIds.AM_TWILIGHT2)); // on one's own
        Assert.Equal(200, Has(p, WhitePotion));
        await Befriend(env, p, friend);
        Assert.Equal(works, Cast(env, p, client, SkillIds.AM_TWILIGHT2));
        Assert.Equal(works, Has(p, SlimWhite) > 0);
        Assert.Equal(works ? 0 : 200, Has(p, Bowl));
    }

    [Theory]
    [InlineData(Taekwon, true)]
    [InlineData(StarGladiator, false)]
    [InlineData(SuperNovice, false)]
    public async Task TheThirdNeedsATaekwonInTheParty(short friend, bool works)
    {
        var env = new LeftoverGapTests.WorldEnv();
        var data = env.Data;
        // three guides, and what the three recipes ask for (produce_db.txt 128, 129, 139)
        var p = Chemist(env, out var client, (7127, 1), (7128, 1), (7129, 1), (Bowl, 200), (EmptyBottle, 200), (EmptyTube, 100),
            (905, 500), (7033, 500), (Alcohol, 50), (1059, 50), (929, 50));
        Link(env, p);
        Assert.False(Cast(env, p, client, SkillIds.AM_TWILIGHT3));
        await Befriend(env, p, friend);
        Assert.Equal(works, Cast(env, p, client, SkillIds.AM_TWILIGHT3));
        Assert.Equal(works, Has(p, AcidBottle) > 0 && Has(p, FireBottle) > 0);
        Assert.Equal(works ? 0 : 200, Has(p, Bowl));
    }

    [Fact]
    public async Task AFriendWhoLeftTheGameIsNoHelp()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var p = Chemist(env, out var client, (WhitePotion, 200), (Starsand, 200), (EmptyTube, 200), (Bowl, 200), (SlimGuide, 1));
        Link(env, p);
        var friend = await Befriend(env, p, SuperNovice);
        env.World.Social.Parties.OnLogout(friend);
        env.Map.Actor.Pump();
        Assert.False(Cast(env, p, client, SkillIds.AM_TWILIGHT2));
        Assert.Equal(200, Has(p, WhitePotion));
    }
}
