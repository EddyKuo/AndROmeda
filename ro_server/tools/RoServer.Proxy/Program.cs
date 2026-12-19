// Recording proxy (docs/2-dev/22-server/227-csharp-server-prd.md M0-5): sits between a
// client and a login/char/map server trio, forwards every byte, rewrites the
// next server's address in AC_ACCEPT_LOGIN (0x0ac4) and HC_NOTIFY_ZONESVR
// (0x0ac5) so the client keeps talking through the proxy, passes the char
// server's leading 4-byte account id through as raw bytes, and writes one
// decoded JSON line per packet (TraceFormat.cs). The trace holds the bytes
// as the server sent them, before the address is rewritten.
//
//   ro_proxy [run] [--listen-login 7000] [--target 127.0.0.1] [--login 6900]
//            [--char 6121] [--map 5121] [--out trace.jsonl] [--lengths FILE]
//       Point the client at --listen-login; char and map listen on the next two ports.
//   ro_proxy check TRACE.jsonl [--lengths FILE]
//       Every packet's length matches the table and every known packet decodes; exit 1 otherwise.
//   ro_proxy decode IN.jsonl OUT.jsonl [--lengths FILE]
//       Rewrites a trace (also the older hex-only format) in the decoded format.
using System.Net;
using System.Net.Sockets;
using RoServer.Protocol;
using RoServer.Proxy;
using RoServer.Tooling;

var options = ProxyOptions.Parse(args);
var lengths = PacketLengths.Load(options.LengthsFile);

switch (options.Command)
{
    case "check":
    {
        var report = TraceCheck.Check(TraceCheck.Read(options.Positional(0)), lengths);
        Console.WriteLine($"{report.Packets} packets ({report.Decoded} decoded by the codecs), {report.Raw} raw, {report.Unknown} unknown");
        foreach (var p in report.Problems) Console.WriteLine("  " + p);
        Console.WriteLine(report.Ok ? "ok: every packet matches the length table" : $"FAILED: {report.Problems.Count} problems");
        return report.Ok ? 0 : 1;
    }
    case "decode":
    {
        var entries = TraceCheck.Read(options.Positional(0));
        await using var writer = new StreamWriter(options.Positional(1), append: false);
        foreach (var e in entries)
            await writer.WriteLineAsync(TraceFormat.Line(DateTimeOffset.FromUnixTimeMilliseconds(e.T), e.Conn, e.Server, e.Dir, e.Frame, lengths));
        Console.WriteLine($"{entries.Count} lines -> {Path.GetFullPath(options.Positional(1))}");
        return 0;
    }
    case "run":
        break;
    default:
        Console.Error.WriteLine($"unknown command {options.Command}; use run, check or decode");
        return 2;
}

await using var output = new StreamWriter(options.OutFile, append: false) { AutoFlush = true };
var writeLock = new object();
var connectionNo = 0;
var rewriter = new AddressRewriter("127.0.0.1", options.ListenLogin + 1, options.ListenLogin + 2);

void Record(int conn, string server, string dir, Frame frame)
{
    var line = TraceFormat.Line(DateTimeOffset.UtcNow, conn, server, dir, frame, lengths);
    lock (writeLock) output.WriteLine(line);
}

async Task Listen(string server, int listenPort, int targetPort, CancellationToken stop)
{
    var listener = new TcpListener(IPAddress.Loopback, listenPort);
    listener.Start();
    Console.WriteLine($"{server}: 127.0.0.1:{listenPort} -> {options.Target}:{targetPort}");
    try
    {
        while (!stop.IsCancellationRequested)
        {
            var client = await listener.AcceptTcpClientAsync(stop);
            var conn = Interlocked.Increment(ref connectionNo);
            _ = Task.Run(async () =>
            {
                using var c = client;
                using var upstream = new TcpClient { NoDelay = true };
                c.NoDelay = true;
                try { await upstream.ConnectAsync(options.Target, targetPort, stop); }
                catch (SocketException e)
                {
                    Console.Error.WriteLine($"{server} #{conn}: cannot reach {options.Target}:{targetPort}: {e.Message}");
                    return;
                }
                var cs = c.GetStream();
                var us = upstream.GetStream();
                var up = Pump(conn, server, "c2s", cs, us, new PacketFramer(lengths));
                // The char server answers CH_ENTER with the bare 4-byte account id before any packet.
                var down = Pump(conn, server, "s2c", us, cs, new PacketFramer(lengths, server == "char" ? 4 : 0));
                await Task.WhenAny(up, down);
                Console.WriteLine($"{server} #{conn} closed");
            }, stop);
        }
    }
    catch (OperationCanceledException) { }
    finally { listener.Stop(); }
}

async Task Pump(int conn, string server, string dir, NetworkStream from, NetworkStream to, PacketFramer framer)
{
    var chunk = new byte[65536];
    try
    {
        while (true)
        {
            var n = await from.ReadAsync(chunk);
            if (n == 0) return;
            foreach (var frame in framer.Push(chunk.AsSpan(0, n)))
            {
                // The trace keeps what the server sent; the client gets the proxy's address.
                Record(conn, server, dir, frame);
                var forward = frame.Bytes;
                if (frame.Kind == FrameKind.Packet && dir == "s2c")
                {
                    forward = (byte[])frame.Bytes.Clone();
                    rewriter.Rewrite(forward);
                }
                await to.WriteAsync(forward);
            }
        }
    }
    catch (IOException) { }
    catch (ObjectDisposedException) { }
    catch (InvalidDataException e) { Console.Error.WriteLine($"{server} #{conn} {dir}: {e.Message}"); }
}

using var stopAll = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stopAll.Cancel(); };
Console.WriteLine($"trace: {Path.GetFullPath(options.OutFile)} (Ctrl+C stops)");
await Task.WhenAll(
    Listen("login", options.ListenLogin, options.Login, stopAll.Token),
    Listen("char", options.ListenLogin + 1, options.Char, stopAll.Token),
    Listen("map", options.ListenLogin + 2, options.Map, stopAll.Token));
return 0;

internal sealed record ProxyOptions(string Command, string[] Rest, int ListenLogin, string Target, int Login, int Char, int Map, string OutFile, string LengthsFile)
{
    private static readonly string[] WithValue = ["--listen-login", "--target", "--login", "--char", "--map", "--out", "--lengths"];

    public string Positional(int i) =>
        i < Rest.Length ? Rest[i] : throw new ArgumentException($"{Command}: missing argument {i + 1}");

    public static ProxyOptions Parse(string[] args)
    {
        var cli = new CliArgs(args);
        var positional = cli.Positionals(WithValue);
        var command = positional.Count > 0 ? positional[0] : "run";
        return new ProxyOptions(
            command, positional.Skip(1).ToArray(),
            int.Parse(cli.Get("--listen-login", "7000")), cli.Get("--target", "127.0.0.1"),
            int.Parse(cli.Get("--login", "6900")), int.Parse(cli.Get("--char", "6121")), int.Parse(cli.Get("--map", "5121")),
            cli.Get("--out", "trace.jsonl"), cli.LengthsFile(programFolderFirst: true));
    }
}
