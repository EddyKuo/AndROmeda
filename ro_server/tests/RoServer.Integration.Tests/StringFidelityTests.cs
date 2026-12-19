// M3-5 (PRD §5.9): NPC names, dialog text and monster names reach the client as the same bytes
// rAthena sends - the bytes in the script and spawn files. ro_client turns that English text into
// twRO Chinese by looking it up (tools/twro_text/, docs/3-features/34-text/341-twro-text.md), so the client
// shows the same Chinese only if the bytes match exactly. The expected bytes are read from the
// source files here, not typed into the test.
using System.Buffers.Binary;
using System.Text;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection5.Name)]
public sealed class StringFidelityTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    private string RathenaFile(string path) => Path.Combine(f.Config.Resolve(f.Config.RathenaPath), path);
    private string RepoFile(string path) => Path.Combine(f.Config.Resolve(".."), path);

    /// <summary>The raw bytes of the source line that starts with <paramref name="prefix"/>, and the lines after it.</summary>
    private static (byte[] Line, IEnumerable<byte[]> After) FindLine(string file, string prefix)
    {
        var lines = Split(File.ReadAllBytes(file));
        var key = Encoding.UTF8.GetBytes(prefix);
        var i = lines.FindIndex(l => l.AsSpan().StartsWith(key));
        Assert.True(i >= 0, $"{prefix} not in {file}");
        return (lines[i], lines.Skip(i + 1));
    }

    private static List<byte[]> Split(byte[] all)
    {
        var lines = new List<byte[]>();
        var start = 0;
        for (var i = 0; i <= all.Length; i++)
            if (i == all.Length || all[i] == (byte)'\n')
            {
                var end = i > start && all[i - 1] == (byte)'\r' ? i - 1 : i;
                lines.Add(all[start..end]);
                start = i + 1;
            }
        return lines;
    }

    /// <summary>Tab-separated field <paramref name="n"/> (0-based) of a top-level NPC line.</summary>
    private static byte[] Field(byte[] line, int n) => Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(line).Split('\t')[n]);

    /// <summary>The string literal of the first <c>mes "...";</c> line (one without escapes).</summary>
    private static byte[] FirstMes(IEnumerable<byte[]> lines)
    {
        var text = Encoding.Latin1.GetString(lines.First(l => Encoding.Latin1.GetString(l).TrimStart('\t', ' ').StartsWith("mes \"", StringComparison.Ordinal)));
        var open = text.IndexOf('"');
        var close = text.LastIndexOf('"');
        var literal = text[(open + 1)..close];
        Assert.DoesNotContain('\\', literal);
        return Encoding.Latin1.GetBytes(literal);
    }

    private static byte[] UpToNul(byte[] b) => Array.IndexOf(b, (byte)0) is var n and >= 0 ? b[..n] : b;

    private Npc FindNpc(string map, string exName) => f.Server.World.Npcs.OnMap(map).Single(n => n.ExName == exName);

    [Fact]
    public async Task PronteraNpcNameAndFirstMesArriveAsTheScriptBytes()
    {
        // npc/cities/prontera.txt:87 prontera,149,202,2<TAB>script<TAB>YuNa#pront<TAB>700,{ then mes "[YuNa]";
        var (line, after) = FindLine(RathenaFile("npc/cities/prontera.txt"), "prontera,149,202,2\tscript\tYuNa#pront\t");
        var name = Field(line, 2);
        var mes = FirstMes(after);
        var yuna = FindNpc("prontera", "YuNa#pront");

        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);

        // the name in the unit packet (status_get_name: nd->name, the "#..." part included)
        var stand = c.Map.Received.Where(p => Id(p) == ZcNotifyStandentry.PacketId).Select(p => ZcNotifyStandentry.Decode(p)).Single(e => e.Aid == (uint)yuna.Id);
        Assert.Equal(name, UpToNul(stand.UnitName));

        // and in the answer to CZ_REQNAME (clif_name BL_NPC)
        await c.Map.SendAsync(new CzReqname { Aid = (uint)yuna.Id });
        var named = ZcAckReqnameallNpc.Decode(await c.Map.ExpectAsync(ZcAckReqnameallNpc.PacketId));
        Assert.Equal((int)yuna.Id, named.Gid);
        Assert.Equal(name, UpToNul(named.UnitName));

        // the first mes: clif_scriptmes sends strlen + 1 bytes (one terminating zero)
        await c.Map.SendAsync(new CzContactnpc { NpcId = (uint)yuna.Id, Type = 1 });
        var raw = await c.Map.ExpectAsync(ZcSayDialog.PacketId);
        Assert.Equal(8 + mes.Length + 1, raw.Length);
        Assert.Equal(8 + mes.Length + 1, BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(2)));
        Assert.Equal([.. mes, 0], raw[8..]);

        // end the dialog with the script's own buttons
        while (true)
        {
            var p = await c.Map.NextAsync(TimeSpan.FromSeconds(5)) ?? throw new TimeoutException("no dialog step");
            if (Id(p) == ZcWaitDialog.PacketId) await c.Map.SendAsync(new CzReqNextScript { NpcId = (uint)yuna.Id });
            else if (Id(p) == ZcCloseDialog.PacketId) break;
        }
        await c.Map.SendAsync(new CzCloseDialog { NpcId = (uint)yuna.Id });
    }

    [Fact]
    public async Task NonAsciiNpcNameFromTheDockerTestNpcsArrivesUnchanged()
    {
        // server/npc/ro_client_test.txt (loaded by the docker rAthena and by data/import/npc/ro_client_test.conf):
        // prontera,146,181,4<TAB>shop<TAB>免費頭上3#cs3<TAB>... - the name is UTF-8 in the file and goes out as those bytes.
        var (line, _) = FindLine(RepoFile("server/npc/ro_client_test.txt"), "prontera,146,181,4\tshop\t");
        var name = Field(line, 2);
        Assert.Contains(name, b => b >= 0x80);
        var shop = FindNpc("prontera", Encoding.Latin1.GetString(name));

        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        var stand = c.Map.Received.Where(p => Id(p) == ZcNotifyStandentry.PacketId).Select(p => ZcNotifyStandentry.Decode(p)).Single(e => e.Aid == (uint)shop.Id);
        Assert.Equal(name, UpToNul(stand.UnitName));

        await c.Map.SendAsync(new CzReqname { Aid = (uint)shop.Id });
        Assert.Equal(name, UpToNul(ZcAckReqnameallNpc.Decode(await c.Map.ExpectAsync(ZcAckReqnameallNpc.PacketId)).UnitName));
    }

    [Fact]
    public async Task FieldMonsterNamesAreTheSpawnLineBytes()
    {
        // The prt_fild08 spawn lines under npc/re/mobs/ (fields/prontera.txt, academy.txt, championmobs.txt):
        // prt_fild08,0,0<TAB>monster<TAB>Poring<TAB>1002,20,5000 ...
        // npc_parse_mob keeps the name of the spawn line (%23[^,]); the client gets it in the unit packets.
        var expected = Directory.GetFiles(RathenaFile("npc/re/mobs"), "*.txt", SearchOption.AllDirectories)
            .SelectMany(file => Split(File.ReadAllBytes(file)))
            .Select(l => Encoding.Latin1.GetString(l).Split('\t'))
            .Where(w => w.Length >= 4 && w[0].StartsWith("prt_fild08,", StringComparison.Ordinal) && w[1] is "monster" or "boss_monster")
            .Select(w => (Id: int.Parse(w[3].Split(',')[0]), Name: w[2].Split(',')[0]))
            .ToHashSet();
        Assert.NotEmpty(expected);

        // dynamic_mobs: the spawn lines of prt_fild08 have monsters only while a player is on it (map_spawnmobs at the first
        // player's clif_parse_LoadEndAck, clif.cpp:10804-10805), so a first client stays there for the whole test
        var first = await f.NewAccountWithCharAsync("prt_fild08", 200, 200);
        await using var keep = new TestClient(f);
        await keep.EnterMapAsync(first);
        var map = f.Server.World.Map("prt_fild08")!;
        var placed = await map.Actor.Ask(() => map.Units.OfType<Mob>().Where(m => m.Spawn is not null && !m.IsDead)
            .Select(m => (m.Id, Mob: m.Data.Id, m.Name, m.X, m.Y)).ToList());
        Assert.NotEmpty(placed);
        foreach (var m in placed) Assert.Contains((m.Mob, m.Name), expected);

        // over the socket: every monster the client is shown carries the same bytes
        var near = placed[0];
        var user = await f.NewAccountWithCharAsync("prt_fild08", near.X, near.Y);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);
        var shown = c.Map.Received.Select(p => Id(p) switch
        {
            ZcNotifyStandentry.PacketId => ZcNotifyStandentry.Decode(p) is var e && e.Objecttype == 5 ? ((int)e.Job, e.UnitName) : default,
            ZcNotifyNewentry.PacketId => ZcNotifyNewentry.Decode(p) is var e && e.Objecttype == 5 ? ((int)e.Job, e.UnitName) : default,
            ZcNotifyMoveentry.PacketId => ZcNotifyMoveentry.Decode(p) is var e && e.Objecttype == 5 ? ((int)e.Job, e.UnitName) : default,
            _ => default((int, byte[]?)),
        }).Where(e => e.Item2 is not null).ToList();
        Assert.NotEmpty(shown);
        foreach (var (job, name) in shown) Assert.Contains((job, Encoding.Latin1.GetString(UpToNul(name!))), expected);
    }
}
