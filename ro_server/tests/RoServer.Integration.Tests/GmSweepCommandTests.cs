// M6-4: the GM commands the skill sweep uses (@item2, @useskill, @setbattleflag, @str..@luk, @killable, @feelreset,
// @hatereset) and the "#" char-command form, with the replies of rathena's atcommand.cpp / map_msg.conf.
using RoServer.Core.Battle;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class GmSweepCommandTests(ServerFixture f)
{
    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private PlayerDetail Get(int cid) => f.Server.Api.Player.GetDetail(new CallContext(Caller.System), cid).Value!;

    private async Task<(TestClient Client, int CharId, Player P)> EnterAsync(int x = 156)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, 191);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Player? p = null;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });
        Assert.NotNull(p);
        await c.Map!.DrainAsync(0.3);
        return (c, cid, p!);
    }

    [Fact]
    public async Task Item2GivesTheItemWithRefineAndCards()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        // msg 985 starts with two spaces, but _msg_config_read's "%7[^:]: %511[^\r\n]" (common/msg_conf.cpp:50) skips them like any whitespace
        Assert.Equal("Please enter all parameters (usage: @item2 <item name/ID> <quantity>\n<identify_flag> <refine> <attribute> <card1> <card2> <card3> <card4>).",
            (await Gm(cid, "@item2 1201 1")).Message.Split("\n@item2 failed.")[0]);
        Assert.StartsWith("Invalid item ID or name.", (await Gm(cid, "@item2 999999 1 1 0 0 0 0 0 0")).Message);
        var r = await Gm(cid, "@item2 1201 2 1 5 0 0 0 0 0"); // two Knives +5: one pc_additem each
        Assert.True(r.Ok);
        Assert.Equal("Item created.", r.Message);
        Assert.Equal(2, Get(cid).Items.Count(i => i.ItemId == 1201 && i.Refine == 5));
        Assert.True((await Gm(cid, "@item2 Red_Potion 3 0 9 1 0 0 0 0")).Ok); // not equipment: identified, no refine
        Assert.Contains(Get(cid).Items, i => i.ItemId == 501 && i.Amount >= 3 && i.Refine == 0);
    }

    [Fact]
    public async Task StatCommandsChangeOneStat()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        Assert.StartsWith("Please enter a valid value (usage: @str/@agi/@vit/@int/@dex/@luk <+/-adjustment>).", (await Gm(cid, "@str 0")).Message);
        var (str, intel) = (Get(cid).Str, Get(cid).Int);
        Assert.Equal("Stat changed.", (await Gm(cid, "@str 5")).Message);
        Assert.Equal((str + 5, intel), (Get(cid).Str, Get(cid).Int));
        Assert.Equal("Stat changed.", (await Gm(cid, "@int -1000")).Message);
        Assert.Equal(1, Get(cid).Int);
        Assert.StartsWith("Unable to decrease the number/value.", (await Gm(cid, "@int -1")).Message);
        Assert.True((await Gm(cid, "@luk 1000")).Ok); // up to the job maximum
        Assert.StartsWith("Impossible to increase the number/value.", (await Gm(cid, "@luk 1")).Message);
    }

    [Fact]
    public async Task TraitStatCommandsNeedAFourthClass()
    {
        var (c, cid, p) = await EnterAsync();
        await using var _c = c;
        // atcommand.cpp:2973-2976: pc_is_trait_job, else msg 797
        Assert.StartsWith("This command is unavailable to non-4th class.", (await Gm(cid, "@pow 5")).Message);
        Assert.True((await Gm(cid, "@jobchange 4252")).Ok); // Dragon Knight
        Assert.Equal("Stat changed.", (await Gm(cid, "@pow 5")).Message);
        Assert.Equal(5, await p.Map!.Actor.Ask(() => (int)p.Character.Pow));
        Assert.Equal("Stat changed.", (await Gm(cid, "@crt 1000")).Message); // up to max_trait_parameter
        var max = await p.Map.Actor.Ask(() => (int)p.Character.Crt);
        Assert.True(max > 0);
        Assert.StartsWith("Impossible to increase the number/value.", (await Gm(cid, "@crt 1")).Message);
        Assert.Equal("Stat changed.", (await Gm(cid, "@pow -1000")).Message); // down to 0, not 1
        Assert.Equal(0, await p.Map.Actor.Ask(() => (int)p.Character.Pow));
        Assert.StartsWith("Unable to decrease the number/value.", (await Gm(cid, "@pow -1")).Message);
    }

    [Fact]
    public async Task SetBattleFlagChangesTheConfig()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        var battle = f.Server.World.Data.Battle;
        var before = battle.Get("pk_min_level", 55);
        try
        {
            Assert.StartsWith("Usage: @setbattleflag <flag> <value> {<reload>}", (await Gm(cid, "@setbattleflag pk_min_level")).Message);
            Assert.StartsWith("Unknown battle_config flag.", (await Gm(cid, "@setbattleflag no_such_flag 1")).Message);
            Assert.Equal("Set battle_config as requested.", (await Gm(cid, "@setbattleflag pk_min_level 77")).Message);
            Assert.Equal(77, battle.Get("pk_min_level", 55));
        }
        finally { battle.Set("pk_min_level", before.ToString()); }
    }

    [Fact]
    public async Task ExpRateAndDropRateChangeTheServersRates()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        var data = f.Server.World.Data;
        var poring = data.Mobs.Get(1002)!;
        var card = poring.Drops.Single(d => data.Items.Get(d.ItemId)!.Type == Core.Data.ItemType.Card);
        int CardRate() => Core.Items.MobRewards.AdjustedDropRate(poring, card, data.Items.Get(card.ItemId)!, data.Battle);
        var (exp, job) = (poring.BaseExp, poring.JobExp);
        try
        {
            Assert.StartsWith("Experience rate: x1.", (await Gm(cid, "@exprate")).Message);
            Assert.Equal("Experience rate: x100 until the server restarts.", (await Gm(cid, "@exprate 100")).Message);
            Assert.Equal((exp * 100, job * 100), (poring.BaseExp, poring.JobExp));
            Assert.Equal(10000, data.Battle["quest_exp_rate"]);
            Assert.Equal(card.Rate, CardRate()); // the drops are their own command
            Assert.Equal("Drop rate: x100 until the server restarts.", (await Gm(cid, "@droprate 100")).Message);
            Assert.Equal(card.Rate * 100, CardRate());
            Assert.Equal((10000, 10000), (data.Battle["map_drop_rate"], data.Battle["bonus_drop_rate"])); // ro_server's own two
            Assert.StartsWith("Drop rate: x100.", (await Gm(cid, "@droprate")).Message);
            foreach (var bad in new[] { "0", "-5", "1001", "abc" })
                Assert.StartsWith("Usage: @exprate", (await Gm(cid, $"@exprate {bad}")).Message);
            Assert.False((await f.Server.Gm.RunAsync(Caller.Gm(1, 0), cid, "@exprate 5")).Ok); // not a GM
            Assert.Equal(exp * 100, poring.BaseExp);
        }
        finally
        {
            await Gm(cid, "@exprate 1");
            await Gm(cid, "@droprate 1");
        }
        Assert.Equal((exp, job, card.Rate), (poring.BaseExp, poring.JobExp, CardRate()));
        Assert.Equal((100, 100), (data.Battle["map_drop_rate"], data.Battle["bonus_drop_rate"]));
    }

    [Fact]
    public async Task KillableMakesThePlayerAnEnemy()
    {
        var (a, aid, pa) = await EnterAsync(156);
        await using var _a = a;
        var (b, bid, pb) = await EnterAsync(158);
        await using var _b = b;
        // pc_setinvincibletimer on entering (clif.cpp:10802) would answer -1 first (battle.cpp:7916): end it as a walk does
        await pa.Map!.Actor.Ask(() => { WarpInvincibility.Del(pa); WarpInvincibility.Del(pb); return 0; });
        Assert.False(await pa.Map!.Actor.Ask(() => Combat.IsEnemy(pb, pa)));
        Assert.Equal("You can now be attacked and killed by players.", (await Gm(aid, "@killable")).Message);
        Assert.True(await pa.Map.Actor.Ask(() => Combat.IsEnemy(pb, pa)));
        Assert.False(await pa.Map.Actor.Ask(() => Combat.IsEnemy(pa, pb))); // only the killable one
        Assert.Equal("You are no longer killable.", (await Gm(aid, "@killable")).Message);
        Assert.False(await pa.Map.Actor.Ask(() => Combat.IsEnemy(pb, pa)));
    }

    [Fact]
    public async Task EnchantGradeUiOpensTheWindowQuietly()
    {
        // ACMD_FUNC(enchantgradeui) (atcommand.cpp:11307-11319); the M5 comparison with rathena got ZC_UI_OPEN 8 there and
        // "Unknown Command" here
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        var r = await Gm(cid, "@enchantgradeui");
        Assert.True(r.Ok);
        Assert.Equal("", r.Message);
        Assert.Equal(8, ZcUiOpen.Decode(await c.Map!.ExpectAsync(ZcUiOpen.PacketId)).UiType);
    }

    [Fact]
    public async Task FeelAndHateResetNeedAStarGladiator()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        var ctx = new CallContext(Caller.System, cid);
        Assert.StartsWith("You can't use this command with this class.", (await Gm(cid, "@feelreset")).Message);
        Assert.True((await Gm(cid, "@jobchange 4047")).Ok); // Star Gladiator
        Assert.True(f.Server.Api.Variables.Set(ctx, "PC_FEEL_SUN", 5).Ok);
        Assert.True(f.Server.Api.Variables.Set(ctx, "PC_HATE_MOB_STAR", 1002).Ok);
        Assert.Equal("Reset 'Feeling' maps.", (await Gm(cid, "@feelreset")).Message);
        Assert.Equal(0, f.Server.Api.Variables.Get(ctx, "PC_FEEL_SUN").Value);
        Assert.Equal(1002, f.Server.Api.Variables.Get(ctx, "PC_HATE_MOB_STAR").Value);
        Assert.Equal("Reset 'Hatred' monsters.", (await Gm(cid, "@hatereset")).Message);
        Assert.Equal(0, f.Server.Api.Variables.Get(ctx, "PC_HATE_MOB_STAR").Value);
    }

    [Fact]
    public async Task UseSkillCastsOnTheNamedCharacter()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        Assert.StartsWith("Usage: @useskill <skill ID> <skill level> <char name>", (await Gm(cid, "@useskill 142 1")).Message);
        Assert.StartsWith("This skill number doesn't exist.", (await Gm(cid, "@useskill 59999 1 self")).Message);
        Assert.StartsWith("Character not found.", (await Gm(cid, "@useskill 142 1 nobody_here_x")).Message);
        await Gm(cid, "@heal -20");
        var hp = Get(cid).Info.Hp;
        Assert.True((await Gm(cid, "@useskill 142 1 self")).Ok); // NV_FIRSTAID: 5 HP
        await TestWait.Until(() => Get(cid).Info.Hp != hp);
        Assert.Equal(hp + 5, Get(cid).Info.Hp);
    }

    [Fact]
    public async Task CharCommandRunsOnTheNamedCharacter()
    {
        var (a, aid, _) = await EnterAsync(156);
        await using var _a = a;
        var (b, bid, _) = await EnterAsync(158);
        await using var _b = b;
        var name = Get(bid).Info.Name;
        var (strA, strB) = (Get(aid).Str, Get(bid).Str);
        var r = await Gm(aid, $"#str \"{name}\" 3");
        Assert.True(r.Ok);
        Assert.Equal("Stat changed.", r.Message);
        Assert.Equal((strA, strB + 3), (Get(aid).Str, Get(bid).Str));
        Assert.True((await Gm(aid, $"#str {name} 2")).Ok); // the name without quotes (no spaces in it)
        Assert.Equal(strB + 5, Get(bid).Str);
        Assert.Equal("#str failed. Player not found.", (await Gm(aid, "#str nobody_here_x 1")).Message);
        Assert.Equal("Charcommand failed (usage: #<command> <char name> <parameters>).", (await Gm(aid, "#str")).Message);
        var failed = await Gm(aid, $"#str \"{name}\" 0"); // the command's own failure: "%s failed." with the # form
        Assert.EndsWith("#str failed.", failed.Message);
    }
}
