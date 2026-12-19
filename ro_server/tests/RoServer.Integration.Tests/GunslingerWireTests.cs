// Gunslinger skills over real sockets (C4, 2026-12-12). A live test saw no answer to CZ_USE_SKILL2 for some GS_ skills.
// Reproduced here: the skills are learned (pc_checkskill > 0); the request came inside the act delay of the previous cast
// (canact_tick = tick + amotion at cast begin, unit.cpp:1962, 1972, 2538), and clif_parse_UseSkillToId answers that with
// USESKILL_FAIL_SKILLINTERVAL (clif.cpp:12936-12939), which clif_skill_fail drops unless sd->state.showdelay is set
// (clif.cpp:6011); showdelay starts off when display_skill_fail has bit 2, the default 2 (pc.cpp:2170-2171, conf/battle/skill.conf:173).
using System.Buffers.Binary;
using RoServer.Core.Skills;
using RoServer.GameApi;
using RoServer.Modules.Gm;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class GunslingerWireTests(ServerFixture f)
{
    private const int JobGunslinger = 24;

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private Task<GmCommandResult> Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    /// <summary>Waits for any answer to a skill request about skillId: ZC_USE_SKILL, ZC_USESKILL_ACK, ZC_NOTIFY_SKILL or
    /// ZC_ACK_TOUSESKILL. Returns the packet, or null.</summary>
    private static async Task<byte[]?> AnswerAsync(TestClient c, int skillId, double seconds = 5)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            var p = await c.Map!.NextAsync(until - DateTime.UtcNow);
            if (p is null) break;
            var id = Id(p);
            if (id == ZcUseSkill.PacketId && ZcUseSkill.Decode(p).SkillId == skillId) return p;
            if (id == ZcUseskillAck.PacketId && ZcUseskillAck.Decode(p).SkillId == skillId) return p;
            if (id == ZcNotifySkill.PacketId && ZcNotifySkill.Decode(p).SkillId == skillId) return p;
            if (id == ZcAckTouseskill.PacketId && ZcAckTouseskill.Decode(p).SkillId == skillId) return p;
        }
        return null;
    }

    private static Task UseAsync(TestClient c, int skillId) =>
        c.Map!.SendAsync(new CzUseSkill2 { SkillId = (ushort)skillId, SkillLv = 5, TargetId = (uint)c.Aid });

    [Fact]
    public async Task GunslingerSkillsAnswerOutsideTheActDelay()
    {
        var user = await f.NewAccountWithCharAsync("izlude", 128, 110);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var charId = (int)c.CharList!.Characters[0].Gid;
        var sys = new CallContext(Caller.System, charId);
        Assert.True(f.Server.Api.Skill.SetSkill(sys, SkillIds.NV_BASIC, 9).Ok);
        Assert.True(f.Server.Api.Skill.JobChange(sys, JobGunslinger).Ok);
        Assert.True(f.Server.Api.Skill.SetSkill(sys, GunslingerSkills.GS_GLITTERING, 5).Ok);
        Assert.True(f.Server.Api.Skill.SetSkill(sys, GunslingerSkills.GS_ADJUSTMENT, 1).Ok);
        Assert.True((await Gm(charId, "@heal")).Ok);
        Assert.True((await Gm(charId, "@zeny 10000")).Ok); // Glittering costs zeny
        var p = f.Server.World.OnlineByChar(charId)!;

        await c.Map!.DrainAsync(0.3);
        await UseAsync(c, GunslingerSkills.GS_GLITTERING);
        var glitter = await AnswerAsync(c, GunslingerSkills.GS_GLITTERING);
        Assert.NotNull(glitter);
        Assert.NotEqual(ZcAckTouseskill.PacketId, Id(glitter!)); // it went through: the act delay is set

        // inside the act delay: USESKILL_FAIL_SKILLINTERVAL, not shown by default
        await UseAsync(c, GunslingerSkills.GS_ADJUSTMENT);
        var early = await AnswerAsync(c, GunslingerSkills.GS_ADJUSTMENT, 0.2);
        Assert.Null(early);

        // with @showdelay on, the same request is answered
        p.SkillState.ShowDelay = true;
        await UseAsync(c, GunslingerSkills.GS_GLITTERING);
        var fail = await AnswerAsync(c, GunslingerSkills.GS_GLITTERING);
        Assert.NotNull(fail);
        Assert.Equal(ZcAckTouseskill.PacketId, Id(fail!));
        Assert.Equal((byte)SkillFail.SkillInterval, ZcAckTouseskill.Decode(fail!).Cause);
        p.SkillState.ShowDelay = null;

        // after the delay Adjustment is answered: it needs 15 SP and 2 coins, more than a new Gunslinger has
        await c.Map.DrainAsync(1.5);
        await UseAsync(c, GunslingerSkills.GS_ADJUSTMENT);
        var adj = await AnswerAsync(c, GunslingerSkills.GS_ADJUSTMENT);
        Assert.NotNull(adj);
        Assert.Equal(ZcAckTouseskill.PacketId, Id(adj!));
        var cause = ZcAckTouseskill.Decode(adj!).Cause;
        Assert.True(cause is (byte)SkillFail.SpInsufficient or (byte)SkillFail.Coins, $"cause {cause}");

        // with the SP there (at most 1 coin from the one Glittering), the missing coins are USESKILL_FAIL_COINS for the Gunslinger line (skill.cpp:9302-9306)
        p.Character.Sp = 100;
        await c.Map.DrainAsync(1.5);
        await UseAsync(c, GunslingerSkills.GS_ADJUSTMENT);
        adj = await AnswerAsync(c, GunslingerSkills.GS_ADJUSTMENT);
        Assert.NotNull(adj);
        var coins = ZcAckTouseskill.Decode(adj!);
        Assert.Equal((byte)SkillFail.Coins, coins.Cause);
        Assert.Equal(2, coins.Btype);
    }
}
