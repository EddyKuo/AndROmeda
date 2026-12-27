// M1 acceptance (docs/2-dev/22-server/227-csharp-server-prd.md §7 M1) over real sockets.
using System.Buffers.Binary;
using System.Text;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class M1Tests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    [Fact] // M1-1
    public async Task LoginAcceptsTheRightPasswordAndRefusesOthers()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var a = new TestClient(f);
        Assert.Equal(1u, await a.LoginAsync(user, "wrong"));
        await using var b = new TestClient(f);
        Assert.Equal(0u, await b.LoginAsync("nobody_" + user, "secret"));
        await using var c = new TestClient(f);
        Assert.Null(await c.LoginAsync(user, "secret"));
        var server = Assert.Single(c.Accept!.CharServers);
        Assert.Equal(f.Config.CharPort, server.Port);
    }

    [Fact] // M1-2
    public async Task CreateSelectAndKeepACharacter()
    {
        var user = await f.NewEmptyAccountAsync();
        await using (var c = new TestClient(f))
        {
            Assert.Null(await c.LoginAsync(user, "secret"));
            await c.EnterCharAsync();
            Assert.Empty(c.CharList!.Characters);
            var name = "N" + user[1..9];
            await c.Char!.SendAsync(new ChMakeChar { CharName = TestClient.Str(name), Slot = 2, HairColor = 3, HairStyle = 4, Job = 0, Sex = 0 });
            var made = HcAcceptMakechar.Decode(await c.Char.ExpectAsync(HcAcceptMakechar.PacketId)).Character;
            Assert.Equal(name, Encoding.Latin1.GetString(made.Name).TrimEnd('\0'));
            Assert.Equal((byte)2, made.CharNum);
            Assert.Equal("iz_int.gat", Encoding.ASCII.GetString(made.MapName).TrimEnd('\0'));
            // Same name again is refused with 0 (name taken).
            await c.Char.SendAsync(new ChMakeChar { CharName = TestClient.Str(name), Slot = 3, HairColor = 0, HairStyle = 1, Job = 0, Sex = 1 });
            Assert.Equal((byte)0, HcRefuseMakechar.Decode(await c.Char.ExpectAsync(HcRefuseMakechar.PacketId)).Error);
        }
        await using (var again = new TestClient(f))
        {
            var accept = await again.EnterMapAsync(user, slot: 2);
            Assert.Equal((18, 26), (accept.PosDir.X, accept.PosDir.Y)); // iz_int start point
            var inv = again.Map!.Received.Where(p => Id(p) == ZcInventoryItemlistEquip.PacketId).Select(p => ZcInventoryItemlistEquip.Decode(p)).Single();
            Assert.Contains(inv.Items, i => i.Itid == 1201 && i.WearState == 2); // knife in the right hand
            Assert.Equal([1201u, 2301u], inv.Items.Select(i => (uint)i.Itid).Order());
            Assert.DoesNotContain(again.Map.Received.Where(p => Id(p) == ZcInventoryItemlistNormal.PacketId)
                .SelectMany(p => ZcInventoryItemlistNormal.Decode(p).Items), i => i.Itid == 23484); // not a twRO item
        }
    }

    [Fact] // MaxCharacters: the slots the client is told, the last one it may fill, and a list longer than its page of 15
    public async Task TheNumberOfCharacterSlotsIsASetting()
    {
        var before = f.Config.MaxCharacters;
        f.Config.MaxCharacters = 17;
        try
        {
            var user = await f.NewEmptyAccountAsync();
            await using (var c = new TestClient(f))
            {
                Assert.Null(await c.LoginAsync(user, "secret"));
                await c.EnterCharAsync();
                Assert.Equal((byte)17, c.CharList!.Total);
                for (byte slot = 0; slot < 17; slot++)
                {
                    await c.Char!.SendAsync(new ChMakeChar { CharName = TestClient.Str($"S{slot:d2}{user[1..8]}"), Slot = slot, HairStyle = 1, Job = 0, Sex = 0 });
                    Assert.Equal(slot, HcAcceptMakechar.Decode(await c.Char.ExpectAsync(HcAcceptMakechar.PacketId)).Character.CharNum);
                }
                await c.Char!.SendAsync(new ChMakeChar { CharName = TestClient.Str("S17" + user[1..8]), Slot = 17, HairStyle = 1, Job = 0, Sex = 0 });
                Assert.Equal((byte)3, HcRefuseMakechar.Decode(await c.Char.ExpectAsync(HcRefuseMakechar.PacketId)).Error);
            }
            f.Config.MaxCharacters = 15; // lowered again: the characters past it are still there and can be played
            await using var again = new TestClient(f);
            await again.EnterMapAsync(user, slot: 16);
            Assert.Equal(17, again.CharList!.Characters.Count);
        }
        finally { f.Config.MaxCharacters = before; }
    }

    // Core/Data/CharConf.cs (conf/char_athena.conf and its import)
    [Fact]
    public async Task WhatANewCharacterStartsWithIsASetting()
    {
        var data = f.Server.World.Data;
        var before = data.Char;
        data.Char = new RoServer.Core.Data.CharConf
        {
            StartPoints = [new("prontera", 150, 150)], StartItems = [new(501, 7, 0)], StartZeny = 1234, StartStatusPoints = 60,
            NameMinLength = 6, DeleteDelaySeconds = 0,
        };
        try
        {
            var user = await f.NewEmptyAccountAsync();
            await using var c = new TestClient(f);
            Assert.Null(await c.LoginAsync(user, "secret"));
            await c.EnterCharAsync();
            await c.Char!.SendAsync(new ChMakeChar { CharName = TestClient.Str("Abcd5"), Slot = 0, HairStyle = 1, Job = 0, Sex = 0 });
            Assert.Equal((byte)0xFF, HcRefuseMakechar.Decode(await c.Char.ExpectAsync(HcRefuseMakechar.PacketId)).Error);
            await c.Char.SendAsync(new ChMakeChar { CharName = TestClient.Str("Set" + user[1..8]), Slot = 0, HairStyle = 1, Job = 0, Sex = 0 });
            var made = HcAcceptMakechar.Decode(await c.Char.ExpectAsync(HcAcceptMakechar.PacketId)).Character;
            Assert.Equal((1234, (short)60), (made.Money, made.Jobpoint));
            var row = (await f.Server.Chars.GetAsync((int)made.Gid))!;
            Assert.Equal(("prontera", (short)150, (short)150), (row.LastMap, row.LastX, row.LastY));
            await using (var db = await f.Db.OpenAsync())
                Assert.Equal((501, 7), await Dapper.SqlMapper.QuerySingleAsync<(int, int)>(db, "SELECT nameid, amount FROM item WHERE char_id = @id", new { id = (int)made.Gid }));
            // no waiting time: it can be deleted at once
            await c.Char.SendAsync(new ChDeleteChar3Reserved { Cid = made.Gid });
            Assert.Equal(0u, HcDeleteChar3Reserved.Decode(await c.Char.ExpectAsync(HcDeleteChar3Reserved.PacketId)).Date);
            await c.Char.SendAsync(new ChDeleteChar3 { Cid = made.Gid });
            Assert.Equal(1u, (uint)HcDeleteChar3.Decode(await c.Char.ExpectAsync(HcDeleteChar3.PacketId)).Result);
        }
        finally { data.Char = before; }
    }

    // Characters inserted with an id of their own left the counter behind, and the next one that a player made broke
    // the connection (2026-12-25, user report).
    [Fact]
    public async Task AnIdThatIsTakenAndADatabaseErrorDoNotBreakTheConnection()
    {
        var user = await f.NewEmptyAccountAsync();
        await using var c = new TestClient(f);
        Assert.Null(await c.LoginAsync(user, "secret"));
        await c.EnterCharAsync();
        var other = (await f.Server.Accounts.FindAsync(await f.NewEmptyAccountAsync()))!.AccountId;
        await using (var db = await f.Db.OpenAsync())
        {
            // three rows that the counter knows nothing of
            await Dapper.SqlMapper.ExecuteAsync(db, """
                INSERT INTO "char" (char_id, account_id, char_num, name, last_map, last_x, last_y, save_map, save_x, save_y, sex)
                SELECT (SELECT last_value FROM char_char_id_seq) + n, @other, n, @name || n, 'prontera', 1, 1, 'prontera', 1, 1, 'F' FROM generate_series(1, 3) n
                """, new { other, name = "K" + user[1..8] });
        }
        await c.Char!.SendAsync(new ChMakeChar { CharName = TestClient.Str("Id" + user[1..8]), Slot = 0, HairStyle = 3, HairColor = 6, Job = 0, Sex = 0 });
        var made = HcAcceptMakechar.Decode(await c.Char.ExpectAsync(HcAcceptMakechar.PacketId)).Character;
        Assert.Equal("Id" + user[1..8], (await f.Server.Chars.GetAsync((int)made.Gid))!.Name);

        // slot 1 is taken behind this session's back: refused, and the line stays
        var aid = (await f.Server.Accounts.FindAsync(user))!.AccountId;
        await f.Server.Chars.CreateAsync(new CharacterRow
        {
            AccountId = aid, CharNum = 1, Name = "S" + user[1..8], MaxHp = 40, Hp = 40, MaxSp = 11, Sp = 11, Hair = 1,
            LastMap = "prontera", LastX = 1, LastY = 1, SaveMap = "prontera", SaveX = 1, SaveY = 1, Sex = "F",
        }, []);
        await c.Char.SendAsync(new ChMakeChar { CharName = TestClient.Str("Sl" + user[1..8]), Slot = 1, HairStyle = 1, Job = 0, Sex = 0 });
        Assert.Equal((byte)0xFF, HcRefuseMakechar.Decode(await c.Char.ExpectAsync(HcRefuseMakechar.PacketId)).Error);
        await c.Char.SendAsync(new ChMakeChar { CharName = TestClient.Str("Sl" + user[1..8]), Slot = 2, HairStyle = 1, Job = 0, Sex = 0 });
        await c.Char.ExpectAsync(HcAcceptMakechar.PacketId);
    }

    // char_check_char_name (char.cpp:1334-1390) + chclif_createnewchar_refuse (char_clif.cpp:1208-1232): a name in
    // UTF-8 (bytes 0x80-0xBF are not control characters for iscntrl in the C locale) is accepted; a control
    // character or a leading '#' is refused with 0xFF. ro_server used to refuse every Chinese name with 1, which the
    // client shows as "underaged" (2026-12-19, user report).
    [Fact]
    public async Task ACharacterNameInUtf8IsAcceptedAndBadNamesAreDenied()
    {
        var user = await f.NewEmptyAccountAsync();
        await using var c = new TestClient(f);
        Assert.Null(await c.LoginAsync(user, "secret"));
        await c.EnterCharAsync();
        var bytes = Encoding.UTF8.GetBytes("無敵" + user[1..4]);
        await c.Char!.SendAsync(new ChMakeChar { CharName = bytes, Slot = 0, HairColor = 1, HairStyle = 2, Job = 0, Sex = 1 });
        var made = HcAcceptMakechar.Decode(await c.Char.ExpectAsync(HcAcceptMakechar.PacketId)).Character;
        Assert.Equal(bytes, made.Name.TakeWhile(b => b != 0).ToArray());
        foreach (var bad in new[] { "Ab\u0001cd", "#chan" + user[1..5] })
        {
            await c.Char.SendAsync(new ChMakeChar { CharName = TestClient.Str(bad), Slot = 1, HairColor = 1, HairStyle = 2, Job = 0, Sex = 1 });
            Assert.Equal((byte)0xFF, HcRefuseMakechar.Decode(await c.Char.ExpectAsync(HcRefuseMakechar.PacketId)).Error);
        }
    }

    [Fact] // M1-2: delete needs the reservation and the delay
    public async Task DeletingIsReservedFirst()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        Assert.Null(await c.LoginAsync(user, "secret"));
        await c.EnterCharAsync();
        var cid = Assert.Single(c.CharList!.Characters).Gid;
        await c.Char!.SendAsync(new ChDeleteChar3 { Cid = cid, Birthdate = new byte[6] });
        Assert.Equal(3, HcDeleteChar3.Decode(await c.Char.ExpectAsync(HcDeleteChar3.PacketId)).Result);
        await c.Char.SendAsync(new ChDeleteChar3Reserved { Cid = cid });
        var reserved = HcDeleteChar3Reserved.Decode(await c.Char.ExpectAsync(HcDeleteChar3Reserved.PacketId));
        Assert.Equal(1, reserved.Result);
        await c.Char.SendAsync(new ChDeleteChar3 { Cid = cid, Birthdate = new byte[6] });
        Assert.Equal(4, HcDeleteChar3.Decode(await c.Char.ExpectAsync(HcDeleteChar3.PacketId)).Result); // not yet
        await c.Char.SendAsync(new ChDeleteChar3Cancel { Cid = cid });
        Assert.Equal(1, HcDeleteChar3Cancel.Decode(await c.Char.ExpectAsync(HcDeleteChar3Cancel.PacketId)).Result);
    }

    [Fact] // M1-3: the entry sequence has what the client needs, in order
    public async Task EntrySequenceStartsWithAidAndEndsOnTheMap()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.ExpectAsync(ZcConfigNotify.PacketId); // last packet of the sequence
        var ids = c.Map.Received.Select(Id).ToList();
        Assert.Equal(ZcAid.PacketId, ids[0]);
        Assert.True(ids.IndexOf(ZcAcceptEnter.PacketId) < ids.IndexOf(ZcNpcackMapmove.PacketId));
        Assert.True(ids.IndexOf(ZcInventoryStart.PacketId) < ids.IndexOf(ZcInventoryEnd.PacketId));
        Assert.Contains(ZcStatus.PacketId, ids);
        Assert.Equal(2, ids.Count(i => i == ZcShortcutKeyList.PacketId));
        // Time sync answers with ZC_NOTIFY_TIME.
        await c.Map.SendAsync(new CzRequestTime2 { ClientTime = 1 });
        await c.Map.ExpectAsync(ZcNotifyTime.PacketId);
    }

    [Fact] // M1-4, M1-5
    public async Task TwoPlayersSeeWalkingAndHearChatAndWhispers()
    {
        var ua = await f.NewAccountWithCharAsync("prontera", 150, 180);
        var ub = await f.NewAccountWithCharAsync("prontera", 152, 180);
        await using var a = new TestClient(f);
        await a.EnterMapAsync(ua);
        await using var b = new TestClient(f);
        await b.EnterMapAsync(ub);
        // A sees B arrive.
        var spawn = ZcNotifyNewentry.Decode(await a.Map!.ExpectAsync(ZcNotifyNewentry.PacketId));
        Assert.Equal(b.Aid, spawn.Aid);

        await a.Map.SendAsync(new CzRequestMove2 { Dest = new Pos(160, 180, 0) });
        var move = ZcNotifyPlayermove.Decode(await a.Map.ExpectAsync(ZcNotifyPlayermove.PacketId));
        Assert.Equal((150, 180, 160, 180), (move.MoveData.X0, move.MoveData.Y0, move.MoveData.X1, move.MoveData.Y1));
        var seen = ZcNotifyMoveentry.Decode(await b.Map!.ExpectAsync(ZcNotifyMoveentry.PacketId));
        Assert.Equal((a.Aid, (ushort)160, (ushort)180), (seen.Aid, seen.MoveData.X1, seen.MoveData.Y1));

        await a.SayAsync("hello");
        var heard = ZcNotifyChat.Decode(await b.Map.ExpectAsync(ZcNotifyChat.PacketId));
        Assert.Equal($"{a.Name} : hello", Encoding.Latin1.GetString(heard.Message).TrimEnd('\0'));
        var echo = ZcNotifyPlayerchat.Decode(await a.Map.ExpectAsync(ZcNotifyPlayerchat.PacketId));
        Assert.Equal($"{a.Name} : hello", Encoding.Latin1.GetString(echo.Message).TrimEnd('\0'));

        await a.Map.SendAsync(new CzWhisper { Receiver = TestClient.Str(b.Name!), Message = TestClient.Str("psst") });
        var w = ZcWhisper.Decode(await b.Map.ExpectAsync(ZcWhisper.PacketId));
        Assert.Equal((a.Name, "psst"), (Encoding.Latin1.GetString(w.Sender).TrimEnd('\0'), Encoding.Latin1.GetString(w.Message).TrimEnd('\0')));
        Assert.Equal(0, ZcAckWhisper.Decode(await a.Map.ExpectAsync(ZcAckWhisper.PacketId)).Result);
        await a.Map.SendAsync(new CzWhisper { Receiver = TestClient.Str("NoSuchPlayer"), Message = TestClient.Str("x") });
        Assert.Equal(1, ZcAckWhisper.Decode(await a.Map.ExpectAsync(ZcAckWhisper.PacketId)).Result);
    }

    [Fact] // M1-6, M1-7: GM warp moves the player and the position is saved
    public async Task GmWarpChangesMapAndPositionIsSaved()
    {
        var user = await f.NewAccountWithCharAsync(group: 99);
        await using (var c = new TestClient(f))
        {
            await c.EnterMapAsync(user);
            await c.SayAsync("@warp izlude 128 114");
            var mv = ZcNpcackMapmove.Decode(await c.Map!.ExpectAsync(ZcNpcackMapmove.PacketId));
            Assert.Equal(("izlude.gat", (ushort)128, (ushort)114), (Encoding.ASCII.GetString(mv.MapName).TrimEnd('\0'), mv.X, mv.Y));
            await c.Map.SendAsync(new CzNotifyActorinit());
            await c.Map.ExpectAsync(ZcMappropertyR2.PacketId);
            await c.Map.SendAsync(new CzReqDisconnect { Type = 0 });
            await c.Map.ExpectAsync(ZcAckReqDisconnect.PacketId);
        }
        await TestWait.Until(() => !f.Server.World.Online.Any(p => p.Character.Name == "C" + user[1..]));
        await using var again = new TestClient(f);
        var accept = await again.EnterMapAsync(user);
        Assert.Equal((128, 114), (accept.PosDir.X, accept.PosDir.Y));
        var mm = ZcNpcackMapmove.Decode(again.Map!.Received.First(p => Id(p) == ZcNpcackMapmove.PacketId));
        Assert.Equal("izlude.gat", Encoding.ASCII.GetString(mm.MapName).TrimEnd('\0'));
    }

    [Fact] // M1-7: players without GM rights just say the text
    public async Task NonGmCommandIsPlainChat()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.SayAsync("@warp izlude");
        var echo = ZcNotifyPlayerchat.Decode(await c.Map!.ExpectAsync(ZcNotifyPlayerchat.PacketId));
        Assert.EndsWith("@warp izlude", Encoding.Latin1.GetString(echo.Message).TrimEnd('\0'));
        Assert.DoesNotContain(c.Map.Received, p => Id(p) == ZcNpcackMapmove.PacketId && c.Map.Received.Count(q => Id(q) == ZcNpcackMapmove.PacketId) > 1);
    }

    [Fact] // back to character select and in again without logging in
    public async Task RestartGoesBackToCharacterSelect()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.SendAsync(new CzRestart { Type = 1 });
        Assert.Equal((byte)1, ZcRestartAck.Decode(await c.Map.ExpectAsync(ZcRestartAck.PacketId)).Type);
        await TestWait.Until(() => f.Server.World.OnlineByAccount((int)c.Aid) is null);
        await c.EnterCharAsync();
        Assert.Single(c.CharList!.Characters);
    }

    [Fact] // a second login on the same account drops the first
    public async Task DoubleLoginKicksTheFirstSession()
    {
        var user = await f.NewAccountWithCharAsync();
        await using var first = new TestClient(f);
        await first.EnterMapAsync(user);
        await using var second = new TestClient(f);
        await second.EnterMapAsync(user);
        Assert.Equal(2, ScNotifyBan.Decode(await first.Map!.ExpectAsync(ScNotifyBan.PacketId)).ErrorCode);
    }
}
