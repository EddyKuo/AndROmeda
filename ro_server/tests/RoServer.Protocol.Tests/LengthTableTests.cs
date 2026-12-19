namespace RoServer.Protocol.Tests;

public sealed class LengthTableTests
{
    // Every packet in protocol/packets.yaml must have the length the 20260219 client uses, but ro_server's own
    // packets (custom: ro_server), which rathena does not have.
    [Fact]
    public void TableLengthsMatchTheClientLengthFile()
    {
        var file = PacketLengths.Parse(File.ReadAllText(RepoPaths.Combine("protocol", "packet_lengths_20260219.txt")));
        var wrong = PacketTable.All
            .Where(p => !PacketTable.RoServerOnly.Contains(p.Id) && file.Get(p.Id) != p.Length)
            .Select(p => $"{p.Name} 0x{p.Id:x4}: table {p.Length}, file {file.Get(p.Id)?.ToString() ?? "missing"}")
            .ToList();
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    // ro_server's own packets must not take an id rathena uses at PACKETVER 20260219 (boss55: ZC_ROSERVER_BOSS_MARKS).
    [Fact]
    public void RoServerOnlyPacketsUseIdsTheClientFileLacks()
    {
        var file = PacketLengths.Parse(File.ReadAllText(RepoPaths.Combine("protocol", "packet_lengths_20260219.txt")));
        Assert.Contains((ushort)0x7f00, PacketTable.RoServerOnly);
        Assert.All(PacketTable.RoServerOnly, id => Assert.Null(file.Get(id)));
    }
}
