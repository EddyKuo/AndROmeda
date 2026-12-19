// MF_GUILDLOCK on the guild requests other than guild_break (local batch 29), rathena commit 1c33058:
// guild_invite (src/map/guild.cpp:941-945), guild_leave (1167-1175: msg 228, then the battleground's msg 670, then
// map_flag_gvg2 without a message), guild_expulsion (1208-1218: bg_id or guildlock, both msg 228, then the target on a
// GvG map), and the packet handlers clif_parse_CreateGuild / GuildRequestAlliance / GuildDelAlliance / GuildOpposition
// (src/map/clif.cpp:14263-14266, 14605-14611, 14647-14653, 14666-14672: the guild master check comes first).
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>A world with the test map "prt" and messages, players on it and guilds made through guild_create.</summary>
internal sealed class GuildTestWorld
{
    public GameWorld World { get; }
    public MemoryGuildStorageStore Storage { get; } = new();

    public GuildTestWorld(ItemDb? items = null)
    {
        var data = TestData.Data();
        World = new GameWorld(new GameData
        {
            Items = items ?? data.Items, Maps = new Dictionary<string, MapCells> { ["prt"] = new("prt", 30, 30, new byte[30 * 30]) },
            Jobs = data.Jobs, Refine = data.Refine, Battle = data.Battle, Status = data.Status, Mobs = data.Mobs, Messages = data.Messages,
        }, new ManualClock(1_000_000)) { RunActors = false, SpawnMobs = false };
        World.Guilds.Store = new MemoryGuildStore();
        World.Guilds.StorageStore = Storage;
    }

    public MapInstance Map => World.Map("prt")!;

    public void Pump()
    {
        for (var i = 0; i < 20 && Map.Actor.Pump() > 0; i++) { }
    }

    public Player Online(int charId, out FakeClient client)
    {
        client = new FakeClient();
        var row = new CharacterRow
        {
            CharId = charId, AccountId = 2_000_000 + charId, Name = $"G{charId}", LastMap = "prt", LastX = 5, LastY = 5,
            SaveMap = "prt", SaveX = 3, SaveY = 3, BaseLevel = 10, Hp = 100, MaxHp = 100, InventorySlots = 100,
        };
        var p = new Player(client, row.AccountId, 0, row);
        Assert.True(World.TryAddOnline(p));
        Map.Actor.Post(() => Map.Add(p));
        Pump();
        client.Clear();
        return p;
    }

    /// <summary>guild_create without the Emperium check, then the char side's answer.</summary>
    public async Task<int> Create(Player master, string name)
    {
        Assert.True(World.Guilds.Create(master, name, emperiumCheck: false));
        await TestWait.Until(() => (master.Character.GuildId ?? 0) != 0, between: () => Pump());
        Pump();
        var id = master.Character.GuildId ?? 0;
        Assert.True(id > 0);
        return id;
    }

    /// <summary>guild_invite + guild_reply_invite (accept).</summary>
    public void Join(Player master, Player member, int guildId)
    {
        Assert.True(World.Guilds.Invite(master, member));
        Assert.True(World.Guilds.ReplyInvite(member, guildId, 1));
        Pump();
        Assert.Equal(guildId, member.Character.GuildId);
    }

    /// <summary>A map_msg line as the client gets it (the test table may hold text Latin-1 cannot carry).</summary>
    public string Msg(int id) => Encoding.Latin1.GetString(Encoding.Latin1.GetBytes(World.Data.Msg(id)));

    public void Lock(bool on) => World.MapFlags.Values[("prt", MapFlags.GuildLock)] = on ? 1 : 0;

    public static List<string> Lines(FakeClient c) =>
        c.Of<ZcNotifyPlayerchat>().Select(m => Encoding.Latin1.GetString(m.Message).TrimEnd('\0')).ToList();
}

public sealed class GuildLockTests
{

    [Fact]
    public async Task TheInviteIsRefusedOnAGuildlockMap()
    {
        var t = new GuildTestWorld();
        var a = t.Online(162001, out var ca);
        var b = t.Online(162002, out var cb);
        var id = await t.Create(a, "LockInv");
        ca.Clear();
        t.Lock(true);
        Assert.False(t.World.Guilds.Invite(a, b));
        Assert.Equal([t.Msg(228)], GuildTestWorld.Lines(ca));
        Assert.Empty(cb.Of<ZcReqJoinGuild>());
        Assert.Equal(0, b.GuildState.InviteGuild);
        // the reply is not checked (guild_reply_invite has no guildlock step)
        t.Lock(false);
        Assert.True(t.World.Guilds.Invite(a, b));
        t.Lock(true);
        Assert.True(t.World.Guilds.ReplyInvite(b, id, 1));
        Assert.Equal(id, b.Character.GuildId);
    }

