using System.Reflection;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Tests;

/// <summary>
/// NpcTestApi with every Game API group answered by a FakeGroup (Env["Unit"], Env["Guild"] ...). Tests set the handlers
/// they need; an operation without a handler throws, so a test sees each call the command makes.
/// </summary>
public sealed class CommandEnv
{
    private static readonly MethodInfo CreateFake = typeof(FakeGroup).GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(m => m.Name == nameof(FakeGroup.Create) && m.DeclaringType == typeof(FakeGroup));

    private readonly Dictionary<string, FakeGroup> _groups = new(StringComparer.Ordinal);

    public NpcTestApi T { get; } = new();

    public CommandEnv()
    {
        foreach (var name in new[]
                 {
                     "Admin", "Monster", "World", "Status", "Skill", "Broadcast", "Achievement", "Economy", "Clan", "Family",
                     "Instance", "Pet", "ItemUi", "Guild", "Castle", "Homunculus", "Mercenary", "Social", "Market", "Variables",
                     "Unit", "Duel", "Battleground", "WaitingRoom",
                 })
        {
            var type = typeof(IGameApi).Assembly.GetType($"RoServer.GameApi.I{name}Api", throwOnError: true)!;
            var pair = CreateFake.MakeGenericMethod(type).Invoke(null, null)!;
            var api = pair.GetType().GetField("Item1")!.GetValue(pair);
            _groups[name] = (FakeGroup)pair.GetType().GetField("Item2")!.GetValue(pair)!;
            T.Game.Handlers["get_" + name] = _ => api;
        }
        _groups["Player"] = T.Player;
        _groups["Movement"] = T.Movement;
        _groups["Inventory"] = T.Inventory;
        _groups["Npc"] = T.Npc;
        _groups["Quest"] = T.Quest;
        _groups["Storage"] = T.Storage;
    }

    public FakeGroup this[string group] => _groups[group];

    public IEnumerable<FakeGroup> Groups => _groups.Values;

    /// <summary>The operations answer ApiResult.Success.</summary>
    public CommandEnv Ok(string group, params string[] methods)
    {
        foreach (var m in methods) this[group].Handlers[m] = _ => ApiResult.Success;
        return this;
    }

    /// <summary>The operation answers <paramref name="answer"/> whatever the arguments.</summary>
    public CommandEnv On(string group, string method, object answer)
    {
        this[group].Handlers[method] = _ => answer;
        return this;
    }

    public CommandEnv On(string group, string method, Func<object?[], object?> answer)
    {
        this[group].Handlers[method] = answer;
        return this;
    }

    /// <summary>Runs the script as the test NPC clicked by the test player.</summary>
    public CommandEnv Click(string body)
    {
        T.Click(body);
        return this;
    }

    public long Num(string name) => T.Global(name);
    public string Str(string name) => T.GlobalStr(name);

    /// <summary>The element of a global array ($@name[index]).</summary>
    public long Num(string name, uint index) =>
        T.Runtime.Variables.Get(VarScope.GlobalTemp, 0, 0)!.GetNum(RegDb.Uid(ScriptTestEnv.Env.Str.Search(name), index));

    /// <summary>A player variable (@name[index]) of the test player.</summary>
    public long PlayerNum(string name, uint index = 0) =>
        T.Runtime.Variables.Get(VarScope.CharacterTemp, NpcTestApi.CharId, 0)!.GetNum(RegDb.Uid(ScriptTestEnv.Env.Str.Search(name), index));

    public List<object?[]> Calls(string group, string method) => [.. this[group].Calls.Where(c => c.Method == method).Select(c => c.Args)];

    public object?[] Single(string group, string method) => Assert.Single(this[group].Calls, c => c.Method == method).Args;

    public List<string> Errors => T.Errors;

    /// <summary>A plain item as Unit.ItemDetail answers it.</summary>
    public static ItemDetail Detail(int id, string aegis = "Item", string name = "Item", int type = 3, int slots = 0) =>
        new(id, aegis, name, 100, 50, type, 0, 2, 0, 10, 0, 0, 0, slots, 0, 0, 0, 0, 0, 0, 0, 0);
}
