// Mercenary skills over the socket: a Bowman Scroll 1 hires MER_ARCHER01 (db/mercenary_db.yml: MA_DOUBLE 2,
// MER_AUTOBERSERK 1), the master gets ZC_MER_SKILLINFO_LIST, and CZ_USE_SKILL2 with a mercenary skill id makes the
// mercenary cast it (clif_parse_skill_toid -> clif_parse_UseSkillToId_mercenary, rathena clif.cpp:12818-12840, 12880-12895).
using System.Buffers.Binary;
using RoServer.Core.Skills;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class MercenarySkillWireTests(ServerFixture f)
{
    private const int BowMercenaryScroll1 = 12153;
    private static readonly CallContext Sys = new(Caller.System);

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private Task Gm(int charId, string command) => f.Server.Gm.RunAsync(Caller.Gm(1, 99), charId, command);

    private static async Task<T> Expect<T>(TestConnection map, ushort id, Func<byte[], T> decode, Func<T, bool>? match = null, double seconds = 5)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            var p = await map.NextAsync(until - DateTime.UtcNow);
            if (p is null) break;
            if (Id(p) == id && decode(p) is var v && (match?.Invoke(v) ?? true)) return v;
        }
        throw new Xunit.Sdk.XunitException($"no packet 0x{id:x4}");
    }

    [Fact]
    public async Task HiredArcherGetsItsSkillListAndCastsOnOrder()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        var detail = f.Server.Api.Player.GetDetail(Sys, cid).Value!;
        var mapName = detail.Info.Position.Map;
        await Gm(cid, $"@item {BowMercenaryScroll1} 1");
        var index = f.Server.Api.Player.GetDetail(Sys, cid).Value!.Items.First(i => i.ItemId == BowMercenaryScroll1).Index;
        await c.Map!.SendAsync(new CzUseItem2 { Index = (ushort)(index + 2), Aid = c.Aid });
        var list = await Expect(c.Map, ZcMerSkillinfoList.PacketId, b => ZcMerSkillinfoList.Decode(b));
        Assert.Equal([MercenarySkills.MA_DOUBLE, MercenarySkills.MER_AUTOBERSERK], list.Skills.Select(s => (int)s.Id));
        var merc = f.Server.Api.Mercenary.Get(Sys, cid).Value!;

        // a self skill: the target becomes the mercenary
        await c.Map.SendAsync(new CzUseSkill2 { SkillId = MercenarySkills.MER_AUTOBERSERK, SkillLv = 1, TargetId = c.Aid });
        await Expect(c.Map, ZcUseSkill.PacketId, b => ZcUseSkill.Decode(b),
            u => u.SkillId == MercenarySkills.MER_AUTOBERSERK && u.SrcAid == (uint)merc.UnitId && u.TargetAid == (uint)merc.UnitId, seconds: 10);

        // Double Strafe on a Poring on the mercenary's cell, once the AutoBerserk delay is over (no fixed sleep: the
        // mercenary's can-act tick is read on the map's actor)
        var map = f.Server.World.Map(mapName)!;
        await TestWait.Until(async () => await map.Actor.Ask(() => map.Players.First(x => x.CharId == cid).Merc is { } m && map.Now >= m.CanActTick));
        var at = f.Server.Api.Mercenary.Get(Sys, cid).Value!.Position!;
        var poring = f.Server.Api.Monster.Spawn(Sys, new MonsterSpawn(mapName, at.X, at.Y, "PORING")).Value!.Single();
        await c.Map.SendAsync(new CzUseSkill2 { SkillId = MercenarySkills.MA_DOUBLE, SkillLv = 2, TargetId = (uint)poring });
        await Expect(c.Map, ZcNotifySkill.PacketId, b => ZcNotifySkill.Decode(b),
            n => n.SkillId == MercenarySkills.MA_DOUBLE && n.Aid == (uint)merc.UnitId && n.TargetId == (uint)poring, seconds: 10);
    }

    /// <summary>skillcooldown_mercenary (db/migrations/0019): a cooldown still running at logout comes back with the
    /// mercenary (mercenary_save / mapif_mercenary_save, mapif_mercenary_load / mercenary_recv_data). The cooldown is
    /// started on the map's actor (skill_blockmerc_start), so the test does not depend on where the mercenary stands.</summary>
    [Fact]
    public async Task MercenaryCooldownSurvivesARelog()
    {
        const int MerLokiShadow = 2937; // db/re/mercenary_db.yml: MER_INVINCIBLEOFF2
        const int Long = 600_000; // far longer than the test, so the time left cannot run out on a slow machine
        var user = await f.NewAccountWithCharAsync();
        int cid;
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            cid = (int)c.CharList!.Characters[0].Gid;
            Assert.True(f.Server.Api.Mercenary.Create(new CallContext(Caller.Gm(1, 99), cid), MerLokiShadow, 3_600_000).Ok);
            await Expect(c.Map!, ZcMerSkillinfoList.PacketId, b => ZcMerSkillinfoList.Decode(b));
            var map = f.Server.World.Map(f.Server.Api.Player.GetDetail(Sys, cid).Value!.Info.Position.Map)!;
            Assert.True(await map.Actor.Ask(() =>
            {
                var md = map.Players.First(x => x.CharId == cid).Merc!;
                return MercenarySkills.BlockStart(md, MercenarySkills.MER_INVINCIBLEOFF2, Long, map.Now);
            }));
            await Expect(c.Map!, ZcSkillPostdelay.PacketId, b => ZcSkillPostdelay.Decode(b),
                d => d.SkillId == MercenarySkills.MER_INVINCIBLEOFF2 && d.DelayTm == Long);
        }
        await TestWait.Until(() => f.Server.World.OnlineByChar(cid) is null);
        Assert.Null(f.Server.World.OnlineByChar(cid));

        await using var again = new TestClient(f);
        await again.EnterMapAsync(user);
        var cd = await Expect(again.Map!, ZcSkillPostdelay.PacketId, b => ZcSkillPostdelay.Decode(b),
            d => d.SkillId == MercenarySkills.MER_INVINCIBLEOFF2, seconds: 15);
        Assert.InRange(cd.DelayTm, 1u, (uint)Long); // the time left, less what the relog took
    }
}
