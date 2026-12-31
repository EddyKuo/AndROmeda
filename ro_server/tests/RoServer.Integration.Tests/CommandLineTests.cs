// The words ro_server is started with (RoServer.Bootstrap/CommandLine.cs): one it does not know must not open the servers.
using RoServer.Bootstrap;

namespace RoServer.Integration.Tests;

public sealed class CommandLineTests
{
    [Theory]
    [InlineData("")]
    [InlineData("--config my.json --mcp --content-reload")]
    [InlineData("--config my.json --add-account me secret F 99")]
    [InlineData("--add-account me secret F --config my.json")]
    [InlineData("--add-accounts bot 50 secret 0 1000")]
    [InlineData("--add-char me Name prontera 150 150")]
    [InlineData("--script-check --script-mode strict --json out.json")]
    [InlineData("--script-disasm out --rathena-log map.log --digest d.txt")]
    [InlineData("--migrate")]
    public void WhatIsInTheGuideIsKnown(string line) => Assert.Null(CommandLine.Unknown(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    [Theory]
    [InlineData("--help", "--help")]
    [InlineData("--config my.json -h", "-h")]
    [InlineData("--migrat", "--migrat")]
    [InlineData("my.json", "my.json")]
    [InlineData("--config a.json b.json", "b.json")]
    [InlineData("--add-account me secret F 99 more", "more")]
    public void AnythingElseIsNamed(string line, string word) => Assert.Equal(word, CommandLine.Unknown(line.Split(' ')));

    [Fact]
    public void EveryOptionIsInTheUsage()
    {
        foreach (var word in CommandLine.Usage.Split([' ', '\n', '\r', '[', ']'], StringSplitOptions.RemoveEmptyEntries).Where(w => w.StartsWith("--", StringComparison.Ordinal)))
            Assert.Null(CommandLine.Unknown([word]));
        Assert.True(CommandLine.IsHelp("--help"));
        Assert.False(CommandLine.IsHelp("--migrat"));
    }
}
