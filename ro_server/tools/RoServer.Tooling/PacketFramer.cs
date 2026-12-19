// Cuts one direction of a TCP stream into packets with the length table
// (protocol/packet_lengths_20260219.txt plus protocol/packets.yaml). Shared by ro_proxy (recording), ro_bot and
// ro_diff (headless clients). The char server's answer to CH_ENTER starts with the bare 4-byte account id and no
// packet id (rathena chclif_parse_reqtoconnect: WFIFOL(fd,0) = account_id), so a framer for that direction is made
// with leadingRaw = 4 (or the caller takes it with TryTakeRaw).
//
// The bytes wait in a ring buffer that grows in powers of two up to a cap (MaxBuffered): a packet is at most 65535
// bytes (the length field is 16 bits), so a stream that piles up more than the cap is broken, and Append throws
// instead of growing without end.
using RoServer.Protocol;

namespace RoServer.Tooling;

public enum FrameKind
{
    /// <summary>A whole packet whose id is in the length table.</summary>
    Packet,
    /// <summary>Bytes without a packet id (the char server's leading account id).</summary>
    Raw,
    /// <summary>An id the table does not know: the rest of the buffer, passed on as one piece.</summary>
    Unknown,
}

public readonly record struct Frame(FrameKind Kind, byte[] Bytes)
{
    public ushort Id => Bytes.Length >= 2 ? (ushort)(Bytes[0] | (Bytes[1] << 8)) : (ushort)0;
}

/// <summary>What the framer does with a packet id the length table does not know.</summary>
public enum UnknownPacket
{
    /// <summary>The stream can no longer be cut: the rest of the buffer becomes one Unknown frame (the proxy forwards it).</summary>
    PassRest,
    /// <summary>InvalidDataException "unknown packet 0x...." (a client that has to understand every packet).</summary>
    Throw,
}

public sealed class PacketFramer
{
    /// <summary>The default cap on buffered bytes: 16 of the largest possible packets.</summary>
    public const int DefaultMaxBuffered = 1 << 20;
    private const int InitialCapacity = 1 << 16;

    private readonly PacketLengths _lengths;
    private readonly UnknownPacket _unknown;
    private int _leadingRaw;
    private byte[] _ring = new byte[InitialCapacity];
    private int _head, _count;

    public PacketFramer(PacketLengths lengths, int leadingRaw = 0, UnknownPacket unknown = UnknownPacket.PassRest, int maxBuffered = DefaultMaxBuffered)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(leadingRaw);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBuffered, ushort.MaxValue);
        _lengths = lengths;
        _leadingRaw = leadingRaw;
        _unknown = unknown;
        MaxBuffered = maxBuffered;
    }

    /// <summary>The most bytes the framer holds before Append throws.</summary>
    public int MaxBuffered { get; }

    /// <summary>Bytes received but not yet a whole packet.</summary>
    public int Pending => _count;

    /// <summary>Adds received bytes and returns every frame that is now complete, in order.</summary>
    public List<Frame> Push(ReadOnlySpan<byte> data)
    {
        Append(data);
        var frames = new List<Frame>();
        while (TryRead(out var frame)) frames.Add(frame);
        return frames;
    }

    /// <summary>Adds received bytes; TryRead then takes the frames.</summary>
    public void Append(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) return;
        var need = _count + data.Length;
        if (need > MaxBuffered)
            throw new InvalidDataException($"packet framer: {need} bytes buffered, more than the cap of {MaxBuffered}");
        if (need > _ring.Length) Grow(need);
        var tail = (_head + _count) & (_ring.Length - 1);
        var first = Math.Min(data.Length, _ring.Length - tail);
        data[..first].CopyTo(_ring.AsSpan(tail));
        data[first..].CopyTo(_ring);
        _count = need;
    }

    /// <summary>The next complete frame; false when the buffer holds only part of one.</summary>
    public bool TryRead(out Frame frame)
    {
        frame = default;
        if (_leadingRaw > 0)
        {
            if (!TryTakeRaw(_leadingRaw, out var raw)) return false;
            _leadingRaw = 0;
            frame = new Frame(FrameKind.Raw, raw);
            return true;
        }
        if (_count < 2) return false;
        var id = (ushort)(At(0) | (At(1) << 8));
        var len = _lengths.Get(id);
        if (len is null)
        {
            if (_unknown == UnknownPacket.Throw) throw new InvalidDataException($"unknown packet 0x{id:x4}");
            frame = new Frame(FrameKind.Unknown, Take(_count));
            return true;
        }
        var size = len.Value;
        if (size == -1)
        {
            if (_count < 4) return false;
            size = At(2) | (At(3) << 8);
            if (size < 4) throw new InvalidDataException($"0x{id:x4}: variable length {size} is below 4");
        }
        if (_count < size) return false;
        frame = new Frame(FrameKind.Packet, Take(size));
        return true;
    }

    /// <summary>count bytes without a packet id, taken as they are (the char server's leading account id).</summary>
    public bool TryTakeRaw(int count, out byte[] raw)
    {
        if (_count < count)
        {
            raw = [];
            return false;
        }
        raw = Take(count);
        return true;
    }

    private byte At(int offset) => _ring[(_head + offset) & (_ring.Length - 1)];

    private byte[] Take(int count)
    {
        var bytes = new byte[count];
        var first = Math.Min(count, _ring.Length - _head);
        _ring.AsSpan(_head, first).CopyTo(bytes);
        _ring.AsSpan(0, count - first).CopyTo(bytes.AsSpan(first));
        _count -= count;
        _head = _count == 0 ? 0 : (_head + count) & (_ring.Length - 1);
        return bytes;
    }

    private void Grow(int need)
    {
        var capacity = _ring.Length;
        while (capacity < need) capacity <<= 1;
        var bigger = new byte[capacity];
        var first = Math.Min(_count, _ring.Length - _head);
        _ring.AsSpan(_head, first).CopyTo(bigger);
        _ring.AsSpan(0, _count - first).CopyTo(bigger.AsSpan(first));
        _ring = bigger;
        _head = 0;
    }
}
