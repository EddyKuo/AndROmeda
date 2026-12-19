// M6-4: the Stage 4 GM commands (@questskill, @resetcooltime, @option, @mount, @mount2, @healap, @spiritball,
// @soulball) on a logged-in character, with the replies of rathena's atcommand.cpp / map_msg.conf and the packets the
// client gets.
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;
using RoServer.Protocol;
using RoServer.Core.Primitives;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class GmStage4Tests(ServerFixture f)
{
    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private async Task<(TestClient Client, int CharId, Player P)> EnterAsync()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Player? p = null;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });
        Assert.NotNull(p);
        await c.Map!.DrainAsync(0.3);
        return (c, cid, p!);
    }

    private PlayerOptions Options(int cid) => f.Server.Api.Unit.Options(new CallContext(Caller.System, cid)).Value!;

    private bool HasStatus(int cid, string sc) =>
        f.Server.Api.Skill.GetStatuses(new CallContext(Caller.System, cid)).Value!.Any(s => s.Type == f.Server.World.Data.StatusChanges.IdOf(sc));

    [Fact]
    public async Task QuestSkillLearnsOnlyQuestSkillsOnce()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        var none = await Gm(cid, "@questskill");
        Assert.False(none.Ok);
        Assert.StartsWith("Please enter a quest skill number.", none.Message);
        Assert.Contains("This skill number doesn't exist.", (await Gm(cid, "@questskill 59999")).Message);
        Assert.Contains("This skill number doesn't exist or isn't a quest skill.", (await Gm(cid, $"@questskill {SkillIds.MG_FIREBOLT}")).Message);
        var learn = await Gm(cid, $"@questskill {SkillIds.NV_FIRSTAID}"); // IsQuest in db/re/skill_db.yml
        Assert.True(learn.Ok);
        Assert.Equal("You have learned the skill.", learn.Message);
        Assert.Contains(f.Server.Api.Skill.GetSkills(new CallContext(Caller.System, cid)).Value!, s => s.SkillId == SkillIds.NV_FIRSTAID && s.Level == 1);
        Assert.Contains("You already have this quest skill.", (await Gm(cid, $"@questskill {SkillIds.NV_FIRSTAID}")).Message);
    }

    [Fact]
    public async Task ResetCoolTimeUnblocksRunningCooldownsOnly()
    {
        var (c, cid, p) = await EnterAsync();
        await using var _c = c;
        await p.Map!.Actor.Ask(() =>
        {
            UnitSkill.BlockStart(p, SkillIds.MG_FIREBOLT, 60_000, p.Map.Now);
            p.SkillState.Cooldowns[SkillIds.MG_COLDBOLT] = p.Map.Now - 1; // already over
            return 0;
        });
        await c.Map!.DrainAsync(0.3);
        var r = await Gm(cid, "@resetcooltime");
        Assert.True(r.Ok);
        Assert.Equal("Found skill 'MG_FIREBOLT', unblocking...", r.Message);
        var post = ZcSkillPostdelay.Decode(await c.Map.ExpectAsync(ZcSkillPostdelay.PacketId));
        Assert.Equal((SkillIds.MG_FIREBOLT, 0u), (post.SkillId, post.DelayTm));
        Assert.Empty(await p.Map.Actor.Ask(() => p.SkillState.Cooldowns.Keys.ToList()));
        Assert.Equal("", (await Gm(cid, "@resetcooltime")).Message);
    }

    [Fact]
    public async Task OptionSetsTheThreeOptionValues()
    {
        var (c, cid, p) = await EnterAsync();
        await using var _c = c;
        var bad = await Gm(cid, "@option");
        Assert.False(bad.Ok);
        Assert.StartsWith("Please enter at least one option.", bad.Message);
        Assert.False((await Gm(cid, "@option 0 -1 0")).Ok);
        var r = await Gm(cid, "@option 4 2 8"); // opt1 OPT1_FREEZE, opt2 OPT2_CURSE, OPTION_CART1
        Assert.True(r.Ok);
        Assert.Equal("Options changed.", r.Message);
        Assert.Equal(8, Options(cid).Option);
        var change = ZcStateChange.Decode(await c.Map!.ExpectAsync(ZcStateChange.PacketId));
        Assert.Equal((p.Id, 4, 2, 8), ((int)change.Aid, (int)change.BodyState, (int)change.HealthState, change.EffectState));
        Assert.True((await Gm(cid, "@option 0 0 0")).Ok);
    }

    [Fact]
    public async Task MountNeedsTheRidingSkillAndToggles()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        var no = await Gm(cid, "@mount");
        Assert.False(no.Ok);
        Assert.StartsWith("You can not mount a Peco Peco with your current job.", no.Message);
        Assert.True((await Gm(cid, "@jobchange 7")).Ok); // Knight
        await c.Map!.DrainAsync(0.3);
        Assert.True((await Gm(cid, "@allskill")).Ok); // KN_RIDING with its tree prerequisites
        Assert.Contains(f.Server.Api.Skill.GetSkills(new CallContext(Caller.System, cid)).Value!, s => s.SkillId == SkillIds.KN_RIDING && s.Level == 1);
        Assert.Equal("You have mounted a Peco Peco.", (await Gm(cid, "@mount")).Message);
        Assert.Equal(UnitOption.OptionRiding, Options(cid).Option & UnitOption.OptionRiding);
        Assert.Equal("You have released your Peco Peco.", (await Gm(cid, "@mountpeco")).Message);
        Assert.Equal(0, Options(cid).Option & UnitOption.OptionRiding);
    }

    [Fact]
    public async Task Mount2TogglesAllRiding()
    {
        var (c, cid, _) = await EnterAsync();
        await using var _c = c;
        var on = await Gm(cid, "@mount2");
        Assert.Equal("NOTICE: If you crash with mount your LUA is outdated.\nYou have mounted.", on.Message);
        Assert.True(HasStatus(cid, "SC_ALL_RIDING"));
        Assert.True(Options(cid).Mounting);
        Assert.EndsWith("You have released your mount.", (await Gm(cid, "@mount2")).Message);
        Assert.False(HasStatus(cid, "SC_ALL_RIDING"));
    }

    [Fact]
    public async Task HealApFillsHealsAndTakes()
    {
        var (c, cid, p) = await EnterAsync();
        await using var _c = c;
        await p.Map!.Actor.Ask(() => { p.Character.MaxAp = 100; p.Character.Ap = 40; return 0; });
        Assert.Equal("AP recovered.", (await Gm(cid, "@healap 10")).Message);
        Assert.Equal(50, await p.Map.Actor.Ask(() => p.Character.Ap));
        Assert.Equal("AP modified.", (await Gm(cid, "@healap -20")).Message);
        Assert.Equal(30, await p.Map.Actor.Ask(() => p.Character.Ap));
        Assert.Equal("AP recovered.", (await Gm(cid, "@healap")).Message);
        Assert.Equal(100, await p.Map.Actor.Ask(() => p.Character.Ap));
        Assert.Equal("AP have already been recovered.", (await Gm(cid, "@healap")).Message);
    }

    [Fact]
    public async Task SpiritBallAndSoulBallSetTheCount()
    {
        var (c, cid, p) = await EnterAsync();
        await using var _c = c;
        Assert.Equal("Please enter an amount (usage: @spiritball <number: 0-15>).", (await Gm(cid, "@spiritball 16")).Message.Split('\n')[0]);
        Assert.False((await Gm(cid, "@spiritball")).Ok);
        var r = await Gm(cid, "@spiritball 5");
        Assert.True(r.Ok);
        Assert.Equal("", r.Message);
        var spirits = ZcSpirits.Decode(await c.Map!.ExpectAsync(ZcSpirits.PacketId));
        Assert.Equal(((uint)p.Id, (short)5), (spirits.Aid, spirits.Num));
        Assert.Equal(5, await p.Map!.Actor.Ask(() => p.SkillState.SpiritBall));
        Assert.True((await Gm(cid, "@spiritball 0")).Ok);
        Assert.Equal(0, await p.Map.Actor.Ask(() => p.SkillState.SpiritBall));

        Assert.Equal("Usage: @soulball <number: 0-20>", (await Gm(cid, "@soulball 21")).Message.Split('\n')[0]);
        var matk = await p.Map.Actor.Ask(() => (p.Status.MatkMin, p.Status.MatkMax));
        Assert.True((await Gm(cid, "@soulball 7")).Ok);
        // status.cpp:6274-6278: 3 MATK per soul sphere, recalculated by SC_SOULENERGY (CalcFlags Matk)
        Assert.Equal((matk.MatkMin + 21, matk.MatkMax + 21), await p.Map.Actor.Ask(() => (p.Status.MatkMin, p.Status.MatkMax)));
        var soul = ZcSoulenergy.Decode(await c.Map.ExpectAsync(ZcSoulenergy.PacketId));
        Assert.Equal(((uint)p.Id, (ushort)7), (soul.Aid, soul.Num));
        Assert.True(HasStatus(cid, "SC_SOULENERGY"));
        Assert.True((await Gm(cid, "@soulball 0")).Ok);
        Assert.Equal(0, await p.Map.Actor.Ask(() => p.SkillState.SoulBall));
        Assert.False(HasStatus(cid, "SC_SOULENERGY"));
        Assert.Equal(matk, await p.Map.Actor.Ask(() => (p.Status.MatkMin, p.Status.MatkMax)));
    }
}
