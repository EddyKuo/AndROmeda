// conf/msg_conf/map_msg.conf through MsgTable (Core/Data/MsgTable.cs): msg_txt, imports, printf, atcommand help.
using RoServer.Core.Data;

namespace RoServer.Core.Tests;

public sealed class MsgTableTests
{
    private static readonly Lazy<MsgTable> _table = new(() => MsgTable.Load(TestData.Paths));

    [Fact]
    public void MapMsgConfIsReadInPlace()
    {
        var t = _table.Value;
        Assert.True(t.Count > 1000);
        Assert.Equal("Warped.", t.Msg(0));
        Assert.Equal("Character not found.", t.Msg(3));
        Assert.Equal("You are no longer the Guild Master.", t.Msg(678));
        Assert.Equal("??", t.Msg(MsgTable.MaxMsg)); // _msg_txt: out of range
        Assert.Equal("??", t.Msg(-1));
    }

    [Fact]
    public void FormatAppliesTheCFormat()
    {
        var t = _table.Value;
        Assert.Equal("@nonsense is Unknown Command.", t.Format(153, "@nonsense"));
        Assert.Equal("'Bob' skill points reset.", t.Format(206, "Bob"));
        Assert.Equal("The chosen emblem was detected invalid as it contain too much transparency (limit=80)", t.Format(387, 80));
        Assert.Equal("3 item(s) removed. Player had only 3 on 5 items.", t.Format(115, 3, 3, 5));
        Assert.Equal("Unknown Cart (usage: @cart <0-13>).", t.Format(1390, "@cart", 13));
        Assert.Equal("*Bob*", MsgTable.CFormat("*%.0s%s*", "Me", "Bob")); // "%.0s" hides a field (conf comment)
        Assert.Equal("007|  ab|100%", MsgTable.CFormat("%03d|%4s|%d%%", 7, "ab", 100));
    }

    [Fact]
    public void LinesFollowMsgConfigRead()
    {
        var t = MsgTable.FromText(
            "// comment: 5: not a message\n" +
            "5: first\n" +
            "5:   replaced\r\n" +
            "6:no space needed\n" +
            "7:\n" +
            "abcdefgh: ignored (w1 is %7[^:])\n" +
            "1600: past MAP_MAX_MSG\n" +
            "8: keeps trailing  \n");
        Assert.Equal("replaced", t.Msg(5));
        Assert.Equal("no space needed", t.Msg(6));
        Assert.Equal("??", t.Msg(7)); // nothing after the colon: sscanf matches one field only
        Assert.Equal("??", t.Msg(1600 - 1));
        Assert.Equal("keeps trailing  ", t.Msg(8));
    }

    [Fact]
    public void AtcommandHelpComesFromAtcommandsYml()
    {
        var t = _table.Value;
        var help = t.AtcommandHelp("@job"); // alias of jobchange
        Assert.NotNull(help);
        Assert.StartsWith("Params: <job name|ID>", help);
        Assert.Same(help, t.AtcommandHelp("jobchange"));
        Assert.Null(t.AtcommandHelp("no_such_command"));
    }
}
