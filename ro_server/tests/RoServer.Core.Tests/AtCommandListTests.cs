// gm49: @commands / @charcommands (rathena src/map/atcommand.cpp:10032-10128): atcommand_db's iteration order
// (src/common/db.cpp:112 HASH_SIZE 283, 1057-1071 db_istring_hash, dbit_obj_next walks bucket by bucket, each tree in key
// order) and the 70-character lines with the bindatcmd part, commit 1c33058.
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed class AtCommandListTests
{
    [Theory]
    [InlineData("go", 114)] // values worked out by hand from db_istring_hash
    [InlineData("charcommands", 114)]
    [InlineData("mapmove", 68)]
    [InlineData("commands", 234)]
    [InlineData("REFRESH", 8)] // TOLOWER
    public void TheBucketIsDbIstringHashModHashSize(string name, int bucket) => Assert.Equal(bucket, AtCommandList.Bucket(name));

    [Fact]
    public void TheOrderIsBucketThenName()
    {
        Assert.Equal(["refresh", "mapmove", "charcommands", "go", "commands"],
            AtCommandList.DbOrder(["go", "commands", "mapmove", "refresh", "charcommands"]));
    }

    [Fact]
    public void LinesPackTenColumnsThenTheBindings()
    {
        var groups = new PlayerGroupDb(); // not loaded: every command, the group id is the level
        var bindings = new List<(string, int, int)> { ("zz", 0, 100), ("aa", 60, 0), ("mm", 10, 10) };
        static string Msg(int id) => id switch { 273 => "Commands available:", 274 => "%d commands found.", 509 => "Script-bound commands:", _ => "" };
        var at = AtCommandList.Lines(groups, 50, false, bindings, Msg);
        var names = AtCommandList.DbOrder(AtCommandNames.All);
        Assert.Equal("Commands available:", at[0]);
        Assert.StartsWith(names[0].PadRight(names[0].Length + 10 - names[0].Length % 10), at[1]);
        Assert.All(at.Skip(1).Take(at.Count - 2), l => Assert.True(l.Length == 70 || l is "-----------------" or "Script-bound commands:", l));
        Assert.Equal(["-----------------", "Script-bound commands:", "zz        mm".PadRight(70), $"{names.Count + 2} commands found."], at.TakeLast(4));
        var charList = AtCommandList.Lines(groups, 50, true, bindings, Msg);
        Assert.Equal("aa        mm".PadRight(70), charList[^2]); // level2: 100 is above 50
        // a name of 10 characters takes 20 columns (slen + 10 - slen % 10)
        var ten = AtCommandList.Lines(groups, 0, false, [("abcdefghij", 0, 0), ("k", 0, 0)], Msg);
        Assert.Equal("abcdefghij          k".PadRight(70), ten[^2]);
        Assert.Equal($"{names.Count + 2} commands found.", ten[^1]);
    }
}
