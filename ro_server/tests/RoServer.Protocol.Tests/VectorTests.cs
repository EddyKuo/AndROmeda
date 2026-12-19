// Every packet in protocol/packets.yaml against protocol/vectors (written by
// tools/datagen/gen_packets.py with its own Python encoder): decoding the .bin
// gives the .json values, and encoding those values gives the .bin back.
using System.Collections;
using System.Text;
using System.Text.Json;

namespace RoServer.Protocol.Tests;

public sealed class VectorTests
{
    public static TheoryData<string> PacketNames()
    {
        var data = new TheoryData<string>();
        foreach (var p in PacketTable.All) data.Add(p.Name);
        foreach (var p in PacketTable.AlternateLayouts) data.Add(p.Name);
        return data;
    }

    [Theory]
    [MemberData(nameof(PacketNames))]
    public void DecodeMatchesVectorAndEncodeRoundTrips(string name)
    {
        var bin = File.ReadAllBytes(RepoPaths.Combine("protocol", "vectors", name + ".bin"));
        using var json = JsonDocument.Parse(File.ReadAllText(RepoPaths.Combine("protocol", "vectors", name + ".json")));
        var type = TypeFor(name);

        // another layout under a table id (packets.yaml layout_of) is decoded by its own class; the table's decoder
        // for the id is the first layout
        var decoded = PacketTable.AlternateDecoders.TryGetValue(name, out var own)
            ? own(bin)
            : PacketTable.Decoders[(ushort)type.GetField("PacketId")!.GetValue(null)!](bin);
        Assert.IsType(type, decoded);
        AssertMatches(json.RootElement, decoded, name);

        var built = Build(type, json.RootElement);
        Assert.Equal(bin, ((IPacket)built).Encode());
    }

    [Fact]
    public void EveryPacketHasAVector()
    {
        foreach (var p in PacketTable.All)
            Assert.True(File.Exists(RepoPaths.Combine("protocol", "vectors", p.Name + ".bin")), p.Name);
    }

    [Fact]
    public void AnotherLayoutKeepsTheTableOnTheFirstOne()
    {
        // 0x07fd: rathena's packet_item_drop_announce (monster) and PACKET_ZC_BROADCASTING_SPECIAL_ITEM_OBTAIN_item
        // (box) share the header (packets_struct.hpp:89-90). The id tables keep the monster layout.
        var box = Assert.Single(PacketTable.AlternateLayouts);
        Assert.Equal(("ZC_BROADCASTING_SPECIAL_ITEM_OBTAIN_ITEM", (ushort)0x07fd), (box.Name, box.Id));
        Assert.Equal("ZC_BROADCASTING_SPECIAL_ITEM_OBTAIN", PacketTable.All.Single(p => p.Id == 0x07fd).Name);
        Assert.IsType<ZcBroadcastingSpecialItemObtain>(PacketTable.Decoders[0x07fd](new ZcBroadcastingSpecialItemObtain().Encode()));
        Assert.Equal(44, new ZcBroadcastingSpecialItemObtainItem().Encode().Length); // sizeof(p), clif.cpp:21371
    }

    [Fact]
    public void HeaderlessPacketsRoundTrip()
    {
        // The char server's bare account id (gen_packets.py `id: none`, M0-1).
        Assert.Equal(["HC_ACCOUNT_ID"], PacketTable.Headerless);
        var bin = File.ReadAllBytes(RepoPaths.Combine("protocol", "vectors", "HC_ACCOUNT_ID.bin"));
        using var json = JsonDocument.Parse(File.ReadAllText(RepoPaths.Combine("protocol", "vectors", "HC_ACCOUNT_ID.json")));
        AssertMatches(json.RootElement, HcAccountId.Decode(bin), "HC_ACCOUNT_ID");
        Assert.Equal(bin, ((HcAccountId)Build(typeof(HcAccountId), json.RootElement)).Encode());
        Assert.Equal(new byte[] { 0x78, 0x56, 0x34, 0x12 }, new HcAccountId { Aid = 0x12345678 }.Encode());
    }

    [Fact]
    public void BitFieldsReadAndWriteTheirBitsOnly()
    {
        // packet_maptypeproperty2 (packets_struct.hpp:938-955): party is bit 0, usecart bit 9, SpareBits the top 21.
        var p = new ZcMappropertyR2 { Usecart = 1, Party = 1 };
        Assert.Equal(0x201u, p.Flags);
        p.SpareBits = 0x1FFFFF;
        Assert.Equal(0xFFFFFA01u, p.Flags); // 11 one-bit flags, then the spare bits
        p.Usecart = 0;
        Assert.Equal(0xFFFFF801u, p.Flags);
        Assert.Equal((uint)1, ZcMappropertyR2.Decode(p.Encode()).Party);
    }

