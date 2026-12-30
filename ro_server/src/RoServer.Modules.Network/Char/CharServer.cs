// Char server: character list, create, delete, select
// (upstream/rathena/src/char/char_clif.cpp chclif_parse_reqtoconnect,
// chclif_mmo_char_send, chclif_parse_createnewchar, chclif_parse_char_delete2_*,
// chclif_parse_charselect; packet order recorded in
// ro_server/tests/golden/rathena-login-tester.jsonl).
using System.Buffers.Binary;
using System.Data.Common;
using System.Text;
using RoServer.Bootstrap;
using RoServer.Modules.Network;
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Modules.Network.Char;

public sealed class CharServer(ServerConfig config, ICharStore chars, AuthRegistry auth, GameWorld world)
{
    private readonly GameData data = world.Data;

    // MAX_CHARS (upstream/rathena/src/common/mmo.hpp:66-73), a setting here; no VIP or billing slots, so MIN_CHARS is the same.
    private byte MaxChars => (byte)config.MaxCharacters;

    private CharConf Conf => data.Char;

    // char_del_delay
    private TimeSpan DeleteDelay => TimeSpan.FromSeconds(Conf.DeleteDelaySeconds);

    private sealed class Session
    {
        public LoginTicket? Ticket;
        public List<CharacterRow> Chars = [];
    }

    public async Task HandleAsync(PacketConnection conn)
    {
        var s = new Session();
        await conn.RunAsync(async bytes =>
        {
            var id = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
            if (s.Ticket is null && id != ChEnter.PacketId && id != Ping.PacketId)
            {
                conn.Close();
                return;
            }
            switch (id)
            {
                case ChEnter.PacketId: await OnEnter(conn, s, ChEnter.Decode(bytes)); break;
                case ChCharlistReq.PacketId: SendPage(conn, s); break;
                case ChSelectChar.PacketId: await OnSelect(conn, s, ChSelectChar.Decode(bytes)); break;
                case ChMakeChar.PacketId: await OnMake(conn, s, ChMakeChar.Decode(bytes)); break;
                case ChDeleteChar3Reserved.PacketId: await OnDeleteReserve(conn, s, ChDeleteChar3Reserved.Decode(bytes)); break;
                case ChDeleteChar3.PacketId: await OnDelete(conn, s, ChDeleteChar3.Decode(bytes)); break;
                case ChDeleteChar3Cancel.PacketId: await OnDeleteCancel(conn, s, ChDeleteChar3Cancel.Decode(bytes)); break;
                case Ping.PacketId: break; // CH_PING keepalive
                default:
                    Console.Error.WriteLine($"char conn {conn.Id}: unhandled 0x{id:x4}");
                    break;
            }
        });
    }

    private async Task OnEnter(PacketConnection conn, Session s, ChEnter p)
    {
        var ticket = auth.TakeLogin((int)p.Aid, p.LoginId1, p.LoginId2, p.Sex);
        if (ticket is null)
        {
            conn.Send(new HcRefuseEnter { Error = 0 });
            conn.Close();
            return;
        }
        s.Ticket = ticket;
        conn.SendRaw(new HcAccountId { Aid = p.Aid }.Encode()); // char_clif.cpp:850-853, no packet id
        s.Chars = await chars.ListAsync(ticket.AccountId);
        conn.Send(new HcAcceptEnter2 { Normal = MaxChars, Premium = 0, Billing = 0, Producible = MaxChars, Total = MaxChars, Extension = new byte[20] });
        conn.Send(new HcAcceptEnter
        {
            Total = MaxChars, PremiumStart = MaxChars, PremiumEnd = MaxChars, Extension = new byte[20],
            Characters = s.Chars.Select(Info).ToList(),
        });
        conn.Send(new HcCharlistNotify { Total = (uint)Math.Max(MaxChars / 3, 1) });
        conn.Send(new HcBlockCharacter());
        // Pincode disabled: state 0 (chclif_pincode_sendstate PINCODE_OK).
        conn.Send(new HcSecondPasswdLogin { Seed = (uint)Random.Shared.Next(0xFFFF), Aid = p.Aid, Result = 0 });
    }

    // chclif_mmo_send099d: every request gets the whole list; a page of exactly 3 is
    // followed by an empty one so the client finishes.
    private void SendPage(PacketConnection conn, Session s)
    {
        var page = new HcAckCharinfoPerPage { Characters = s.Chars.Select(Info).ToList() };
        conn.Send(page);
        if (page.Characters.Count == 3) conn.Send(new HcAckCharinfoPerPage());
    }

