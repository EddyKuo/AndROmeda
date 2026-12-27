// M6-1 over real sockets: learn skills with CZ_UPGRADE_SKILLLEVEL after @jlevel / @jobchange, cast MG_FIREBOLT on a
// Poring with CZ_USE_SKILL2 (ZC_NOTIFY_SKILL, the Poring dies) and heal oneself with AL_HEAL.
using System.Buffers.Binary;
using RoServer.Core.Skills;
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class SkillWireTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private PlayerDetail Get(int charId) => f.Server.Api.Player.GetDetail(new CallContext(Caller.System), charId).Value!;

    /// <summary>Spends the points one CZ_UPGRADE_SKILLLEVEL at a time; each answer is ZC_SKILLINFO_UPDATE.</summary>
    private static async Task UpgradeAsync(TestClient c, int skillId, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await c.Map!.SendAsync(new CzUpgradeSkilllevel { SkillId = (ushort)skillId });
            await c.Map.ExpectAsync(ZcSkillinfoUpdate.PacketId);
        }
    }

    /// <summary>Waits for ZC_USESKILL_ACK; a ZC_ACK_TOUSESKILL (clif_skill_fail) fails the test with its cause.</summary>
    private static async Task ExpectCastAsync(TestClient c)
    {
        var until = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < until)
        {
            var p = await c.Map!.NextAsync(until - DateTime.UtcNow);
            if (p is null) break;
            if (Id(p) == ZcUseskillAck.PacketId) return;
            if (Id(p) == ZcAckTouseskill.PacketId) Assert.Fail($"skill failed, cause {ZcAckTouseskill.Decode(p).Cause}");
        }
        Assert.Fail("no ZC_USESKILL_ACK");
    }

    /// <summary>CZ_ADVANCED_STATUS_CHANGE spends trait points (clif_parse_traitstatus_up); a trait nobody has is refused.</summary>
    [Fact]
    public async Task FourthJobRaisesATrait()
    {
        var user = await f.NewAccountWithCharAsync("izlude", 128, 110);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var charId = (int)c.CharList!.Characters[0].Gid;
        Assert.True((await Gm(charId, "@jobchange 4252")).Ok); // Dragon Knight
        Assert.True((await Gm(charId, "@blvl 230")).Ok);
        await c.Map!.DrainAsync(0.3);
        await c.Map.SendAsync(new CzAdvancedStatusChange { StatusId = 219, Amount = 2 }); // SP_POW
        var ack = ZcStatusChangeAck.Decode(await c.Map.ExpectAsync(ZcStatusChangeAck.PacketId));
        Assert.Equal((219, 1, 2), (ack.StatusId, ack.Ok, ack.Value));
        await c.Map.SendAsync(new CzAdvancedStatusChange { StatusId = 219, Amount = 0 });
        Assert.Equal(0, ZcStatusChangeAck.Decode(await c.Map.ExpectAsync(ZcStatusChangeAck.PacketId)).Ok);
    }

    [Fact]
    public async Task MageLearnsFireBoltAndKillsAPoring()
    {
        var user = await f.NewAccountWithCharAsync("izlude", 128, 110);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var charId = (int)c.CharList!.Characters[0].Gid;

        // Novice job level 10: 9 points for NV_BASIC, then Mage (pc_jobchange) and 9 points for Fire Bolt
        Assert.True((await Gm(charId, "@jlevel 9")).Ok);
        await UpgradeAsync(c, SkillIds.NV_BASIC, 9);
        Assert.True((await Gm(charId, "@jobchange 2")).Ok);
        Assert.Equal(2, Get(charId).Info.Class);
        Assert.True((await Gm(charId, "@jlevel 9")).Ok);
        await UpgradeAsync(c, SkillIds.MG_FIREBOLT, 9);
        var skills = f.Server.Api.Skill.GetSkills(new CallContext(Caller.System, charId)).Value!;
        Assert.Equal(9, skills.Single(s => s.SkillId == SkillIds.MG_FIREBOLT).Level);
        Assert.True((await Gm(charId, "@allstats 99")).Ok); // MATK for nine bolts
        Assert.True((await Gm(charId, "@heal")).Ok); // full HP and SP (Fire Bolt 9 costs 28 SP)

        var ctx = new CallContext(Caller.System);
        var before = f.Server.Api.Monster.List(ctx, "izlude").Value!.Where(m => m.OneTime).Select(m => m.UnitId).ToHashSet();
        Assert.True((await Gm(charId, "@monster PORING 1")).Ok);
        var poring = f.Server.Api.Monster.List(ctx, "izlude").Value!.Single(m => m.OneTime && !before.Contains(m.UnitId));

        await c.Map!.DrainAsync(0.3);
        await c.Map.SendAsync(new CzUseSkill2 { SkillId = (ushort)SkillIds.MG_FIREBOLT, SkillLv = 9, TargetId = (uint)poring.UnitId });
        // ZC_USESKILL_ACK (cast bar), then ZC_NOTIFY_SKILL at the end of the cast
        await ExpectCastAsync(c);
        var hit = ZcNotifySkill.Decode(await c.Map.ExpectAsync(ZcNotifySkill.PacketId, 8));
        Assert.Equal(SkillIds.MG_FIREBOLT, hit.SkillId);
        Assert.Equal((uint)poring.UnitId, hit.TargetId);
        Assert.Equal(9, hit.Count);
        Assert.True(hit.Damage > 0);

        // the damage lands after the motion; the Poring dies (ZC_NOTIFY_VANISH type 1)
        var until = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < until)
        {
            var p = await c.Map.NextAsync(until - DateTime.UtcNow);
            if (p is not null && Id(p) == ZcNotifyVanish.PacketId && ZcNotifyVanish.Decode(p) is { } v && v.Gid == (uint)poring.UnitId && v.Type == 1)
                return;
        }
        Assert.Fail("the Poring did not die");
    }

    [Fact]
    public async Task AcolyteHealsItself()
    {
        var user = await f.NewAccountWithCharAsync("izlude", 128, 110);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var sys = new CallContext(Caller.System, charId);
        Assert.True(f.Server.Api.Skill.SetSkill(sys, SkillIds.NV_BASIC, 9).Ok);
        Assert.True(f.Server.Api.Skill.JobChange(sys, 4).Ok); // JOB_ACOLYTE
        Assert.True(f.Server.Api.Skill.SetSkill(sys, SkillIds.AL_HEAL, 1).Ok);
        Assert.True((await Gm(charId, "@heal -30 500")).Ok); // hurt, and SP for AL_HEAL (13)
        var hp = Get(charId).Info.Hp;

        await c.Map!.DrainAsync(0.3);
        await c.Map.SendAsync(new CzUseSkill2 { SkillId = (ushort)SkillIds.AL_HEAL, SkillLv = 1, TargetId = (uint)c.Aid });
        // clif_skill_nodamage: ZC_USE_SKILL with the amount healed as the level
        var until = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < until)
        {
            var p = await c.Map.NextAsync(until - DateTime.UtcNow);
            if (p is null || Id(p) != ZcUseSkill.PacketId) continue;
            var nd = ZcUseSkill.Decode(p);
            if (nd.SkillId != SkillIds.AL_HEAL) continue;
            Assert.True(nd.Level > 0);
            Assert.Equal(hp + nd.Level, Get(charId).Info.Hp);
            return;
        }
        Assert.Fail("no ZC_USE_SKILL for AL_HEAL");
    }
}
