// CZ_STANDING_RESURRECTION (0x0292) on a logged-in character: clif_parse_AutoRevive (rathena clif.cpp:15783-15789)
// runs pc_revive_item (pc.cpp:10170-10200), which stands a dead player up with a Token of Siegfried or
// SC_LIGHT_OF_REGENE (Core/Skills/HomunSSkills.Revive; the rules are tested in Core:HomunSSkillTests).
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.GameApi;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection6.Name)]
public sealed class StandingResurrectionTests(ServerFixture f)
{
    private const int TokenOfSiegfried = 7621; // db/re/item_db_etc.yml, in IG_TOKEN_OF_SIEGFRIED

    [Fact]
    public async Task ATokenStandsADeadPlayerUpAndIsUsedUp()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        Player? p = null;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });
        Assert.NotNull(p);
        await c.Map!.DrainAsync(0.3);
        Task<GmCommandResult> Gm(string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), cid, command);

        // alive: nothing happens
        await c.Map.SendAsync(new CzStandingResurrection());
        Assert.DoesNotContain(await c.Map.DrainAsync(0.3), r => BitConverter.ToUInt16(r, 0) == ZcResurrection.PacketId);

        await Gm($"@item {TokenOfSiegfried} 1");
        await Gm("@die");
        Assert.True(await p!.Map!.Actor.Ask(() => p.IsDead));
        await c.Map.DrainAsync(0.3);
        await c.Map.SendAsync(new CzStandingResurrection());
        await c.Map.ExpectAsync(ZcResurrection.PacketId);
        var after = await c.Map.DrainAsync(0.3);
        Assert.Contains(after, r => BitConverter.ToUInt16(r, 0) == ZcDeleteItemFromBody.PacketId);
        Assert.Contains(after, r => BitConverter.ToUInt16(r, 0) == ZcUseSkill.PacketId && ZcUseSkill.Decode(r).SkillId == SkillIds.ALL_RESURRECTION);
        // pc_revive -> pc_setstand: EFST_SIT goes off (rathena sent it in the 2026-12-15 comparison)
        Assert.Contains(after, r => BitConverter.ToUInt16(r, 0) == ZcMsgStateChange.PacketId && ZcMsgStateChange.Decode(r) is { Index: 622, State: 0 });
        Assert.False(await p.Map!.Actor.Ask(() => p.IsDead));
        Assert.Equal(await p.Map.Actor.Ask(() => p.Character.MaxHp), await p.Map.Actor.Ask(() => p.Character.Hp));
        Assert.DoesNotContain(await p.Map.Actor.Ask(() => p.Inventory.ToList()), i => i.NameId == TokenOfSiegfried);
    }
}
