// A world with real rAthena maps and players that are on maps but have no
// network (FakeClient). Map actors run on their own loops, like the server.
using RoServer.Core;
using RoServer.Core.Api;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class FakeClient : IClient
{
    public List<IPacket> Sent { get; } = [];
    public bool Disconnected { get; private set; }
    public void Send(IPacket packet) { lock (Sent) Sent.Add(packet); }
    public void Disconnect() => Disconnected = true;
}

/// <summary>Records what the dialog shows instead of sending packets.</summary>
public sealed class RecordingDialog : IDialogOutput
{
    public List<string> Log { get; } = [];
    private void Add(string s) { lock (Log) Log.Add(s); }
    public void Say(int c, int n, byte[] t) => Add($"say {c} {n} {Convert.ToHexString(t)}");
    public void NextButton(int c, int n) => Add($"next {c} {n}");
    public void Menu(int c, int n, byte[] m) => Add($"menu {c} {n} {Convert.ToHexString(m)}");
    public void InputNumber(int c, int n) => Add($"number {c} {n}");
    public void InputText(int c, int n) => Add($"text {c} {n}");
    public void CloseButton(int c, int n) => Add($"close {c} {n}");
    public void Clear(int c, int n) => Add($"clear {c} {n}");
    public void Cutin(int c, byte[] i, int p) => Add($"cutin {c} {Convert.ToHexString(i)} {p}");
}

public static class Shared
{
    public static string ServerRoot { get; } = FindServerRoot();
    private static readonly Lazy<GameData> _data = new(() =>
        GameData.Load(new RathenaPaths(Path.Combine(ServerRoot, "rathena"), Path.Combine(ServerRoot, "data", "import"))));
    public static GameData Data => _data.Value;

    private static string FindServerRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "ro_server", "RoServer.slnx");
            if (File.Exists(candidate)) return Path.GetDirectoryName(candidate)!;
        }
        throw new DirectoryNotFoundException("ro_server/RoServer.slnx not found");
    }
}

public sealed class TestWorld : IDisposable
{
    private int _nextAid = 2_000_000;
    public GameWorld World { get; } = new(Shared.Data, new SystemClock());
    public RecordingDialog DialogOut { get; } = new();
    public GameApiFacade Api { get; }

    public TestWorld() => Api = new GameApiFacade(World, DialogOut, new SeededRandom(1));

    public Player AddPlayer(string name, string map = "prontera", int x = 156, int y = 191, int group = 0)
    {
        var aid = Interlocked.Increment(ref _nextAid);
        var row = new CharacterRow { Str = 1, BaseLevel = 1, JobLevel = 1, CharId = aid - 2_000_000 + 150_000, AccountId = aid, Name = name, LastMap = map, LastX = (short)x, LastY = (short)y, SaveMap = map, SaveX = (short)x, SaveY = (short)y, Sex = "M" };
        var p = new Player(new FakeClient(), aid, group, row);
        p.Status = World.Data.Status.Calc(p);
        var m = World.Map(map)!;
        Assert.True(World.TryAddOnline(p));
        m.Actor.Ask(() => { m.Add(p); return 0; }).Wait();
        return p;
    }

    public static CallContext Npc(Player p, long session = 0) => new(Caller.Npc(1), p.CharId, session);

    public void Dispose() => World.Stop();
}
