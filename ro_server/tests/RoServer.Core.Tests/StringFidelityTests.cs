// PRD §5.9 / M3-5: names read from rAthena's YAML keep the file's bytes, as rAthena's rapidyaml
// does (it does not decode UTF-8). ro_server strings carry one byte per Latin-1 char, so the
// bytes that reach the client are Encoding.Latin1.GetBytes(name).
using System.Text;
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed class StringFidelityTests
{
    private static byte[] Bytes(string s) => Encoding.Latin1.GetBytes(s);

    [Fact]
    public void MobNamesKeepTheUtf8BytesOfMobDb()
    {
        // db/re/mob_db.yml: "Name: Cleaning Robot Ω" (Ω = CE A9 in the file)
        Assert.Equal([.. "Cleaning Robot "u8, 0xCE, 0xA9], Bytes(TestData.Mobs.Get(20640)!.Name));
        Assert.Equal([.. "Broken Cleaning Robot "u8, 0xCE, 0xA9], Bytes(TestData.Mobs.Get(20641)!.Name));
        Assert.Equal("Poring", TestData.Mobs.Get(1002)!.Name); // ASCII stays as it is
    }

    [Fact]
    public void ItemNamesKeepTheUtf8BytesOfItemDb()
    {
        // db/re/item_db_etc.yml: "Name: Günter Card" (ü = C3 BC)
        Assert.Equal([.. "G"u8, 0xC3, 0xBC, .. "nter Card"u8], Bytes(TestData.Items.Get(300598)!.Name));
    }

    [Fact]
    public void RawBytesTurnsDecodedTextBackIntoFileBytes()
    {
        Assert.Null(RathenaYaml.RawBytes(null));
        Assert.Equal("abc", RathenaYaml.RawBytes("abc"));
        Assert.Equal("â\u0080\u0099", RathenaYaml.RawBytes("’")); // ’ = E2 80 99
    }
}
