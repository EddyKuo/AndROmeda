// The recording proxy against bytes recorded from rAthena
// (tests/golden/rathena-login-tester.jsonl: tester logs in, lists characters,
// selects one and enters prontera). PRD M0-5.
using System.Buffers.Binary;
using System.Text.Json.Nodes;
using RoServer.Protocol;
using RoServer.Proxy;
using RoServer.Tooling;

namespace RoServer.Proxy.Tests;

public sealed class ProxyTests
{
    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static readonly string Golden = Path.Combine(Root(), "tests", "golden", "rathena-login-tester.jsonl");
    private static readonly PacketLengths Lengths = PacketLengths.Load(Path.Combine(Root(), "..", "protocol", "packet_lengths_20260219.txt"));

    [Theory]
    [InlineData("rathena-login-tester.jsonl")]      // older hex-only format
    [InlineData("rathena-proxy-skilltest3.jsonl")]  // this proxy, ro_connect_test -> rAthena, 2026-12-11
    public void Golden_trace_matches_the_length_table_and_decodes(string file)
    {
        var entries = TraceCheck.Read(Path.Combine(Root(), "tests", "golden", file));
        var report = TraceCheck.Check(entries, Lengths);
        Assert.True(report.Ok, string.Join("\n", report.Problems));
        Assert.Equal(1, report.Raw);
        Assert.Equal(0, report.Unknown);
        Assert.Equal(entries.Count - 1, report.Packets);
        Assert.True(report.Decoded > 40, $"only {report.Decoded} packets decoded");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(7)]
    [InlineData(1400)]
    public void Framer_cuts_the_recorded_streams_back_into_the_same_packets(int chunk)
    {
        var entries = TraceCheck.Read(Golden);
        foreach (var stream in entries.GroupBy(e => (e.Conn, e.Server, e.Dir)))
        {
            var bytes = stream.SelectMany(e => e.Bytes).ToArray();
            var framer = new PacketFramer(Lengths, stream.Key.Server == "char" && stream.Key.Dir == "s2c" ? 4 : 0);
            var frames = new List<Frame>();
            for (var at = 0; at < bytes.Length; at += chunk)
                frames.AddRange(framer.Push(bytes.AsSpan(at, Math.Min(chunk, bytes.Length - at))));
            Assert.Equal(0, framer.Pending);
            Assert.Equal(stream.Select(e => (e.Kind, Convert.ToHexString(e.Bytes))),
                frames.Select(f => (f.Kind, Convert.ToHexString(f.Bytes))));
        }
    }

    [Fact]
    public void Char_stream_starts_with_the_bare_account_id()
    {
        var entries = TraceCheck.Read(Golden);
        var accept = AcAcceptLogin.Decode(entries.First(e => e.Id == AcAcceptLogin.PacketId).Bytes);
        var raw = entries.First(e => e.Kind == FrameKind.Raw);
        Assert.Equal(accept.Aid, BinaryPrimitives.ReadUInt32LittleEndian(raw.Bytes));
        var line = JsonNode.Parse(TraceFormat.Line(DateTimeOffset.UnixEpoch, 2, "char", "s2c", raw.Frame, Lengths))!;
        Assert.Equal("raw", (string?)line["kind"]);
        Assert.Equal(accept.Aid, (uint)line["fields"]!["aid"]!);
    }

    [Fact]
    public void Rewrites_the_char_server_address_in_AC_ACCEPT_LOGIN_and_nothing_else()
    {
        var original = TraceCheck.Read(Golden).First(e => e.Id == AcAcceptLogin.PacketId).Bytes;
        var packet = (byte[])original.Clone();
        Assert.True(new AddressRewriter("127.0.0.2", 7101, 7102).Rewrite(packet));
        var p = AcAcceptLogin.Decode(packet);
        Assert.All(p.CharServers, s => Assert.Equal(("127.0.0.2", (ushort)7101), (s.Ip, s.Port)));
        var changed = Enumerable.Range(0, packet.Length).Where(i => packet[i] != original[i]).ToList();
        Assert.All(changed, i => Assert.InRange((i - 64) % AcAcceptLoginSub.Size, 0, 5));
        Assert.Equal(original.Length, packet.Length);
    }

    [Fact]
    public void Rewrites_the_map_server_address_in_HC_NOTIFY_ZONESVR()
    {
        var original = TraceCheck.Read(Golden).First(e => e.Id == HcNotifyZonesvr.PacketId).Bytes;
        var packet = (byte[])original.Clone();
        Assert.True(new AddressRewriter("127.0.0.1", 7101, 7102).Rewrite(packet));
        var before = HcNotifyZonesvr.Decode(original);
        var after = HcNotifyZonesvr.Decode(packet);
        Assert.Equal(("127.0.0.1", (ushort)7102), (after.Ip, after.Port));
        Assert.Equal(before.Cid, after.Cid);
        Assert.Equal(before.Mapname, after.Mapname);
        Assert.Equal(original[28..], packet[28..]);
    }