    [Fact]
    public void CountedFieldsAreWrittenFromTheData()
    {
        // ZC_ACK_READ_RODEX: TextcontentsLength counts the text and its NUL, ItemCnt the items that follow it.
        var p = new ZcAckReadRodex { Text = "hi"u8.ToArray(), Items = [new ZcAckReadRodexSub { Itid = 501, Count = 3 }] };
        var bytes = p.Encode();
        Assert.Equal(24 + 3 + 60, bytes.Length);
        Assert.Equal(3, BitConverter.ToInt16(bytes, 13)); // text_length
        Assert.Equal(1, bytes[23]);                       // item_count
        Assert.Equal("hi\0"u8.ToArray(), bytes[24..27]);
        var back = ZcAckReadRodex.Decode(bytes);
        Assert.Equal((short)501, (short)back.Items.Single().Itid);
        // A count larger than the bytes that follow is refused, never read past the end.
        bytes[23] = 2;
        Assert.Throws<ProtocolException>(() => ZcAckReadRodex.Decode(bytes));
    }

    [Fact]
    public void TruncatedPacketIsAProtocolError()
    {
        var bin = File.ReadAllBytes(RepoPaths.Combine("protocol", "vectors", "ZC_ACCEPT_ENTER.bin"));
        Assert.Throws<ProtocolException>(() => ZcAcceptEnter.Decode(bin.AsSpan(0, 5)));
    }

    [Fact]
    public void OverlongTextIsAProtocolError()
    {
        var p = new CaLogin { Username = Encoding.ASCII.GetBytes(new string('x', 24)) };
        Assert.Throws<ProtocolException>(() => p.Encode());
    }

    private static Type TypeFor(string packetName) =>
        typeof(IPacket).Assembly.GetType("RoServer.Protocol." + Camel(packetName))
        ?? throw new InvalidOperationException("no class for " + packetName);

    internal static string Camel(string name) =>
        string.Concat(name.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => char.ToUpperInvariant(p[0]) + p[1..].ToLowerInvariant()));

    private static object Build(Type type, JsonElement values)
    {
        var obj = Activator.CreateInstance(type)!;
        foreach (var field in values.EnumerateObject())
        {
            var prop = type.GetProperty(Camel(field.Name))!;
            prop.SetValue(obj, ToValue(prop.PropertyType, field.Value));
        }
        return obj;
    }

    private static object ToValue(Type t, JsonElement v)
    {
        if (t == typeof(byte[]))
            return v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Select(e => (byte)e.GetInt32()).ToArray()
                : Encoding.ASCII.GetBytes(v.GetString()!);
        if (t == typeof(string)) return v.GetString()!;
        if (t == typeof(Pos)) return new Pos(U16(v, "x"), U16(v, "y"), (byte)v.GetProperty("dir").GetInt32());
        if (t == typeof(Pos2))
            return new Pos2(U16(v, "x0"), U16(v, "y0"), U16(v, "x1"), U16(v, "y1"),
                (byte)v.GetProperty("sx").GetInt32(), (byte)v.GetProperty("sy").GetInt32());
        if (t.IsArray)
        {
            var items = v.EnumerateArray().Select(e => Build(t.GetElementType()!, e)).ToArray();
            var array = Array.CreateInstance(t.GetElementType()!, items.Length);
            for (var i = 0; i < items.Length; i++) array.SetValue(items[i], i);
            return array;
        }
        if (t.IsClass && v.ValueKind == JsonValueKind.Object) return Build(t, v);
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>))
        {
            var list = (IList)Activator.CreateInstance(t)!;
            foreach (var e in v.EnumerateArray()) list.Add(Build(t.GetGenericArguments()[0], e));
            return list;
        }
        if (t == typeof(ulong)) return v.GetUInt64();
        return System.Convert.ChangeType(v.GetInt64(), t, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static ushort U16(JsonElement v, string name) => (ushort)v.GetProperty(name).GetInt32();

    private static void AssertMatches(JsonElement expected, object actual, string where)
    {
        foreach (var field in expected.EnumerateObject())
        {
            var prop = actual.GetType().GetProperty(Camel(field.Name))
                       ?? throw new InvalidOperationException($"{where}: no property {field.Name}");
            var value = prop.GetValue(actual)!;
            var want = ToValue(prop.PropertyType, field.Value);
            if (value is IList list && value is not byte[])
            {
                var wantList = (IList)want;
                Assert.Equal(wantList.Count, list.Count);
                var items = field.Value.EnumerateArray().ToArray();
                for (var i = 0; i < list.Count; i++) AssertMatches(items[i], list[i]!, $"{where}.{field.Name}[{i}]");
            }
            else if (field.Value.ValueKind == JsonValueKind.Object)
            {
                AssertMatches(field.Value, value, $"{where}.{field.Name}");
            }
            else
            {
                Assert.True(Equals(want, value) || (want is byte[] a && value is byte[] b && a.SequenceEqual(b)),
                    $"{where}.{field.Name}: expected {Show(want)}, got {Show(value)}");
            }
        }
    }

    private static string Show(object o) => o is byte[] b ? System.Convert.ToHexString(b) : o.ToString() ?? "null";
}