    [Fact]
    public async Task LeavingChecksTheGuildlockThenTheBattlegroundThenTheGvgMap()
    {
        var t = new GuildTestWorld();
        var a = t.Online(162011, out _);
        var b = t.Online(162012, out var cb);
        var id = await t.Create(a, "LockLeave");
        t.Join(a, b, id);
        cb.Clear();

        t.Lock(true);
        Assert.False(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        Assert.Equal([t.Msg(228)], GuildTestWorld.Lines(cb));
        t.Lock(false);

        // map_flag_gvg2: refused without a message
        t.World.MapFlags.Values[("prt", MapFlags.Gvg)] = 1;
        cb.Clear();
        Assert.False(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        Assert.Empty(GuildTestWorld.Lines(cb));
        t.World.MapFlags.Values[("prt", MapFlags.Gvg)] = 0;

        // sd.bg_id: msg 670
        var bg = t.World.Battlegrounds.Create("", BattlegroundTeamInfo.Empty);
        Assert.True(t.World.Battlegrounds.Join(bg, b, false));
        t.Pump();
        cb.Clear();
        Assert.False(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        Assert.Equal([t.Msg(670)], GuildTestWorld.Lines(cb));
        // both: the guildlock message comes first
        t.Lock(true);
        cb.Clear();
        Assert.False(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        Assert.Equal([t.Msg(228)], GuildTestWorld.Lines(cb));
        t.Lock(false);
        t.World.Battlegrounds.Leave(b, false, false);
        t.Pump();
        Assert.Equal(0, RoServer.Core.Battle.Battlegrounds.BgIdOf(b));

        Assert.True(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        t.Pump(); // the withdrawal runs on b's map actor (GuildService.WithdrawWithItems)
        Assert.Null(b.Character.GuildId);
    }

    [Fact]
    public async Task ExpellingChecksTheGuildlockAndTheBattlegroundWithOneMessageThenTheTargetsGvgMap()
    {
        var t = new GuildTestWorld();
        var a = t.Online(162021, out var ca);
        var b = t.Online(162022, out _);
        var id = await t.Create(a, "LockExp");
        t.Join(a, b, id);
        ca.Clear();

        t.Lock(true);
        Assert.False(t.World.Guilds.Expel(a, id, b.AccountId, b.CharId, "out"));
        Assert.Equal([t.Msg(228)], GuildTestWorld.Lines(ca));
        t.Lock(false);

        var bg = t.World.Battlegrounds.Create("", BattlegroundTeamInfo.Empty);
        Assert.True(t.World.Battlegrounds.Join(bg, a, false));
        t.Pump();
        ca.Clear();
        Assert.False(t.World.Guilds.Expel(a, id, b.AccountId, b.CharId, "out"));
        Assert.Equal([t.Msg(228)], GuildTestWorld.Lines(ca)); // msg 228, not 670: "TODO: for leave this is different messages"
        t.World.Battlegrounds.Leave(a, false, false);
        t.Pump();

        // the target online on a GvG map: refused without a message
        t.World.MapFlags.Values[("prt", MapFlags.GvgCastle)] = 1;
        ca.Clear();
        Assert.False(t.World.Guilds.Expel(a, id, b.AccountId, b.CharId, "out"));
        Assert.Empty(GuildTestWorld.Lines(ca));
        t.World.MapFlags.Values[("prt", MapFlags.GvgCastle)] = 0;

        Assert.True(t.World.Guilds.Expel(a, id, b.AccountId, b.CharId, "out"));
        t.Pump(); // the withdrawal runs on b's map actor (GuildService.WithdrawWithItems)
        Assert.Null(b.Character.GuildId);
    }

    [Fact]
    public async Task WithoutTheExpelPermissionTheGuildlockIsNotReached()
    {
        var t = new GuildTestWorld();
        var a = t.Online(162031, out _);
        var b = t.Online(162032, out var cb);
        var id = await t.Create(a, "LockPerm");
        t.Join(a, b, id); // position 19 "Newbie": mode 0
        t.Lock(true);
        cb.Clear();
        Assert.False(t.World.Guilds.Expel(b, id, a.AccountId, a.CharId, "out"));
        Assert.Empty(GuildTestWorld.Lines(cb));
    }

    [Fact]
    public async Task TheCreatePacketIsRefusedButTheCommandPathIsNot()
    {
        var t = new GuildTestWorld();
        var a = t.Online(162041, out var ca);
        t.Lock(true);
        var bytes = new CzReqMakeGuild { Gid = (uint)a.CharId, GuildName = Encoding.Latin1.GetBytes("LockMake") }.Encode();
        Assert.True(t.World.Guilds.HandlePacket(a, CzReqMakeGuild.PacketId, bytes));
        Assert.Equal([t.Msg(228)], GuildTestWorld.Lines(ca));
        Assert.Empty(ca.Of<ZcResultMakeGuild>());
        // ACMD_FUNC(guild) calls guild_create directly: no guildlock step
        await t.Create(a, "LockMake");
    }

    [Fact]
    public async Task TheAllianceRequestsCheckTheMasterFirstThenTheGuildlock()
    {
        var t = new GuildTestWorld();
        var a = t.Online(162051, out var ca);
        var b = t.Online(162052, out var cb);
        var c = t.Online(162053, out var cc);
        var id = await t.Create(a, "LockAllyA");
        await t.Create(c, "LockAllyC");
        t.Join(a, b, id);
        t.Lock(true);
        var ally = new CzReqAllyGuild { Aid = (uint)c.AccountId, InviterAid = (uint)a.AccountId, InviterCid = (uint)a.CharId }.Encode();
        var del = new CzReqDeleteRelatedGuild { GuildId = (uint)(c.Character.GuildId ?? 0), Relation = 0 }.Encode();
        var hostile = new CzReqHostileGuild { Aid = (uint)c.AccountId }.Encode();

        // not the guild master: nothing at all
        cb.Clear();
        Assert.True(t.World.Guilds.HandlePacket(b, CzReqAllyGuild.PacketId, ally));
        Assert.True(t.World.Guilds.HandlePacket(b, CzReqDeleteRelatedGuild.PacketId, del));
        Assert.True(t.World.Guilds.HandlePacket(b, CzReqHostileGuild.PacketId, hostile));
        Assert.Empty(cb.Sent);

        ca.Clear();
        cc.Clear();
        Assert.True(t.World.Guilds.HandlePacket(a, CzReqAllyGuild.PacketId, ally));
        Assert.True(t.World.Guilds.HandlePacket(a, CzReqHostileGuild.PacketId, hostile));
        Assert.True(t.World.Guilds.HandlePacket(a, CzReqDeleteRelatedGuild.PacketId, del));
        Assert.Equal([t.Msg(228), t.Msg(228), t.Msg(228)], GuildTestWorld.Lines(ca));
        Assert.Empty(cc.Of<ZcReqAllyGuild>());
        Assert.Empty(ca.Of<ZcAckReqHostileGuild>());
        Assert.False(t.World.Guilds.CheckAlliance(id, c.Character.GuildId ?? 0, 1));

        t.Lock(false);
        ca.Clear();
        Assert.True(t.World.Guilds.HandlePacket(a, CzReqAllyGuild.PacketId, ally));
        Assert.Single(cc.Of<ZcReqAllyGuild>());
        Assert.True(t.World.Guilds.HandlePacket(a, CzReqHostileGuild.PacketId, hostile));
        Assert.True(t.World.Guilds.CheckAlliance(id, c.Character.GuildId ?? 0, 1));
        // guild_delalliance on a guildlock map: the opposition stays
        t.Lock(true);
        Assert.True(t.World.Guilds.HandlePacket(a, CzReqDeleteRelatedGuild.PacketId,
            new CzReqDeleteRelatedGuild { GuildId = (uint)(c.Character.GuildId ?? 0), Relation = 1 }.Encode()));
        Assert.True(t.World.Guilds.CheckAlliance(id, c.Character.GuildId ?? 0, 1));
        t.Lock(false);
        Assert.True(t.World.Guilds.HandlePacket(a, CzReqDeleteRelatedGuild.PacketId,
            new CzReqDeleteRelatedGuild { GuildId = (uint)(c.Character.GuildId ?? 0), Relation = 1 }.Encode()));
        Assert.False(t.World.Guilds.CheckAlliance(id, c.Character.GuildId ?? 0, 1));
    }
}
