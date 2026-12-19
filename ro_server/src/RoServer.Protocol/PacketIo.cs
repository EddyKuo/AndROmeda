// Byte readers and writers behind the generated codecs (Generated/Packets.g.cs).
// Same rules as ro_core/src/packets_gen_io.hpp: little-endian integers,
// NUL-padded text that keeps its NUL, IPs in network order, rathena's
// WBUFPOS/WBUFPOS2 cell packing, and variable packets read up to the smaller
// of the declared length (u16 at offset 2) and the bytes received.
using System.Buffers.Binary;
using System.Globalization;

namespace RoServer.Protocol;

/// <summary>A malformed packet or a value that does not fit its field.</summary>
public sealed class ProtocolException(string message) : Exception(message);

/// <summary>rathena WBUFPOS: 3 bytes.</summary>
public record struct Pos(ushort X, ushort Y, byte Dir);

/// <summary>rathena WBUFPOS2: 6 bytes.</summary>
public record struct Pos2(ushort X0, ushort Y0, ushort X1, ushort Y1, byte Sx, byte Sy);

/// <summary>A packet that can encode itself.</summary>
public interface IPacket
{
    ushort Id { get; }
    byte[] Encode();
}

/// <summary>One row of the length table: -1 means variable (u16 total length at offset 2).</summary>
public sealed record PacketInfo(ushort Id, int Length, string Name, bool ClientToServer, string Server);

public sealed class PacketWriter(int size, string what)
{
    private readonly byte[] _bytes = new byte[size];

    public void U8(int at, byte v) => _bytes[at] = v;
    public void I8(int at, sbyte v) => _bytes[at] = unchecked((byte)v);
    public void U16(int at, ushort v) => BinaryPrimitives.WriteUInt16LittleEndian(_bytes.AsSpan(at), v);
    public void I16(int at, short v) => BinaryPrimitives.WriteInt16LittleEndian(_bytes.AsSpan(at), v);
    public void U32(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(_bytes.AsSpan(at), v);
    public void I32(int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan(at), v);
    public void I64(int at, long v) => BinaryPrimitives.WriteInt64LittleEndian(_bytes.AsSpan(at), v);
    public void U64(int at, ulong v) => BinaryPrimitives.WriteUInt64LittleEndian(_bytes.AsSpan(at), v);

    /// <summary>At most size - 1 bytes so the field keeps its NUL.</summary>
    public void Text(int at, int size, ReadOnlySpan<byte> value, string field)
    {
        if (value.Length >= size)
            throw new ProtocolException($"{what}.{field}: text longer than {size - 1} bytes");
        value.CopyTo(_bytes.AsSpan(at));
    }

    public void Raw(int at, int size, ReadOnlySpan<byte> value, string field)
    {
        if (value.Length > size)
            throw new ProtocolException($"{what}.{field}: {value.Length} bytes, field holds {size}");
        value.CopyTo(_bytes.AsSpan(at));
    }

    /// <summary>"a.b.c.d" in byte order a, b, c, d (rathena htonl()).</summary>
    public void Ip(int at, string value)
    {
        var parts = value.Split('.');
        if (parts.Length != 4) throw new ProtocolException($"{what}: bad IP address '{value}'");
        for (var i = 0; i < 4; i++)
        {
            if (!byte.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var b))
                throw new ProtocolException($"{what}: bad IP address '{value}'");
            _bytes[at + i] = b;
        }
    }

    /// <summary>rathena WBUFPOS: x>>2, (x<<6)|((y>>4)&amp;0x3f), (y<<4)|(dir&amp;0xf).</summary>
    public void Pos(int at, Pos p)
    {
        _bytes[at] = (byte)(p.X >> 2);
        _bytes[at + 1] = (byte)((p.X << 6) | ((p.Y >> 4) & 0x3f));
        _bytes[at + 2] = (byte)((p.Y << 4) | (p.Dir & 0x0f));
    }

