// Two promises every Game API operation makes (docs/2-dev/22-server/223-api-design.md: game failures are results, never exceptions;
// docs/2-dev/22-server/227-csharp-server-prd.md §5.6 and §5.11 P8), checked over every operation of IGameApi by reflection so a
// new operation is covered the day it is added:
//  1. a caller Permissions refuses gets NotPermitted, and nothing else happens;
//  2. a call about a character that is not online answers a ResultCode (no exception, no hang).
// The arguments are neutral values (0, "", empty lists, records built from those).
using System.Reflection;

namespace RoServer.GameApi.Tests;

// System calls with neutral arguments may reach operations that change the GameData all TestWorlds share (a battle
// flag, a reload), so the sweep runs with the other shared-data writers, alone.
[Collection(SharedDataWriters.Name)]
public sealed class ApiContractSweepTests
{
    private const int NobodyOnline = 987_654; // no TestWorld player has this character id

    public static IEnumerable<object[]> Operations() =>
        AllOperations().Select(o => new object[] { o.Name });

    private static List<ApiOperation> AllOperations() => ApiOperations.All();

    private static object? Neutral(ParameterInfo p)
    {
        var t = p.ParameterType;
        if (p.HasDefaultValue) return p.DefaultValue is null && t.IsValueType && Nullable.GetUnderlyingType(t) is null ? Activator.CreateInstance(t) : p.DefaultValue;
        if (Nullable.GetUnderlyingType(t) is not null) return null;
        if (t == typeof(string)) return "";
        if (t.IsArray) return Array.CreateInstance(t.GetElementType()!, 0);
        if (t.IsValueType) return Activator.CreateInstance(t);
        if (t.IsGenericType && t.GetGenericArguments().Length == 1 && t.IsAssignableFrom(t.GetGenericArguments()[0].MakeArrayType()))
            return Array.CreateInstance(t.GetGenericArguments()[0], 0); // IReadOnlyList<T>, IEnumerable<T>, ...
        if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>))
            return Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(t.GetGenericArguments()));
        if (typeof(Delegate).IsAssignableFrom(t)) return null;
        var ctor = t.GetConstructors().OrderBy(c => c.GetParameters().Length).FirstOrDefault();
        if (ctor is null) return null;
        return ctor.Invoke(ctor.GetParameters().Select(Neutral).ToArray());
    }

    internal static ResultCode Call(TestWorld w, ApiOperation op, CallContext ctx)
    {
        var target = op.Api.GetValue(w.Api)!;
        var args = op.Method.GetParameters().Select((p, i) => i == 0 ? ctx : Neutral(p)).ToArray();
        object? result;
        try { result = op.Method.Invoke(target, args); }
        catch (TargetInvocationException e) { throw new Xunit.Sdk.XunitException($"{op.Name} threw {e.InnerException}"); }
        if (result is not null && result.GetType().IsGenericType && result.GetType().GetGenericTypeDefinition() == typeof(ValueTask<>))
            result = result.GetType().GetMethod("AsTask")!.Invoke(result, null);
        if (result is Task task)
        {
            Assert.True(task.Wait(TimeSpan.FromSeconds(10)), $"{op.Name} did not answer within 10 s");
            result = task.GetType().GetProperty("Result")!.GetValue(task);
        }
        return (ResultCode)result!.GetType().GetProperty("Code")!.GetValue(result)!;
    }

    [Fact]
    public void TheSweepSeesTheWholeApi()
    {
        var ops = AllOperations();
        Assert.True(ops.Count > 300, $"only {ops.Count} operations found");
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public void ACallerPermissionsRefusesGetsNotPermitted(string name)
    {
        var op = AllOperations().Single(o => o.Name == name);
        var observer = Caller.McpTool(McpLevel.Observe);
        // an *Async twin (PRD §5.12) is checked under the name of its blocking twin
        if (Permissions.Allowed(observer, op.PermissionName)) return; // a read every caller may make
        using var w = new TestWorld();
        var p = w.AddPlayer("Sweep" + Guid.NewGuid().ToString("N")[..6]);
        Assert.Equal(ResultCode.NotPermitted, Call(w, op, new CallContext(observer, p.CharId)));
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public void ACallAboutACharacterNotOnlineAnswersAResult(string name)
    {
        var op = AllOperations().Single(o => o.Name == name);
        using var w = new TestWorld();
        var code = Call(w, op, new CallContext(Caller.System, NobodyOnline));
        Assert.True(Enum.IsDefined(code), $"{name}: {code}");
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public void ACallWithNeutralArgumentsForAnOnlinePlayerAnswersAResult(string name)
    {
        // progressbar stops the script until the client answers CZ_PROGRESS (script.cpp:22529, clif_parse_progressbar
        // clif.cpp:11322-11346); the FakeClient never does, so the call rightly waits
        if (name == "Unit.ProgressBar") return;
        var op = AllOperations().Single(o => o.Name == name);
        using var w = new TestWorld();
        var p = w.AddPlayer("Sweep" + Guid.NewGuid().ToString("N")[..6]);
        var code = Call(w, op, new CallContext(Caller.System, p.CharId));
        Assert.True(Enum.IsDefined(code), $"{name}: {code}");
    }
}