    private async Task OnSelect(PacketConnection conn, Session s, ChSelectChar p)
    {
        var ch = s.Chars.FirstOrDefault(c => c.CharNum == p.Slot);
        if (ch is null || ch.DeleteDate is not null)
        {
            conn.Send(new HcRefuseEnter { Error = 0 }); // HC_REFUSE_SELECTCHAR shares 0x006c
            return;
        }
        await chars.SetLastLoginAsync(ch.CharId); // char_set_char_online before the data is loaded (char_clif.cpp:955-956)
        var fresh = await chars.GetAsync(ch.CharId) ?? ch;
        auth.IssueMap(s.Ticket!, fresh.CharId);
        conn.Send(new HcNotifyZonesvr
        {
            Cid = (uint)fresh.CharId,
            Mapname = Encoding.ASCII.GetBytes(world.ClientMapName(fresh.LastMap, fresh.SaveMap) + ".gat"),
            Ip = config.PublicIp,
            Port = (ushort)config.MapPort,
            Domain = [],
        });
        Console.WriteLine($"char: aid {s.Ticket!.AccountId} selected {fresh.Name} ({fresh.CharId})");
    }

    // Refusal codes for HC_REFUSE_MAKECHAR (chclif_createnewchar_refuse, char_clif.cpp:1208-1232):
    // 0x00 name taken, 0x01 underaged, 0x03 no slot, 0xFF creation denied.
    private async Task OnMake(PacketConnection conn, Session s, ChMakeChar p)
    {
        var name = Encoding.Latin1.GetString(p.CharName).TrimEnd('\0').Trim();
        byte? refuse = null;
        // char_check_char_name (char.cpp:1334-1390): -2 -> 0xFF "char creation denied", -1 -> 0x00 "name exists"
        // (chclif_createnewchar_refuse, char_clif.cpp:1208-1232). The name is the client's bytes (Latin-1 here);
        // remove_control_chars uses iscntrl((unsigned char)c) in the C locale (strlib.cpp:14-26, cbasetypes.hpp:318),
        // so only 0x00-0x1F and 0x7F are control characters: the bytes of a UTF-8 or Big5 name are allowed.
        if (name.Length < Conf.NameMinLength || name.Length > 23 || name.Any(c => c < 0x20 || c == 0x7F) || name[0] == '#') refuse = 0xFF;
        else if (string.Equals(name, "Server", StringComparison.OrdinalIgnoreCase)) refuse = 0; // wisp_server_name
        else if (await chars.NameTakenAsync(name)) refuse = 0;
        else if (p.Slot >= MaxChars || s.Chars.Any(c => c.CharNum == p.Slot) || s.Chars.Count >= MaxChars) refuse = 3;
        else if (p.Job != 0 && p.Job != 4218) refuse = 3; // JOB_NOVICE or JOB_SUMMONER (allowed_job_flag 3)
        else if (p.Sex > 1) refuse = 3;
        if (refuse is { } r)
        {
            conn.Send(new HcRefuseMakechar { Error = r });
            return;
        }
        var doram = p.Job == 4218;
        // start_point, start_items, start_zeny, start_status_points (Core/Data/CharConf.cs); all stats 1, HP/SP from char_make_new_char (char.cpp:1504-1509).
        var points = doram ? Conf.StartPointsDoram : Conf.StartPoints;
        var (map, x, y) = points[Random.Shared.Next(points.Count)];
        var ch = new CharacterRow
        {
            AccountId = s.Ticket!.AccountId, CharNum = p.Slot, Name = name, Class = (short)p.Job,
            StatusPoint = Conf.StartStatusPoints, Zeny = Conf.StartZeny, MaxHp = 40 * 101 / 100, Hp = 40 * 101 / 100, MaxSp = 11 * 101 / 100, Sp = 11 * 101 / 100,
            Hair = (short)p.HairStyle, HairColor = (short)p.HairColor, Body = (short)p.Job,
            LastMap = map, LastX = x, LastY = y, SaveMap = map, SaveX = x, SaveY = y, Sex = p.Sex == 0 ? "F" : "M",
        };
        var items = (doram ? Conf.StartItemsDoram : Conf.StartItems).Select(i => new StartItem(i.NameId, i.Amount, i.EquipPos));
        try { ch.CharId = await chars.CreateAsync(ch, items); }
        catch (DbException e)
        {
            // Without an answer the client only sees the line go down. The name may have been taken since we looked.
            Console.Error.WriteLine($"char: aid {s.Ticket.AccountId} could not create {name}: {e.Message}");
            conn.Send(new HcRefuseMakechar { Error = (byte)(await chars.NameTakenAsync(name) ? 0 : 0xFF) });
            return;
        }
        s.Chars.Add(ch);
        conn.Send(new HcAcceptMakechar { Character = ToInfo(ch, Now) });
        Console.WriteLine($"char: aid {s.Ticket.AccountId} created {name} ({ch.CharId}) in slot {p.Slot}");
    }

