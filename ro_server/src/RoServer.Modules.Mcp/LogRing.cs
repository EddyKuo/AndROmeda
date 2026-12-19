// The server MCP log_tail (PRD §11.1; written for ro_server): the last lines the server wrote to stdout and stderr.
// Install puts a tee in front of Console.Out and Console.Error, so every Console.WriteLine still reaches the console.
using System.Text;

namespace RoServer.Modules.Mcp;

public sealed class LogRing(int capacity = 5_000)
{
    public sealed record Line(long Seq, long T, string Stream, string Text);

    private readonly Lock _gate = new();
    private readonly Line?[] _ring = new Line?[Math.Max(capacity, 16)];
    private long _last;

    public long LastSeq { get { lock (_gate) return _last; } }

    /// <summary>Keeps one line ("out" or "err").</summary>
    public void Add(string stream, string text)
    {
        lock (_gate)
        {
            var seq = ++_last;
            _ring[seq % _ring.Length] = new Line(seq, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), stream, text);
        }
    }

    /// <summary>Lines after afterSeq (stream null = both; contains: ordinal, case-insensitive), the newest limit of them,
    /// oldest first; Evicted when lines after afterSeq were lost.</summary>
    public (List<Line> Lines, long LastSeq, bool Evicted) Read(long afterSeq, int limit, string? stream = null, string? contains = null)
    {
        var list = new List<Line>();
        lock (_gate)
        {
            var first = Math.Max(1, _last - _ring.Length + 1);
            for (var s = _last; s >= Math.Max(afterSeq + 1, first) && list.Count < limit; s--)
                if (_ring[s % _ring.Length] is { } l && l.Seq == s && (stream is null || l.Stream == stream)
                    && (contains is null || l.Text.Contains(contains, StringComparison.OrdinalIgnoreCase)))
                    list.Add(l);
            list.Reverse();
            return (list, _last, afterSeq + 1 < first);
        }
    }

    /// <summary>Tees Console.Out and Console.Error into this ring.</summary>
    public LogRing Install()
    {
        Console.SetOut(new Tee(Console.Out, this, "out"));
        Console.SetError(new Tee(Console.Error, this, "err"));
        return this;
    }

    /// <summary>Passes everything on and keeps each finished line.</summary>
    private sealed class Tee(TextWriter inner, LogRing ring, string stream) : TextWriter
    {
        private readonly StringBuilder _line = new();
        private readonly Lock _gate = new();

        public override Encoding Encoding => inner.Encoding;

        public override void Write(char value)
        {
            inner.Write(value);
            lock (_gate)
            {
                if (value == '\n') Flush(_line);
                else if (value != '\r') _line.Append(value);
            }
        }

        public override void Write(string? value)
        {
            if (value is null) return;
            inner.Write(value);
            lock (_gate)
                foreach (var c in value)
                {
                    if (c == '\n') Flush(_line);
                    else if (c != '\r') _line.Append(c);
                }
        }

        public override void WriteLine(string? value)
        {
            inner.WriteLine(value);
            lock (_gate)
            {
                _line.Append(value);
                Flush(_line);
            }
        }

        public override void Flush() => inner.Flush();

        private void Flush(StringBuilder line)
        {
            ring.Add(stream, line.ToString());
            line.Clear();
        }
    }
}