    /// <summary>rathena WBUFPOS2.</summary>
    public void Pos2(int at, Pos2 p)
    {
        _bytes[at] = (byte)(p.X0 >> 2);
        _bytes[at + 1] = (byte)((p.X0 << 6) | ((p.Y0 >> 4) & 0x3f));
        _bytes[at + 2] = (byte)((p.Y0 << 4) | ((p.X1 >> 6) & 0x0f));
        _bytes[at + 3] = (byte)((p.X1 << 2) | ((p.Y1 >> 8) & 0x03));
        _bytes[at + 4] = (byte)p.Y1;
        _bytes[at + 5] = (byte)((p.Sx << 4) | (p.Sy & 0x0f));
    }

    /// <summary>The text and its NUL at the end of a variable packet (the size already counts both).</summary>
    public void TailText(int at, ReadOnlySpan<byte> value) => value.CopyTo(_bytes.AsSpan(at));

    /// <summary>A count written from the data it counts (M0-1): refused when it does not fit the field.</summary>
    public static T Fit<T>(int n, string field) where T : struct, System.Numerics.INumber<T>
    {
        try { return T.CreateChecked(n); }
        catch (OverflowException) { throw new ProtocolException($"{field}: {n} entries do not fit the count field"); }
    }

    public byte[] Take() => _bytes;
}

public readonly ref struct PacketReader
{
    private readonly ReadOnlySpan<byte> _p;

    public PacketReader(ReadOnlySpan<byte> bytes, int minimum, string what)
    {
        if (bytes.Length < minimum)
            throw new ProtocolException($"{what}: {bytes.Length} bytes, expected at least {minimum}");
        _p = bytes;
    }

    public byte U8(int at) => _p[at];
    public sbyte I8(int at) => unchecked((sbyte)_p[at]);
    public ushort U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(_p[at..]);
    public short I16(int at) => BinaryPrimitives.ReadInt16LittleEndian(_p[at..]);
    public uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(_p[at..]);
    public int I32(int at) => BinaryPrimitives.ReadInt32LittleEndian(_p[at..]);
    public long I64(int at) => BinaryPrimitives.ReadInt64LittleEndian(_p[at..]);
    public ulong U64(int at) => BinaryPrimitives.ReadUInt64LittleEndian(_p[at..]);

    /// <summary>The bytes before the first NUL, at most size bytes.</summary>
    public byte[] Text(int at, int size)
    {
        var field = _p.Slice(at, size);
        var end = field.IndexOf((byte)0);
        return (end < 0 ? field : field[..end]).ToArray();
    }

    public byte[] Raw(int at, int size) => _p.Slice(at, size).ToArray();

    public string Ip(int at) => $"{_p[at]}.{_p[at + 1]}.{_p[at + 2]}.{_p[at + 3]}";

    public Pos Pos(int at) => new(
        (ushort)((_p[at] << 2) | (_p[at + 1] >> 6)),
        (ushort)(((_p[at + 1] & 0x3f) << 4) | (_p[at + 2] >> 4)),
        (byte)(_p[at + 2] & 0x0f));

    public Pos2 Pos2(int at) => new(
        (ushort)((_p[at] << 2) | (_p[at + 1] >> 6)),
        (ushort)(((_p[at + 1] & 0x3f) << 4) | (_p[at + 2] >> 4)),
        (ushort)(((_p[at + 2] & 0x0f) << 6) | (_p[at + 3] >> 2)),
        (ushort)(((_p[at + 3] & 0x03) << 8) | _p[at + 4]),
        (byte)(_p[at + 5] >> 4),
        (byte)(_p[at + 5] & 0x0f));

    /// <summary>Fields read at a running offset (M0-1): n bytes at at must lie before end.</summary>
    public void Need(int at, int n, int end)
    {
        if (at < 0 || n < 0 || at + n > end || end > _p.Length)
            throw new ProtocolException($"{n} bytes at offset {at} run past the end ({end})");
    }

    /// <summary>A count read from an earlier field: never negative.</summary>
    public int Count(long value, string field) =>
        value is >= 0 and <= int.MaxValue ? (int)value : throw new ProtocolException($"{field}: bad count {value}");

    /// <summary>Variable packets: the declared length, but never past the bytes received.</summary>
    public int Length => Math.Min(U16(2), _p.Length);

    public byte[] TailText(int at)
    {
        var end = Length;
        return at >= end ? [] : Text(at, end - at);
    }
}
