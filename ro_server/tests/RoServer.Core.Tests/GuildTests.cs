// Guilds (M4): guild_payexp tax numbers, guild_calcinfo level ups, clif_validate_emblem.
using System.IO.Compression;
using RoServer.Core.Data;
using RoServer.Core.Social;
using RoServer.Core.Status;
using RoServer.Core.Tests.Rewards;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class GuildTests
{
    /// <summary>A world whose guild table is lv1 100 / lv2 300 / lv3 600, and a guild with the player as master.</summary>
    private static async Task<(RewardEnv Env, GameWorld World, Player P, int GuildId)> Setup(int expMode, int expRate = 100, Action<Guild>? configure = null)
    {
        var env = new RewardEnv();
        var shared = TestData.Data();
        var data = new GameData
        {
            Items = shared.Items, Maps = shared.Maps, Jobs = shared.Jobs, Refine = shared.Refine, Battle = shared.Battle,
            Status = shared.Status, AttrFix = shared.AttrFix, SizeFix = shared.SizeFix, StatPoints = shared.StatPoints,
            LevelPenalty = shared.LevelPenalty, Mobs = shared.Mobs,
            Guilds = GuildDb.With(new Dictionary<int, long> { [1] = 100, [2] = 300, [3] = 600 }, expRate),
        };
        var world = new GameWorld(data, env.Clock);
        var p = env.AddPlayer(20, 20, out _, baseLevel: 10);
        Assert.True(world.TryAddOnline(p));
        var store = new MemoryGuildStore
        {
            CharLookup = cid => cid == p.CharId ? new GuildLoad.MemberChar(cid, p.Character.Name, 0, 0, 0, 0, 10, 0) : null,
        };
        world.Guilds.Store = store;
        var g = new Guild { Name = "Tax Guild", Master = p.Character.Name };
        g.Members[0].AccountId = p.AccountId;
        g.Members[0].CharId = p.CharId;
        g.Positions[0].Name = "Master";
        g.Positions[0].ExpMode = expMode;
        configure?.Invoke(g);
        var id = await store.CreateAsync(GuildSnapshot.Of(g));
        p.Character.GuildId = id;
        await world.Guilds.MemberJoinedAsync(p);
        env.Map.Actor.Pump();
        return (env, world, p, id);
    }

    [Theory]
    [InlineData(0, 0)]     // exp_mode 0: nothing taken
    [InlineData(10, 100)]  // 10% of 1000
    [InlineData(33, 330)]
    [InlineData(100, 1000)] // 100 and above: everything
    public async Task PayExpTakesThePositionsShare(int expMode, long taken)
    {
        var (_, _, p, _) = await Setup(expMode);
        Assert.Equal(taken, GuildService.PayExp(p, 1000));
    }

    [Fact]
    public async Task GainTaxesBaseExpButNotJobExp()
    {
        var (env, _, p, _) = await Setup(10);
        env.Run(() => Experience.Gain(p, env.Data, 50, 5));
        Assert.Equal(45, p.Character.BaseExp); // pc_gainexp: base_exp -= guild_payexp(sd, base_exp) -> 50 - 5
        Assert.Equal(5, p.Character.JobExp); // job exp is not taxed
    }

    [Fact]
    public async Task PayExpTimerRaisesTheGuildLevelAndGivesSkillPoints()
    {
        var (env, world, p, id) = await Setup(100);
        Assert.Equal(1, world.Guilds.Find(id)!.GuildLv);
        Assert.Equal(450, GuildService.PayExp(p, 450));
        world.Guilds.PayExpTimer();
        env.Map.Actor.Pump();
        var g = world.Guilds.Find(id)!;
        // guild_calcinfo: 450 -> lv2 (100 used), 350 -> lv3 (300 used), 50 left, one skill point per level.
        Assert.Equal(3, g.GuildLv);
        Assert.Equal(50, g.Exp);
        Assert.Equal(600, g.NextExp);
        Assert.Equal(2, g.SkillPoint);
        Assert.Equal(450, g.Members[0].Exp); // GMI_EXP: the member's contribution
    }

    [Fact]
    public async Task GuildExpRateScalesWhatTheGuildGets()
    {
        var (_, world, p, id) = await Setup(100, expRate: 50);
        GuildService.PayExp(p, 80);
        world.Guilds.PayExpTimer();
        var g = world.Guilds.Find(id)!;
        Assert.Equal(40, g.Exp);              // char_athena.conf guild_exp_rate 50
        Assert.Equal(80, g.Members[0].Exp);   // the member keeps the full amount
    }

    [Fact]
    public async Task MemberJoinedSendsTheGuildToTheMember()
    {
        var (_, world, p, id) = await Setup(0);
        Assert.Same(world.Guilds.Find(id), p.GuildState.Guild);
        Assert.True(p.GuildState.MasterFlag);
        Assert.Equal(1, world.Guilds.Find(id)!.ConnectMember);
    }

    private static byte[] Zip(byte[] raw)
    {
        using var output = new MemoryStream();
        using (var z = new ZLibStream(output, CompressionLevel.Optimal)) z.Write(raw);
        return output.ToArray();
    }

    private static byte[] Bitmap(int pixels, bool magenta)
    {
        var size = 54 + pixels * 3;
        var b = new byte[size];
        b[0] = (byte)'B'; b[1] = (byte)'M';
        BitConverter.GetBytes(size).CopyTo(b, 2);
        BitConverter.GetBytes(54).CopyTo(b, 10);
        for (var i = 0; i < pixels; i++)
        {
            var o = 54 + i * 3;
            if (magenta) { b[o] = 0xFF; b[o + 1] = 0x00; b[o + 2] = 0xFF; }
            else { b[o] = 0x10; b[o + 1] = 0x20; b[o + 2] = 0x30; }
        }
        return b;
    }

    [Fact]
    public void ValidateEmblemChecksZipBitmapAndTransparency()
    {
        Assert.Equal(1, GuildService.ValidateEmblem([1, 2, 3], 80));                 // not zlib
        Assert.Equal(1, GuildService.ValidateEmblem(Zip(new byte[40]), 80));          // not "BM"
        Assert.Equal(0, GuildService.ValidateEmblem(Zip(Bitmap(24 * 24, false)), 80));
        Assert.Equal(2, GuildService.ValidateEmblem(Zip(Bitmap(24 * 24, true)), 80));  // all magenta
        Assert.Equal(0, GuildService.ValidateEmblem(Zip(Bitmap(24 * 24, true)), 100)); // limit 100: not checked
    }

    [Fact]
    public async Task NamePacketCarriesGuildAndPositionNames()
    {
        var (_, world, p, _) = await Setup(0);
        var name = world.Guilds.Read(() => GuildPackets.Name(p));
        Assert.Equal("Tax Guild", System.Text.Encoding.Latin1.GetString(name.GuildName).TrimEnd('\0'));
        Assert.Equal("Master", System.Text.Encoding.Latin1.GetString(name.PositionName).TrimEnd('\0'));
        Assert.IsType<ZcAckReqnameall2>(name);
    }
    [Fact]
    public async Task LongNamesAreCutLikeSafestrncpy()
    {
        // NAME_LENGTH 24, MAX_GUILDMES1 60, MAX_GUILDMES2 120, expulsion message 40: at most size - 1 bytes each,
        // so every guild packet still encodes (the generated encoder rejects text that does not fit).
        var longName = new string('N', 40);
        var (env, world, p, id) = await Setup(10, configure: g =>
        {
            g.Name = longName;
            g.Mes1 = new string('S', 80);
            g.Mes2 = new string('M', 200);
            for (var i = 0; i < Guild.MaxPosition; i++) g.Positions[i].Name = new string('P', 30);
            g.Expulsions[0].AccountId = 99; g.Expulsions[0].CharId = 98;
            g.Expulsions[0].Name = longName; g.Expulsions[0].Mes = new string('E', 60);
        });
        p.Character.Name = longName;
        var packets = world.Guilds.Read(() => new IPacket?[]
        {
            GuildPackets.BelongInfo(p), GuildPackets.BasicInfo(p), GuildPackets.AllianceInfo(p), GuildPackets.MemberList(p),
            GuildPackets.PositionNameList(p), GuildPackets.PositionInfoList(p), GuildPackets.SkillInfo(p, env.Data.Guilds),
            GuildPackets.Notice(p), GuildPackets.Invite(p.GuildState.Guild!), GuildPackets.ExpulsionList(p),
            GuildPackets.ReqAlliance(1, longName), GuildPackets.PositionSelected(p), GuildPackets.Name(p, longName),
        });
        foreach (var packet in packets)
        {
            Assert.NotNull(packet);
            packet.Encode(); // throws ProtocolException when a name does not fit
        }
        var name = world.Guilds.Read(() => GuildPackets.Name(p));
        Assert.Equal(new string('N', 23), System.Text.Encoding.Latin1.GetString(name.GuildName).TrimEnd('\0'));
        Assert.Equal(new string('P', 23), System.Text.Encoding.Latin1.GetString(name.PositionName).TrimEnd('\0'));
        var notice = world.Guilds.Read(() => GuildPackets.Notice(p))!;
        Assert.Equal((59, 119), (notice.Subject.Length, notice.Notice.Length));
    }
}
