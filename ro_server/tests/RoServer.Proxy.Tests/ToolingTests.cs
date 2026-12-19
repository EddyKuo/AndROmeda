// The shared tool code (tools/RoServer.Tooling): the packet framer's ring buffer, cap and unknown-id modes, the MCP
// client's event stream cutting, and the command line.
using RoServer.Protocol;
using RoServer.Tooling;

namespace RoServer.Proxy.Tests;

public sealed class ToolingTests
{
    private static PacketLengths Table()
    {
        var t = new PacketLengths();
        t.Set(0x0001, 6);  // fixed
        t.Set(0x0002, -1); // variable
        return t;
    }

    private static byte[] Variable(int size, byte fill)
    {
        var p = new byte[size];
        p[0] = 0x02;
        p[2] = (byte)size;
        p[3] = (byte)(size >> 8);
        for (var i = 4; i < size; i++) p[i] = fill;
        return p;
    }

    [Fact]
    public void Framer_keeps_order_when_the_ring_wraps_and_grows()
    {
        var framer = new PacketFramer(Table());
        var sent = new List<byte[]>();
        var got = new List<byte[]>();
        var rng = new Random(7);
        var stream = new List<byte>();
        for (var i = 0; i < 400; i++)
        {
            var p = rng.Next(3) == 0 ? new byte[] { 1, 0, (byte)i, 0, 0, (byte)(i >> 8) } : Variable(rng.Next(4, 9000), (byte)i);
            sent.Add(p);
            stream.AddRange(p);
        }
        var bytes = stream.ToArray();
        // chunks of changing size, so the ring's head moves around and the buffer has to grow past 64 KiB once
        for (var at = 0; at < bytes.Length;)
        {
            var n = Math.Min(bytes.Length - at, at < 100_000 ? rng.Next(1, 5000) : 90_000);
            got.AddRange(framer.Push(bytes.AsSpan(at, n)).Select(f => f.Bytes));
            at += n;
        }
        Assert.Equal(0, framer.Pending);
        Assert.Equal(sent.Select(Convert.ToHexString), got.Select(Convert.ToHexString));
    }

    [Fact]
    public void Framer_refuses_to_buffer_past_its_cap()
    {
        var framer = new PacketFramer(Table(), maxBuffered: 70_000);
        framer.Append(new byte[] { 2, 0, 0xff, 0xff }); // a variable packet of 65535 bytes, never finished
        framer.Append(new byte[60_000]);
        Assert.False(framer.TryRead(out _));
        Assert.Throws<InvalidDataException>(() => framer.Append(new byte[10_000]));
    }

    [Fact]
    public void Framer_hands_out_the_leading_raw_bytes_first()
    {
        var framer = new PacketFramer(Table(), leadingRaw: 4);
        var frames = framer.Push([9, 8, 7, 6, 1, 0, 1, 2, 3, 4]);
        Assert.Equal([FrameKind.Raw, FrameKind.Packet], frames.Select(f => f.Kind));
        Assert.Equal([9, 8, 7, 6], frames[0].Bytes);

        var other = new PacketFramer(Table());
        other.Append([5, 5]);
        Assert.False(other.TryTakeRaw(4, out _));
        other.Append([5, 5, 1, 0, 0, 0, 0, 0]);
        Assert.True(other.TryTakeRaw(4, out var raw));
        Assert.Equal([5, 5, 5, 5], raw);
        Assert.True(other.TryRead(out var f));
        Assert.Equal(6, f.Bytes.Length);
    }

    [Fact]
    public void Framer_in_throw_mode_rejects_unknown_ids_and_short_variable_lengths()
    {
        var unknown = new PacketFramer(Table(), unknown: UnknownPacket.Throw);
        unknown.Append([0x34, 0x12, 0, 0]);
        Assert.Equal("unknown packet 0x1234", Assert.Throws<InvalidDataException>(() => unknown.TryRead(out _)).Message);
        var shortLength = new PacketFramer(Table());
        shortLength.Append([2, 0, 3, 0]);
        Assert.Throws<InvalidDataException>(() => shortLength.TryRead(out _));
    }

    [Fact]
    public void Event_stream_data_lines_are_joined_per_event_and_the_answer_is_found_by_id()
    {
        // a notification first, then the answer split over two data lines, CRLF line ends, a comment and no space after a colon
        const string body = ": keep-alive\r\n" +
                            "event: message\r\ndata: {\"jsonrpc\":\"2.0\",\"method\":\"notifications/progress\"}\r\n\r\n" +
                            "event: message\r\ndata: {\"jsonrpc\":\"2.0\",\"id\":7,\r\ndata:\"result\":{\"content\":[]}}\r\n\r\n";
        Assert.Equal(2, McpJsonRpcClient.SseData(body).Count());
        Assert.Equal("{\"jsonrpc\":\"2.0\",\"id\":7,\n\"result\":{\"content\":[]}}", McpJsonRpcClient.SseData(body).Last());
        var rpc = McpJsonRpcClient.Response(body, "text/event-stream", 7);
        Assert.Equal(7, (int)rpc!["id"]!);
        Assert.Null(McpJsonRpcClient.Response(": nothing\n\n", "text/event-stream", 7));
        Assert.Equal(3, (int)McpJsonRpcClient.Response("{\"id\":3,\"result\":{}}", "application/json", 3)!["id"]!);
    }

    [Fact]
    public void Cli_args_read_options_switches_lists_and_positionals()
    {
        var cli = new CliArgs(["check", "trace.jsonl", "--out", "x.jsonl", "--vars", "--users", " a, ,b ", "--port"]);
        Assert.Equal("x.jsonl", cli.Get("--out", "-"));
        Assert.Equal("-", cli.Get("--port", "-")); // last, no value
        Assert.Equal(7000, cli.GetInt("--listen", 7000));
        Assert.True(cli.Has("--vars"));
        Assert.Null(cli.GetOrNull("--missing"));
        Assert.Equal(["a", "b"], cli.GetList("--users"));
        Assert.Equal(["check", "trace.jsonl"], cli.Positionals(["--out", "--users"]));
    }
}
