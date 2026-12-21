// R6-5 (918-code-review-and-refactor-plan.md §2.5.2): names are stored as the client's bytes, one Latin-1 char per byte
// (CharServer.OnMake); text from the command line or MCP goes in and out through ClientText, and the GM command log
// never cuts a surrogate pair in half (Npgsql's UTF-8 encoder refuses a lone one).
using RoServer.Core.Primitives;
using RoServer.Core.World;

namespace RoServer.Core.Tests;

public sealed class ClientTextTests
{
    [Fact]
    public void TextAndTheClientsBytesConvertBothWays()
    {
        var stored = ClientText.FromText("測試");
        Assert.Equal(System.Text.Encoding.UTF8.GetBytes("測試"), System.Text.Encoding.Latin1.GetBytes(stored));
        Assert.Equal("測試", ClientText.ToText(stored));
        Assert.Equal("Hero", ClientText.FromText("Hero"));
        Assert.Equal("Hero", ClientText.ToText("Hero"));
        Assert.Equal("測試", ClientText.ToText("測試")); // already text
        Assert.Equal("\u00e9t\u00e9", ClientText.ToText("\u00e9t\u00e9")); // Latin-1 bytes that are not UTF-8 stay
    }

    [Fact]
    public void ACutNeverSplitsASurrogatePair()
    {
        Assert.Equal("ab", ClientText.Cut("ab\U0001F600", 3));
        Assert.Equal("ab\U0001F600", ClientText.Cut("ab\U0001F600c", 4));
        Assert.Equal("abc", ClientText.Cut("abcdef", 3));
        Assert.Equal("ab", ClientText.Cut("ab", 5));
    }

    [Fact]
    public async Task TheCommandLogKeepsWholeCharacters()
    {
        var d = TestData.Data();
        var data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
            Groups = RoServer.Core.Data.PlayerGroupDb.Load(TestData.Paths), Log = new RoServer.Core.Data.LogConfig { Commands = true },
        };
        var store = new MemoryAtCommandLogStore();
        var w = new GameWorld(data, new ManualClock(10_000)) { RunActors = false, SpawnMobs = false, AtCommandLogStore = store };
        var command = "@" + new string('x', 253) + "\U0001F600"; // the emoji's high surrogate is char 255
        AtCommandLog.Write(w, 99, 1, 1, "Logger", "", command);
        await AtCommandLog.FlushAsync(w);
        var row = Assert.Single(store.Rows);
        Assert.Equal(254, row.Command.Length);
        Assert.False(char.IsHighSurrogate(row.Command[^1]));
    }
}
