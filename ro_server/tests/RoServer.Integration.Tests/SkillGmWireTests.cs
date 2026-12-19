// @skpoint, @allskill and @skreset (atcommand.cpp) through the GM command runner, and the memo request
// (CZ_REMEMBER_WARPPOINT -> ZC_ACK_REMEMBER_WARPPOINT) over a real socket.
using RoServer.Core.Skills;
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class SkillGmWireTests(ServerFixture f)
{
    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private PlayerDetail Get(int charId) => f.Server.Api.Player.GetDetail(new CallContext(Caller.System), charId).Value!;

    private int Level(int charId, int skillId) =>
        f.Server.Api.Skill.GetSkills(new CallContext(Caller.System, charId)).Value!.SingleOrDefault(s => s.SkillId == skillId)?.Level ?? 0;

    [Fact]
    public async Task SkillPointAllSkillAndReset()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var charId = (int)c.CharList!.Characters[0].Gid;

        var add = await Gm(charId, "@skpoint 5");
        Assert.True(add.Ok);
        Assert.Equal("Number of skill points changed.", add.Message);
        Assert.Equal(5, Get(charId).SkillPoint);
        Assert.False((await Gm(charId, "@skpoint 0")).Ok);
        Assert.True((await Gm(charId, "@skpoint -10")).Ok); // never below 0
        Assert.Equal(0, Get(charId).SkillPoint);
        Assert.False((await Gm(charId, "@skpoint -1")).Ok); // Unable to decrease the number/value.

        // Mage with every skill of the tree at its maximum level
        Assert.True((await Gm(charId, "@jobchange 2")).Ok);
        await c.Map!.DrainAsync(0.3);
        var all = await Gm(charId, "@allskill");
        Assert.True(all.Ok);
        Assert.Equal("All skills have been added to your skill tree.", all.Message);
        Assert.Equal(10, Level(charId, SkillIds.MG_FIREBOLT));
        Assert.Equal(10, Level(charId, SkillIds.MG_COLDBOLT));
        await c.Map.ExpectAsync(ZcSkillinfoList.PacketId);

        var reset = await Gm(charId, "@skreset");
        Assert.True(reset.Ok);
        Assert.EndsWith("skill points reset.", reset.Message);
        Assert.Equal(0, Level(charId, SkillIds.MG_FIREBOLT));
        Assert.True(Get(charId).SkillPoint > 0);
    }

    [Fact]
    public async Task MemoNeedsWarpPortalLevelTwo()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var ctx = new CallContext(Caller.System, charId);

        await c.Map!.DrainAsync(0.3);
        await c.Map.SendAsync(new CzRememberWarppoint());
        Assert.Equal(WarpMenu.MemoNotLearned, ZcAckRememberWarppoint.Decode(await c.Map.ExpectAsync(ZcAckRememberWarppoint.PacketId)).Type);

        // an Acolyte with the skill_tree prerequisites (AL_WARP needs AL_TELEPORT 2, which needs AL_RUWACH 1)
        Assert.True((await Gm(charId, "@jobchange 4")).Ok);
        Assert.True(f.Server.Api.Skill.SetSkill(ctx, SkillIds.NV_BASIC, 9).Ok);
        Assert.True(f.Server.Api.Skill.SetSkill(ctx, SkillIds.AL_RUWACH, 1).Ok);
        Assert.True(f.Server.Api.Skill.SetSkill(ctx, SkillIds.AL_TELEPORT, 2).Ok);
        Assert.True(f.Server.Api.Skill.SetSkill(ctx, SkillIds.AL_WARP, 1).Ok);
        await c.Map.DrainAsync(0.3);
        await c.Map.SendAsync(new CzRememberWarppoint());
        Assert.Equal(WarpMenu.MemoLowLevel, ZcAckRememberWarppoint.Decode(await c.Map.ExpectAsync(ZcAckRememberWarppoint.PacketId)).Type);

        Assert.True(f.Server.Api.Skill.SetSkill(ctx, SkillIds.AL_WARP, 2).Ok);
        await c.Map.SendAsync(new CzRememberWarppoint());
        Assert.Equal(WarpMenu.MemoSuccess, ZcAckRememberWarppoint.Decode(await c.Map.ExpectAsync(ZcAckRememberWarppoint.PacketId)).Type);
    }
}