    // chclif_parse_char_delete2_req / _accept / _cancel and their result codes
    // (upstream/rathena/src/char/char_clif.cpp:515-600).
    private async Task OnDeleteReserve(PacketConnection conn, Session s, ChDeleteChar3Reserved p)
    {
        var ch = s.Chars.FirstOrDefault(c => c.CharId == p.Cid);
        if (ch is null) { conn.Send(new HcDeleteChar3Reserved { Cid = p.Cid, Result = 3 }); return; }
        if (ch.DeleteDate is not null) { conn.Send(new HcDeleteChar3Reserved { Cid = p.Cid, Result = 0 }); return; }
        ch.DeleteDate = Now + DeleteDelay;
        await chars.SetDeleteDateAsync(ch.CharId, ch.DeleteDate);
        conn.Send(new HcDeleteChar3Reserved { Cid = p.Cid, Result = 1, Date = (uint)DeleteDelay.TotalSeconds });
    }

    private async Task OnDelete(PacketConnection conn, Session s, ChDeleteChar3 p)
    {
        var ch = s.Chars.FirstOrDefault(c => c.CharId == p.Cid);
        if (ch is null || ch.DeleteDate is null) { conn.Send(new HcDeleteChar3 { Cid = p.Cid, Result = 3 }); return; }
        if (ch.DeleteDate > Now) { conn.Send(new HcDeleteChar3 { Cid = p.Cid, Result = 4 }); return; }
        await chars.DeleteAsync(ch.CharId);
        s.Chars.Remove(ch);
        conn.Send(new HcDeleteChar3 { Cid = p.Cid, Result = 1 });
    }

    private async Task OnDeleteCancel(PacketConnection conn, Session s, ChDeleteChar3Cancel p)
    {
        var ch = s.Chars.FirstOrDefault(c => c.CharId == p.Cid);
        if (ch is null || ch.DeleteDate is null) { conn.Send(new HcDeleteChar3Cancel { Cid = p.Cid, Result = 2 }); return; }
        ch.DeleteDate = null;
        await chars.SetDeleteDateAsync(ch.CharId, null);
        conn.Send(new HcDeleteChar3Cancel { Cid = p.Cid, Result = 1 });
    }

    /// <summary>time(nullptr) of the char server (AuthRegistry's wall clock, the world's).</summary>
    private DateTime Now => auth.Clock.GetUtcNow().UtcDateTime;

    /// <summary>char_mmo_char_tobuf (upstream/rathena/src/char/char.cpp:1774-1870) at PACKETVER 20260219; <paramref name="utcNow"/> is time(nullptr).</summary>
    private CharacterInfo Info(CharacterRow p) => ToInfo(p, Now, world.ClientMapName(p.LastMap, p.SaveMap));

    public static CharacterInfo ToInfo(CharacterRow p, DateTime utcNow, string? map = null) => new()
    {
        Gid = (uint)p.CharId,
        Exp = p.BaseExp,
        Money = p.Zeny,
        Jobexp = p.JobExp,
        Joblevel = p.JobLevel,
        Effectstate = p.Option,
        Virtue = p.Karma,
        Honor = p.Manner,
        Jobpoint = (short)Math.Min(p.StatusPoint, short.MaxValue),
        Hp = p.Hp,
        Maxhp = p.MaxHp,
        Sp = Math.Min(p.Sp, short.MaxValue),
        Maxsp = Math.Min(p.MaxSp, short.MaxValue),
        Speed = 150, // DEFAULT_WALK_SPEED
        Job = p.Class,
        Head = p.Hair,
        Body = p.Body,
        Weapon = (p.Option & 0x0FF80020) != 0 ? (short)0 : p.Weapon,
        Level = p.BaseLevel,
        Sppoint = (short)Math.Min(p.SkillPoint, short.MaxValue),
        Accessory = p.HeadBottom,
        Shield = p.Shield,
        Accessory2 = p.HeadTop,
        Accessory3 = p.HeadMid,
        Headpalette = p.HairColor,
        Bodypalette = p.ClothesColor,
        Name = Encoding.Latin1.GetBytes(p.Name),
        Str = (byte)Math.Min(p.Str, (short)255),
        Agi = (byte)Math.Min(p.Agi, (short)255),
        Vit = (byte)Math.Min(p.Vit, (short)255),
        Int = (byte)Math.Min(p.Int, (short)255),
        Dex = (byte)Math.Min(p.Dex, (short)255),
        Luk = (byte)Math.Min(p.Luk, (short)255),
        CharNum = (byte)p.CharNum,
        HairColor = (byte)Math.Min(p.HairColor, (short)255),
        IsChangedCharName = (short)(p.Rename > 0 ? 0 : 1),
        MapName = Encoding.ASCII.GetBytes((map ?? p.LastMap) + ".gat"),
        DelRevDate = p.DeleteDate is { } d ? (int)Math.Max(0, (d - utcNow).TotalSeconds) : 0,
        RobePalette = p.Robe,
        ChrSlotChangeCnt = 0,
        ChrNameChangeCnt = p.Rename > 0 ? 1 : 0,
        Sex = (byte)(p.Sex == "F" ? 0 : 1),
    };
}