    [Fact]
    public void Other_packets_pass_unchanged()
    {
        foreach (var e in TraceCheck.Read(Golden).Where(e => e.Kind == FrameKind.Packet && e.Id is not (AcAcceptLogin.PacketId or HcNotifyZonesvr.PacketId)))
        {
            var packet = (byte[])e.Bytes.Clone();
            Assert.False(new AddressRewriter("127.0.0.1", 1, 2).Rewrite(packet));
            Assert.Equal(e.Bytes, packet);
        }
    }

    [Fact]
    public void Line_has_name_direction_fields_and_time()
    {
        var login = TraceCheck.Read(Golden).First(e => e.Id == CaLogin.PacketId);
        var at = DateTimeOffset.FromUnixTimeMilliseconds(login.T);
        var line = JsonNode.Parse(TraceFormat.Line(at, login.Conn, login.Server, login.Dir, login.Frame, Lengths))!;
        Assert.Equal("CA_LOGIN", (string?)line["name"]);
        Assert.Equal("0x0064", (string?)line["id"]);
        Assert.Equal("c2s", (string?)line["dir"]);
        Assert.Equal(55, (int)line["len"]!);
        Assert.Equal(55, (int)line["table_len"]!);
        Assert.Equal(login.T, (long)line["t"]!);
        Assert.EndsWith("Z", (string?)line["time"]);
        Assert.Equal("tester", (string?)line["fields"]!["username"]);
        Assert.Equal(Convert.ToHexString(login.Bytes), (string?)line["hex"]);
    }

    [Fact]
    public void Nested_lists_and_positions_are_written_as_objects()
    {
        var accept = TraceCheck.Read(Golden).First(e => e.Id == ZcAcceptEnter.PacketId);
        var fields = TraceFormat.Fields(accept.Bytes)!;
        var pos = ZcAcceptEnter.Decode(accept.Bytes).PosDir;
        Assert.Equal(pos.X, (int)fields["pos_dir"]!["x"]!);
        Assert.Equal(pos.Y, (int)fields["pos_dir"]!["y"]!);
        var servers = TraceFormat.Fields(TraceCheck.Read(Golden).First(e => e.Id == AcAcceptLogin.PacketId).Bytes)!["char_servers"]!.AsArray();
        Assert.Single(servers);
        Assert.Equal("rAthena", (string?)servers[0]!["name"]);
    }

    [Fact]
    public void The_box_opening_0x07fd_decodes_with_its_own_layout()
    {
        // live batch 49 `fc`: rAthena's 44-byte box announcement (ITEMOBTAIN_TYPE_BOXITEM, clif.cpp:21365-21386),
        // Guidebook_Exchange (6359) out of Fortune Cookie2 (12542) by "SkillTes**"
        var box = Convert.FromHexString("FD072C0000D718000018536B696C6C5465732A2A000000000000000000000000000004FE3000000400000000");
        var fields = TraceFormat.Fields(box)!;
        Assert.Null(fields["decode_error"]);
        Assert.Equal(0, (int)fields["type"]!);
        Assert.Equal(6359, (int)fields["item_id"]!);
        Assert.Equal("SkillTes**", (string?)fields["name"]);
        Assert.Equal(12542, (int)fields["box_item_id"]!);

        // the monster layout (ITEMOBTAIN_TYPE_MONSTER_ITEM, clif.cpp:21388-21416) still decodes as itself
        var monster = new ZcBroadcastingSpecialItemObtain
        {
            Type = 1, ItemId = 607, NameLen = 10, Name = "SkillTes**"u8.ToArray(), MonsterNameLen = 6, MonsterName = "Poring"u8.ToArray(),
        }.Encode();
        var m = TraceFormat.Fields(monster)!;
        Assert.Null(m["decode_error"]);
        Assert.Equal("Poring", (string?)m["monster_name"]);
    }

    [Fact]
    public void Unknown_id_is_passed_on_as_one_piece_and_fails_the_check()
    {
        var framer = new PacketFramer(Lengths);
        var frames = framer.Push([0xff, 0xff, 1, 2, 3]);
        var frame = Assert.Single(frames);
        Assert.Equal(FrameKind.Unknown, frame.Kind);
        Assert.Equal(5, frame.Bytes.Length);
        var report = TraceCheck.Check([new TraceEntry(0, 1, "map", "s2c", frame.Kind, frame.Bytes)], Lengths);
        Assert.False(report.Ok);
    }

    [Fact]
    public void Wrong_length_fails_the_check()
    {
        var login = TraceCheck.Read(Golden).First(e => e.Id == CaLogin.PacketId);
        var cut = login with { Bytes = login.Bytes[..54] };
        Assert.False(TraceCheck.Check([cut], Lengths).Ok);
    }

    [Fact]
    public void Text_that_is_not_ascii_is_written_as_hex()
    {
        Assert.Equal("abc", TraceFormat.BytesText("abc"u8.ToArray()));
        Assert.Equal("hex:A4A4", TraceFormat.BytesText([0xa4, 0xa4]));
        Assert.Equal("", TraceFormat.BytesText([]));
    }
}
