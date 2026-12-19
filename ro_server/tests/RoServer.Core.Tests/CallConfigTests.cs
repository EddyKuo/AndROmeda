// The /call setting (CZ_CONFIG type CONFIG_CALL) and the skills that respect it. Expected behaviour from rathena
// (commit 1c33058): clif.cpp:17726-17764 (clif_parse_configuration), skills/acolyte/convenio.cpp:42-45,
// skill.cpp:4512-4513 (GD_EMERGENCYCALL), 4924-4955 (WE_CALL* fail in skill_castend_id).
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class CallConfigTests
{
    [Fact]
    public void ConfigurationRequestsSetTheCharacterAndAnswer()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var p = env.AddPlayer(10, 10, 0, out var client);
        Assert.True(env.Run(() => PlayerConfiguration.Set(p, PlayerConfiguration.Call, true, env.Data)));
        Assert.True(p.Character.DisableCall);
        var answer = Assert.Single(client.Of<ZcConfig>());
        Assert.Equal((1u, 1u), (answer.ConfigType, answer.Enabled));
        Assert.True(env.Run(() => PlayerConfiguration.Set(p, PlayerConfiguration.OpenEquipmentWindow, true, env.Data)));
        Assert.True(p.Character.ShowEquip);
        // no pet / no homunculus: refused without an answer (clif.cpp:17739-17752); an unknown type only warns
        client.Clear();
        Assert.False(env.Run(() => PlayerConfiguration.Set(p, PlayerConfiguration.PetAutofeed, true, env.Data)));
        Assert.False(env.Run(() => PlayerConfiguration.Set(p, PlayerConfiguration.HomunculusAutofeed, true, env.Data)));
        Assert.False(env.Run(() => PlayerConfiguration.Set(p, 4, true, env.Data)));
        Assert.Empty(client.Of<ZcConfig>());
    }

    [Fact]
    public async Task ConvenioLeavesMembersWithCallOff()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var leader = env.AddPlayer(10, 10, 4057 /* Arch Bishop */, out _, "AB_");
        var called = env.AddPlayer(20, 20, 4, out _);
        var off = env.AddPlayer(22, 20, 4, out _);
        var party = await env.World.Social.Parties.CreateAsync(leader, "CallTeam", 0, 0);
        Assert.True(party > 0);
        foreach (var m in new[] { called, off })
        {
            Assert.True(env.World.Social.Parties.Invite(leader, m.Character.Name));
            Assert.True(env.World.Social.Parties.ReplyInvite(m, party, 1));
        }
        env.Map.Actor.Pump();
        off.Character.DisableCall = true;
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_CONVENIO)!.CastEndNoDamageId(env.Map, leader, leader, 1, env.World.Clock.NowMs, 0));
        env.Advance(100);
        Assert.Equal((10, 10), (called.X, called.Y)); // pc_setpos to the leader
        Assert.Equal((22, 20), (off.X, off.Y));
        Assert.Same(env.Map, off.Map);
    }

    [Fact]
    public void CallPartnerFailsWhenThePartnerHasCallOff()
    {
        var env = new LeftoverGapTests.WorldEnv();
        var p = env.AddPlayer(10, 10, 4, out var client);
        var partner = env.AddPlayer(30, 30, 4, out _);
        p.Character.PartnerId = partner.CharId;
        partner.Character.PartnerId = p.CharId;
        partner.Character.DisableCall = true;
        p.SkillState.ItemSkills[WeddingSkills.WE_CALLPARTNER] = 1; // the wedding ring's skill
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, WeddingSkills.WE_CALLPARTNER, 1, p.Id)));
        env.Advance(3000);
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == WeddingSkills.WE_CALLPARTNER);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.UnitId == WeddingSkills.UntCallFamily);

        // with /call on the unit is placed
        partner.Character.DisableCall = false;
        client.Clear();
        env.Advance(10_000);
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, WeddingSkills.WE_CALLPARTNER, 1, p.Id)));
        env.Advance(3000);
        Assert.DoesNotContain(client.Of<ZcAckTouseskill>(), a => a.SkillId == WeddingSkills.WE_CALLPARTNER);
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.UnitId == WeddingSkills.UntCallFamily);
    }
}
